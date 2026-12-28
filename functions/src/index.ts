// Tapzy's server (GDD v2). One callable function, `api`, answers every call the app makes (one per
// method of IBackend in Assets/Tapzy/Core/IBackend.cs, named as in Assets/Tapzy/Online/FirebaseBackend.cs)
// plus the admin calls used by admin/index.html. Scheduled functions pay the weekly leaderboard
// prizes and take back the coins of refunded coin packs.
//
// Database layout (Firestore, locked to clients by firestore.rules):
//   players/{uid}                                the Player document from rules.ts (schema 2; v1 is upgraded on load)
//   boards/{week}_{gameId}/entries/{uid}         { uid, name, score } weekly best per game
//   redemptions/{id}                             gift card requests waiting for review
//   prizes/{week}                                marks a week's prizes as paid
//   purchases/{sha256(purchaseToken)}            every coin pack credited (purchases.ts), for repeats and refunds
//   meta/voided                                  how far the refund sweep has read Google's voided purchases
//   queues/{gameId}                              the player waiting for a Quick Match in that game, if any
//   rooms/{code}                                 private rooms waiting for a friend to type the code
//   matches/{id}                                 online matches: seats, seed, move log, results (match.ts)
//   push/{uid}                                   the player's phones for push notifications: { ids, updatedAt } (push.ts)

import { setGlobalOptions } from "firebase-functions/v2";
import { onCall, HttpsError } from "firebase-functions/v2/https";
import { onSchedule } from "firebase-functions/v2/scheduler";
import { defineString } from "firebase-functions/params";
import { initializeApp } from "firebase-admin/app";
import { getFirestore, FieldValue, Transaction, WriteBatch } from "firebase-admin/firestore";
import { getAuth, DecodedIdToken } from "firebase-admin/auth";
import { getMessaging } from "firebase-admin/messaging";
import { GoogleAuth } from "google-auth-library";
import * as R from "./rules";
import * as P from "./purchases";
import * as M from "./match";
import * as PU from "./push";

initializeApp();
const db = getFirestore();

// Mumbai: closest to players in India. Keep in step with OnlineConfig.Region in Unity.
setGlobalOptions({ region: "asia-south1", maxInstances: 20, memory: "256MiB" });

/** Comma-separated Google account emails allowed to use the admin page. Set on first deploy. */
const adminEmails = defineString("ADMIN_EMAILS", { description: "Emails allowed to review redemptions, comma separated" });

/** The Android package name, as in the Play Console (com.hyperspacestudio.tapzy or similar). */
const androidPackage = defineString("ANDROID_PACKAGE", { description: "Android package name of the app in the Play Console" });
/** "true" during the closed test so license testers' purchases count; "false" for release. */
const allowTestPurchases = defineString("ALLOW_TEST_PURCHASES", { default: "false", description: "Credit license-tester purchases (true/false)" });

type Token = DecodedIdToken;

function accountOf(token: Token): R.Account {
  const identities = (token.firebase?.identities ?? {}) as Record<string, unknown>;
  const google = "google.com" in identities;
  const phone = typeof token.phone_number === "string" && token.phone_number.length > 0;
  let label = "";
  if (google) label = typeof token.email === "string" ? token.email : "Google account";
  else if (phone) label = maskPhone(token.phone_number as string);
  return { google, phone, label };
}

function maskPhone(phone: string): string {
  return phone.length > 6 ? phone.slice(0, 3) + " ••••• " + phone.slice(-4) : phone;
}

const playerRef = (uid: string) => db.doc(`players/${uid}`);
const boardRef = (week: string, gameId: string) => db.collection(`boards/${week}_${gameId}/entries`);

/**
 * Loads the player (creating them on first call), rolls the day over, runs `fn`, saves, and
 * returns `fn`'s reply with the new state attached. All in one transaction, so two calls at
 * once can never pay twice.
 */
async function withPlayer<T extends object>(
  uid: string,
  token: Token,
  fn: (p: R.Player, tx: Transaction, today: string, now: number) => T,
): Promise<T & { state: ReturnType<typeof R.toState> }> {
  return db.runTransaction(async (tx) => {
    const ref = playerRef(uid);
    const snap = await tx.get(ref);
    const now = Date.now();
    const today = R.dayKey(now);
    const p = snap.exists ? R.upgrade(snap.data() as Partial<R.Player>) : R.newPlayer(now);
    R.roll(p, today, uid);
    const reply = fn(p, tx, today, now);
    const state = R.toState(uid, p, today, accountOf(token), now);
    // notices are shown once: the state above carries them, the saved player does not
    p.notices = [];
    tx.set(ref, p);
    return { ...reply, state };
  });
}

function str(v: unknown, field: string, max = 64): string {
  if (typeof v !== "string" || v.length === 0 || v.length > max) throw new HttpsError("invalid-argument", `Bad ${field}.`);
  return v;
}

function num(v: unknown, field: string): number {
  if (typeof v !== "number" || !Number.isFinite(v)) throw new HttpsError("invalid-argument", `Bad ${field}.`);
  return v;
}

export const api = onCall(async (req) => {
  if (!req.auth) throw new HttpsError("unauthenticated", "Sign in first.");
  const uid = req.auth.uid;
  const token = req.auth.token;
  const op = req.data?.op;
  const args = (req.data?.args ?? {}) as Record<string, unknown>;

  try {
    switch (op) {
      // ----- player -----
      case "signIn":
        return withPlayer(uid, token, (p) => {
          p.sessions++;
          return {};
        });

      case "getState":
        return withPlayer(uid, token, () => ({}));

      // ----- calendar, spin, missions -----
      case "checkIn":
        return withPlayer(uid, token, (p, _tx, today) => R.checkIn(p, today));

      case "restoreDay": {
        const day = num(args.day, "day");
        return withPlayer(uid, token, (p, _tx, today) => R.restoreDay(p, today, day));
      }

      case "openChest": {
        const index = num(args.index, "chest");
        return withPlayer(uid, token, (p, _tx, today) => R.openChest(p, today, index));
      }

      case "spin": {
        const afterAd = args.afterAd === true;
        return withPlayer(uid, token, (p) => R.spin(p, afterAd));
      }

      case "claimMission": {
        const missionId = str(args.missionId, "mission");
        return withPlayer(uid, token, (p) => R.claimMission(p, missionId));
      }

      // ----- skins -----
      case "buySkin": {
        const skinId = str(args.skinId, "skin");
        const withDiamonds = args.withDiamonds === true;
        return withPlayer(uid, token, (p) => R.buySkin(p, skinId, withDiamonds));
      }

      case "equipSkin": {
        const skinId = str(args.skinId, "skin");
        return withPlayer(uid, token, (p) => R.equipSkin(p, skinId));
      }

      case "startRound": {
        const gameId = str(args.gameId, "game");
        const { seed } = await withPlayer(uid, token, (p, _tx, _today, now) => ({ seed: R.startRound(p, gameId, now) }));
        return { seed };
      }

      case "submitResult": {
        const result: R.GameResult = {
          gameId: str(args.gameId, "game"),
          score: num(args.score, "score"),
          duration: num(args.duration, "duration"),
          seed: num(args.seed, "seed"),
          mode: num(args.mode ?? 0, "mode") as R.GameMode,
          level: num(args.level ?? 1, "level") as R.BotLevel,
          won: args.won === true,
          tier: typeof args.tier === "number" ? args.tier : 0,
          ownWin: args.ownWin === true,
          placement: typeof args.placement === "number" ? args.placement : 0,
          usedItem: args.usedItem === true,
          opponentId: typeof args.opponentId === "string" ? args.opponentId.slice(0, 128) : "",
          privateRoom: args.privateRoom === true,
          matchId: typeof args.matchId === "string" ? args.matchId.slice(0, 64) : "",
        };
        if (result.mode === R.GameMode.Online) return submitOnlineResult(uid, token, result);
        return withPlayer(uid, token, (p, tx, today, now) => {
          const { reply, weekBestChanged } = R.submitResult(p, result, now);
          if (weekBestChanged) {
            const week = R.weekKey(today);
            tx.set(boardRef(week, result.gameId).doc(uid), {
              uid, name: p.displayName, score: p.bests[result.gameId].weekBest, at: now,
            });
          }
          return reply;
        });
      }

      case "doubleRound":
        return withPlayer(uid, token, (p) => R.doubleRound(p));

      case "setDisplayName": {
        const name = R.validateName(args.name);
        return withPlayer(uid, token, (p, tx, today) => {
          if (!name) return { ok: false, message: "Use 3 to 16 letters or numbers.", coins: 0, diamonds: 0, embers: 0 };
          p.displayName = name;
          // rename this week's leaderboard rows too
          const week = R.weekKey(today);
          for (const [gameId, b] of Object.entries(p.bests))
            if (b.week === week && b.weekBest > 0) tx.set(boardRef(week, gameId).doc(uid), { name }, { merge: true });
          return { ok: true, message: "Saved.", coins: 0, diamonds: 0, embers: 0 };
        });
      }

      case "getLeaderboard":
        return getLeaderboard(uid, str(args.gameId, "game"));

      // ----- online matches -----
      case "quickMatch":
        return quickMatch(uid, token, str(args.gameId, "game"));

      case "cancelMatch":
        return cancelMatch(uid, str(args.gameId, "game"));

      case "createRoom":
        return createRoom(uid, str(args.gameId, "game"));

      case "joinRoom":
        return joinRoom(uid, str(args.code, "code", 6));

      case "matchStatus":
        return matchStatus(uid);

      case "matchPoll":
        return matchPoll(uid, str(args.matchId, "match"), typeof args.since === "number" ? args.since : 0);

      case "matchEmote":
        return matchEmote(uid, str(args.matchId, "match"), num(args.emote, "emote"));

      case "matchMove":
        return matchMove(uid, str(args.matchId, "match"), num(args.seq, "seq"), num(args.seat, "seat"),
          typeof args.data === "string" ? args.data : "", args.rollDice === true);

      // ----- coin packs -----
      case "creditPurchase":
        return creditPurchase(uid, token, str(args.productId, "product"), str(args.purchaseToken, "token", 4096));

      // ----- gift cards -----
      case "getGiftCards":
        return { cards: R.giftCards };

      case "requestRedemption":
        return requestRedemption(uid, token, str(args.cardId, "card"), args.adult === true);

      // ----- push notifications -----
      case "setPushId":
        return setPushId(uid, args.id, args.on !== false);

      // ----- privacy -----
      case "deleteMyData":
        await deleteMyData(uid);
        return { ok: true, message: "Your data was deleted.", coins: 0 };

      // ----- admin page -----
      case "adminListRedemptions":
        requireAdmin(token);
        return adminList();

      case "adminResolve":
        requireAdmin(token);
        return adminResolve(str(args.id, "id"), args.approve === true, typeof args.code === "string" ? args.code : "",
          typeof args.note === "string" ? args.note : "", token.email as string);

      case "adminBroadcast":
        requireAdmin(token);
        return adminBroadcast(args.title, args.body, token.email as string);

      default:
        throw new HttpsError("invalid-argument", "Unknown call.");
    }
  } catch (e) {
    if (e instanceof R.RuleError) throw new HttpsError("failed-precondition", e.message);
    throw e;
  }
});

// ---------- coin packs (Google Play billing) ----------
//
// The service account the functions run as needs access to the Play Developer API: link the Google
// Cloud project in Play Console > Setup > API access and give it "View financial data" and
// "Manage orders". See FIREBASE_SETUP.md.

const playAuth = new GoogleAuth({ scopes: ["https://www.googleapis.com/auth/androidpublisher"] });
const playBase = () =>
  `https://androidpublisher.googleapis.com/androidpublisher/v3/applications/${encodeURIComponent(androidPackage.value())}`;

async function playGet<T>(url: string): Promise<T> {
  const client = await playAuth.getClient();
  const res = await client.request<T>({ url });
  return res.data;
}

/**
 * Checks a coin-pack purchase with Google, then credits it once: the purchase record and the coins are
 * written in one transaction, keyed by the purchase token, so a repeat (the app retrying after a lost
 * reply) pays nothing and still answers ok, which lets the app consume the purchase.
 */
async function creditPurchase(uid: string, token: Token, productId: string, purchaseToken: string) {
  const fail = (message: string) => ({ ok: false, message, coins: 0 });
  const coins = P.packCoins(productId);
  if (coins === undefined) return fail("Unknown pack.");

  let google: P.PlayProductPurchase;
  try {
    google = await playGet<P.PlayProductPurchase>(
      `${playBase()}/purchases/products/${encodeURIComponent(productId)}/tokens/${encodeURIComponent(purchaseToken)}`);
  } catch (e) {
    console.warn("Play check failed", e);
    return fail("Could not check the purchase. Your coins will arrive on the next try.");
  }
  const rejection = P.playRejection(google, allowTestPurchases.value() === "true");
  if (rejection) return fail(rejection);

  const ref = db.doc(`purchases/${P.purchaseDocId(purchaseToken)}`);
  return db.runTransaction(async (tx) => {
    const existingSnap = await tx.get(ref);
    const existing = existingSnap.exists ? (existingSnap.data() as P.PurchaseRecord) : undefined;
    if (existing && existing.uid !== uid) return fail("This purchase belongs to another account.");
    const playerSnap = await tx.get(playerRef(uid));
    const now = Date.now();
    const today = R.dayKey(now);
    const p = playerSnap.exists ? R.upgrade(playerSnap.data() as Partial<R.Player>) : R.newPlayer(now);
    R.roll(p, today, uid);
    const paid = P.credit(p, existing, coins);
    if (!existing) {
      const record: P.PurchaseRecord = {
        uid, productId, orderId: google.orderId ?? "", coins, at: now, refunded: false, clawedBack: 0,
      };
      tx.set(ref, record);
    }
    const state = R.toState(uid, p, today, accountOf(token), now);
    p.notices = [];
    tx.set(playerRef(uid), p);
    return {
      ok: true, coins: paid, state,
      message: paid > 0 ? `+${paid.toLocaleString("en-IN")} coins!` : "Already added.",
    };
  });
}

interface VoidedPurchase {
  purchaseToken: string;
  orderId?: string;
  voidedTimeMillis: string;
}

/**
 * Every 6 hours: reads Google's voided purchases (refunds, chargebacks, cancellations) since the last
 * sweep and takes each refunded pack's coins back, as many as the wallet still holds, with a notice.
 */
export const refundSweep = onSchedule({ schedule: "every 6 hours", timeZone: "Asia/Kolkata" }, async () => {
  const marker = db.doc("meta/voided");
  const last = ((await marker.get()).data()?.lastMillis as number | undefined) ?? Date.now() - 30 * 24 * 3600 * 1000;
  let newest = last;
  let pageToken: string | undefined;
  do {
    const url = `${playBase()}/purchases/voidedpurchases?startTime=${last}&maxResults=1000` +
      (pageToken ? `&token=${encodeURIComponent(pageToken)}` : "");
    const page = await playGet<{ voidedPurchases?: VoidedPurchase[]; tokenPagination?: { nextPageToken?: string } }>(url);
    for (const v of page.voidedPurchases ?? []) {
      newest = Math.max(newest, Number(v.voidedTimeMillis) || 0);
      await refundOne(v.purchaseToken);
    }
    pageToken = page.tokenPagination?.nextPageToken;
  } while (pageToken);
  await marker.set({ lastMillis: newest }, { merge: true });
});

async function refundOne(purchaseToken: string) {
  const ref = db.doc(`purchases/${P.purchaseDocId(purchaseToken)}`);
  await db.runTransaction(async (tx) => {
    const snap = await tx.get(ref);
    if (!snap.exists) return; // never credited (or another app's purchase): nothing to take back
    const record = snap.data() as P.PurchaseRecord;
    if (record.refunded) return;
    const playerSnap = await tx.get(playerRef(record.uid));
    if (!playerSnap.exists) {
      tx.update(ref, { refunded: true, clawedBack: 0 });
      return;
    }
    const p = R.upgrade(playerSnap.data() as Partial<R.Player>);
    const taken = P.clawBack(p, record);
    p.notices.push(`A refunded coin pack was taken back: -${taken.toLocaleString("en-IN")} coins.`);
    tx.set(playerRef(record.uid), p);
    tx.set(ref, record);
  });
}

// ---------- online matches (match.ts has the rules) ----------

const matchRef = (id: string) => db.doc(`matches/${id}`);

interface MatchInfo { matchId: string; gameId: string; seat: number; names: string[]; seed: number; privateRoom: boolean; }

function infoFor(id: string, m: M.MatchDoc, uid: string): MatchInfo {
  return { matchId: id, gameId: m.gameId, seat: M.seatOf(m, uid), names: m.names, seed: m.seed, privateRoom: m.privateRoom };
}

/** Creates the match and points both players at it (so either can rejoin after a disconnect). */
function startMatch(tx: Transaction, gameId: string, seats: string[], names: string[], privateRoom: boolean, now: number) {
  const ref = db.collection("matches").doc();
  const m = M.newMatch(gameId, seats, names, privateRoom, now);
  tx.set(ref, m);
  for (const uid of seats) tx.set(playerRef(uid), { match: ref.id }, { merge: true });
  return { id: ref.id, m };
}

/** Each searching player's own queue entry, so searchers never write the same document. */
const waitingRef = (gameId: string, uid: string) => db.doc(`queues/${gameId}/waiting/${uid}`);
/** Per game: who is pairing players, and until when. */
const leaseRef = (gameId: string) => db.doc(`queues/${gameId}`);

/**
 * Quick Match (GDD): joins this game's queue, and reports a match once a pairing pass has made one. The
 * app calls again every 2 seconds while it searches; after 20 seconds it offers a bot instead (never a
 * fake player). Built for many players at once (loadtest/ showed a single shared queue document stops
 * matching anyone at a thousand players): a searcher only ever writes their own queue entry, and at most
 * every 1.5 s one caller per game takes a short lease and pairs everyone waiting. A pass marks both
 * entries with the match (it never touches an entry the player changed meanwhile), and the searcher
 * picks the match up from their own entry on their next call.
 */
async function quickMatch(uid: string, token: Token, gameId: string) {
  const game = R.findGame(gameId);
  if (!game || !R.isBoard(game)) throw new HttpsError("invalid-argument", "Online play is for the board games.");
  if (!accountOf(token).google && !accountOf(token).phone)
    return { status: "signin", message: "Sign in with Google or your phone number to play online." };
  const myEntry = waitingRef(gameId, uid);
  const meSnap = await playerRef(uid).get();
  const me = R.upgrade((meSnap.data() ?? {}) as Partial<R.Player>);

  // a match of this game still running for this player (the app closed mid-match): back into it
  if (me.match) {
    const found = await liveMatchFor(me.match, uid, gameId);
    if (found) return { status: "matched", match: found };
  }

  // join (or stay in) the queue, or collect the match a pass made for us: one document, our own
  const joined = await db.runTransaction(async (tx) => {
    const t = Date.now();
    const mine = await tx.get(myEntry);
    const matchedTo = mine.get("matchedTo") as string | undefined;
    if (matchedTo) {
      tx.delete(myEntry);
      return matchedTo;
    }
    const since = (mine.get("since") as number | undefined) ?? t;
    tx.set(myEntry, { uid, name: me.displayName, at: t, since, matchedTo: "" });
    return null;
  });
  if (joined) {
    const found = await liveMatchFor(joined, uid, gameId);
    if (found) return { status: "matched", match: found };
  }

  await maybePair(gameId);

  // the pass may just have paired us
  const after = await myEntry.get();
  const matchedTo = after.get("matchedTo") as string | undefined;
  if (matchedTo) {
    await myEntry.delete();
    const found = await liveMatchFor(matchedTo, uid, gameId);
    if (found) return { status: "matched", match: found };
  }
  return { status: "waiting" };
}

async function liveMatchFor(matchId: string, uid: string, gameId: string) {
  const snap = await matchRef(matchId).get();
  const m = snap.data() as M.MatchDoc | undefined;
  return m && m.gameId === gameId && M.rejoinable(m, uid) ? infoFor(snap.id, m, uid) : null;
}

/** Pairs everyone waiting in this game, unless another caller did within the last 1.5 s. Cheap when one did. */
async function maybePair(gameId: string) {
  const lease = leaseRef(gameId);
  // a plain read first: almost every caller sees the lease held and stops here without writing
  if (((await lease.get()).get("until") as number | undefined ?? 0) > Date.now()) return;
  // no transaction here: hundreds of callers see the lease run out at the same moment, and a transaction
  // on it becomes the next hot spot (loadtest/ measured ~20 s waits). A plain write stops nearly everyone;
  // the odd second pass at the same time is harmless, because a pair is only made from entries unchanged since read.
  await lease.set({ until: Date.now() + M.MatchRules.PairEveryMs });

  const t = Date.now();
  const waiting = await db.collection(`queues/${gameId}/waiting`)
    .where("at", ">", t - M.MatchRules.QueueFreshMs).orderBy("at").limit(M.MatchRules.PairBatch).get();
  const docs = new Map(waiting.docs.map((d) => [d.id, d]));
  // longest-searching first (by when they started, not their latest re-queue); already-matched entries are skipped
  const entries = waiting.docs
    .filter((d) => !d.get("matchedTo"))
    .map((d) => ({ uid: d.id, name: d.get("name") as string, at: Math.max((d.get("since") as number) ?? t, t - M.MatchRules.QueueFreshMs + 1) }));
  const pairs = M.pairUp(entries, t);
  await Promise.all(pairs.map(async ([a, b]) => {
    const ref = db.collection("matches").doc();
    const batch = db.batch();
    // only if neither entry changed since we read it (re-queued, cancelled, or taken): else the next pass tries again
    batch.update(waitingRef(gameId, a.uid), { matchedTo: ref.id }, { lastUpdateTime: docs.get(a.uid)!.updateTime });
    batch.update(waitingRef(gameId, b.uid), { matchedTo: ref.id }, { lastUpdateTime: docs.get(b.uid)!.updateTime });
    batch.set(ref, M.newMatch(gameId, [a.uid, b.uid], [a.name, b.name], false, t));
    batch.set(playerRef(a.uid), { match: ref.id }, { merge: true }); // so either can rejoin later
    batch.set(playerRef(b.uid), { match: ref.id }, { merge: true });
    await batch.commit().catch(() => undefined);
  }));
}

async function cancelMatch(uid: string, gameId: string) {
  // a pass may have just paired us: then the match stays, and the hub offers to rejoin it
  await waitingRef(gameId, uid).delete();
  return { ok: true };
}

/** Private Room (GDD): a 6-digit code a friend types in. The host then waits for matchStatus to show the match. */
async function createRoom(uid: string, gameId: string) {
  const game = R.findGame(gameId);
  if (!game || !R.isBoard(game)) throw new HttpsError("invalid-argument", "Online play is for the board games.");
  const name = ((await playerRef(uid).get()).get("displayName") as string) ?? "Player";
  for (let attempt = 0; attempt < 5; attempt++) {
    const code = M.roomCode();
    const ref = db.doc(`rooms/${code}`);
    const made = await db.runTransaction(async (tx) => {
      const snap = await tx.get(ref);
      if (snap.exists && M.roomFresh(snap.get("createdAt") as number, Date.now())) return false;
      tx.set(ref, { gameId, hostUid: uid, hostName: name, createdAt: Date.now() });
      return true;
    });
    if (made) return { ok: true, code, message: "" };
  }
  return { ok: false, code: "", message: "Could not make a room. Try again." };
}

async function joinRoom(uid: string, code: string) {
  if (!/^\d{6}$/.test(code)) return { ok: false, message: "Room codes have 6 digits." };
  const ref = db.doc(`rooms/${code}`);
  let hostToTell: { uid: string; friend: string; gameId: string } | null = null;
  const reply = await db.runTransaction(async (tx) => {
    hostToTell = null;
    const now = Date.now();
    const [snap, meSnap] = await Promise.all([tx.get(ref), tx.get(playerRef(uid))]);
    if (!snap.exists || !M.roomFresh(snap.get("createdAt") as number, now)) return { ok: false, message: "No room with that code. Check it and try again." };
    const host = snap.get("hostUid") as string;
    if (host === uid) return { ok: false, message: "That is your own room: send the code to a friend." };
    const name = meSnap.exists ? (meSnap.get("displayName") as string) : "Player";
    tx.delete(ref);
    const { id, m } = startMatch(tx, snap.get("gameId") as string, [host, uid], [snap.get("hostName") as string, name], true, now);
    hostToTell = { uid: host, friend: name, gameId: m.gameId };
    return { ok: true, message: "", match: infoFor(id, m, uid) };
  });
  // the host may have left the app to send the code (WhatsApp...): tell them the match has started
  const told = hostToTell as { uid: string; friend: string; gameId: string } | null;
  if (told) await sendPush([told.uid], PU.roomJoined(told.friend, gameTitle(told.gameId)));
  return reply;
}

/**
 * The live match this player is in, if any: for a host waiting on a room, and for rejoining after a
 * disconnect. Also settles a win this player reported while the other player was still there: once
 * the other player has gone without reporting, the win is paid (with a notice) and the match ends.
 */
async function matchStatus(uid: string) {
  return db.runTransaction(async (tx) => {
    const now = Date.now();
    const meSnap = await tx.get(playerRef(uid));
    const id = meSnap.get("match") as string | undefined;
    if (!id) return { status: "none" };
    const snap = await tx.get(matchRef(id));
    const m = snap.data() as M.MatchDoc | undefined;
    if (m && M.rejoinable(m, uid)) return { status: "matched", match: infoFor(id, m, uid) };
    if (m && m.claims[uid] !== undefined && M.unpaidWinner(m, now) === uid) {
      const p = R.upgrade(meSnap.data() as Partial<R.Player>);
      R.roll(p, R.dayKey(now), uid);
      R.creditOnlineWin(p, m.gameId, m.privateRoom, m.seats.find((s) => s !== uid) ?? "");
      p.match = "";
      m.paid.push(uid);
      m.status = "over";
      tx.set(playerRef(uid), p);
      tx.set(matchRef(id), m);
      return { status: "none" };
    }
    // keep pointing at a reported win the other player may still confirm; otherwise forget the match
    const waitingToBePaid = m && m.status === "live" && m.claims[uid] === M.seatOf(m, uid) && !m.paid.includes(uid);
    if (!waitingToBePaid) tx.update(playerRef(uid), { match: "" });
    return { status: "none" };
  });
}

/**
 * A plain read, not a transaction: both phones poll every 1.2 s, and "still here" is saved at most every
 * 10 s (MatchRules.SeenEveryMs), well inside the 30 s away limit. Writing on every poll would put about
 * two writes a second on each match document, above Firestore's sustained guideline.
 */
async function matchPoll(uid: string, id: string, since: number) {
  const snap = await matchRef(id).get();
  if (!snap.exists) return { status: "gone", moves: [], away: [] };
  const m = snap.data() as M.MatchDoc;
  if (M.seatOf(m, uid) < 0) throw new HttpsError("permission-denied", "Not your match.");
  const now = Date.now();
  const stale = M.seenIsStale(m, uid, now);
  const reply = M.poll(m, uid, since, now);
  if (stale) await matchRef(id).update({ [`lastSeen.${uid}`]: now });
  return reply;
}

/** One small write to the match document, at most every 1.5 s per player. */
async function matchEmote(uid: string, id: string, e: number) {
  const snap = await matchRef(id).get();
  if (!snap.exists) return { ok: false };
  const now = Date.now();
  const sent = M.emote(snap.data() as M.MatchDoc, uid, e, now);
  if (!sent) return { ok: false };
  await matchRef(id).update({ [`emotes.${sent.seat}`]: sent.emote, [`lastSeen.${uid}`]: now });
  return { ok: true };
}

async function matchMove(uid: string, id: string, seq: number, seat: number, data: string, rollDice: boolean) {
  let nudge: { uids: string[]; names: string[]; seats: string[]; gameId: string } | null = null;
  const reply = await db.runTransaction(async (tx) => {
    nudge = null;
    const snap = await tx.get(matchRef(id));
    if (!snap.exists) return { ok: false, message: "This match has ended.", dice: 0, seq: 0 };
    const m = snap.data() as M.MatchDoc;
    const now = Date.now();
    const reply = M.appendMove(m, uid, seq, seat, data, rollDice, now);
    if (!reply.ok) return reply;
    // a player who went quiet (left the app) hears once that the match goes on without them
    const quiet = PU.toNudge(m, uid, now);
    const update: Record<string, unknown> = { moves: m.moves, [`lastSeen.${uid}`]: m.lastSeen[uid] };
    if (quiet.length > 0) {
      update.nudged = [...(m.nudged ?? []), ...quiet];
      nudge = { uids: quiet, names: m.names, seats: m.seats, gameId: m.gameId };
    }
    tx.update(matchRef(id), update);
    return reply;
  });
  const n = nudge as { uids: string[]; names: string[]; seats: string[]; gameId: string } | null;
  if (n) {
    await Promise.all(n.uids.map((quietUid) => {
      const other = n.names[n.seats.findIndex((s) => s !== quietUid)] ?? "Your opponent";
      return sendPush([quietUid], PU.matchWaiting(other, gameTitle(n.gameId)));
    }));
  }
  return reply;
}

/**
 * An online result (GDD step 7): written once per player, checked against the match, and paid when both
 * players report the same winner (or the other player has left). A win reported first is paid when the
 * other player's matching result arrives, with a notice.
 */
async function submitOnlineResult(uid: string, token: Token, r: R.GameResult) {
  const fail = (rejectReason: string) => ({ accepted: false, rejectReason, gameId: r.gameId, score: r.score });
  if (!r.matchId) return fail("Online results must come with their match.");
  const ref = matchRef(r.matchId);
  return db.runTransaction(async (tx) => {
    const now = Date.now();
    const snap = await tx.get(ref);
    if (!snap.exists) return fail("That match has ended.");
    const m = snap.data() as M.MatchDoc;
    const mine = M.seatOf(m, uid);
    if (mine < 0) return fail("Not your match.");
    if (m.claims[uid] !== undefined) return fail("This match was already submitted.");
    if (m.gameId !== r.gameId) return fail("Wrong game for this match.");
    const others = m.seats.filter((s) => s !== uid);
    const otherSnaps = await Promise.all(others.map((o) => tx.get(playerRef(o))));
    const meSnap = await tx.get(playerRef(uid));

    // two seats: a loss names the other player as the winner
    const claimed = r.won ? mine : m.seats.length === 2 ? 1 - mine : -1;
    const outcome = M.claim(m, uid, claimed, now);
    const winner = M.unpaidWinner(m, now);

    const today = R.dayKey(now);
    const p = meSnap.exists ? R.upgrade(meSnap.data() as Partial<R.Player>) : R.newPlayer(now);
    R.roll(p, today, uid);
    const result = { ...r, opponentId: others[0] ?? "", privateRoom: m.privateRoom };
    const { reply, weekBestChanged } = R.submitResult(p, result, now, {
      startedAt: m.createdAt,
      confirmedWin: r.won && winner === uid,
      winPending: r.won && outcome === "pending",
    });
    if (weekBestChanged) {
      tx.set(boardRef(R.weekKey(today), r.gameId).doc(uid), { uid, name: p.displayName, score: p.bests[r.gameId].weekBest, at: now });
    }
    // marked paid only once really paid: this player's own win only if their result was accepted
    if (winner && (winner !== uid || reply.accepted)) m.paid.push(winner);
    // done with this match, unless a win is waiting for the other player to confirm (matchStatus settles it)
    if (m.status === "over" || !(r.won && outcome === "pending")) p.match = "";
    const state = R.toState(uid, p, today, accountOf(token), now);
    p.notices = [];
    tx.set(playerRef(uid), p);

    // the other player reported a win first: this result confirms it, so they are paid now
    if (winner && winner !== uid) {
      const i = others.indexOf(winner);
      const os = otherSnaps[i];
      if (os?.exists) {
        const op = R.upgrade(os.data() as Partial<R.Player>);
        R.roll(op, today, winner);
        R.creditOnlineWin(op, m.gameId, m.privateRoom, uid);
        if (m.status === "over") op.match = "";
        tx.set(playerRef(winner), op);
      }
    }
    tx.set(ref, m);
    return { ...reply, state };
  });
}

/** Daily: deletes matches older than a day (GDD: the match node is deleted after 24 hours). */
export const matchCleanup = onSchedule({ schedule: "every 24 hours", timeZone: "Asia/Kolkata", timeoutSeconds: 540 }, async () => {
  // in batches until none are left (a thousand players make thousands of matches a day), within the time limit
  const cutoff = Date.now() - M.MatchRules.KeepMs;
  const stopAt = Date.now() + 480_000;
  let deleted = 0;
  while (Date.now() < stopAt) {
    const old = await db.collection("matches").where("createdAt", "<", cutoff).limit(400).get();
    if (old.empty) break;
    const batch = db.batch();
    old.docs.forEach((d) => batch.delete(d.ref));
    await batch.commit();
    deleted += old.size;
  }
  console.log(`Deleted ${deleted} old matches.`);
});

// ---------- leaderboard ----------

const BoardSize = 20;

async function getLeaderboard(uid: string, gameId: string) {
  if (!R.findGame(gameId)) throw new HttpsError("invalid-argument", "Unknown game.");
  const week = R.weekKey(R.dayKey(Date.now()));
  const col = boardRef(week, gameId);
  const [top, mine] = await Promise.all([col.orderBy("score", "desc").limit(BoardSize).get(), col.doc(uid).get()]);

  const entries = top.docs.map((d, i) => ({ rank: i + 1, name: d.get("name") as string, score: d.get("score") as number, isPlayer: d.id === uid }));
  let player = entries.find((e) => e.isPlayer) ?? null;
  if (!player && mine.exists) {
    const score = mine.get("score") as number;
    const ahead = await col.where("score", ">", score).count().get();
    player = { rank: ahead.data().count + 1, name: mine.get("name") as string, score, isPlayer: true };
  }
  return { gameId, top: entries, player };
}

/** Monday 00:10 IST: the top players of last week's board in each game get the prize. */
export const weeklyPrizes = onSchedule({ schedule: "10 0 * * 1", timeZone: "Asia/Kolkata" }, async () => {
  const lastWeek = R.weekKey(R.addDays(R.dayKey(Date.now()), -7));
  const marker = db.doc(`prizes/${lastWeek}`);
  // create() fails if the marker exists, so a retried run never pays twice
  try {
    await marker.create({ startedAt: Date.now() });
  } catch {
    console.log(`Prizes for ${lastWeek} already paid.`);
    return;
  }

  let paid = 0;
  for (const game of R.games) {
    const top = await boardRef(lastWeek, game.id).orderBy("score", "desc").limit(R.Economy.LeaderboardWinners).get();
    for (const [i, d] of top.docs.entries()) {
      const notice = `You came #${i + 1} in ${game.title} last week: +${R.Economy.LeaderboardReward} coins!`;
      try {
        await playerRef(d.id).update({ coins: FieldValue.increment(R.Economy.LeaderboardReward), notices: FieldValue.arrayUnion(notice) });
        paid++;
        await sendPush([d.id], PU.prize(i + 1, game.title, R.Economy.LeaderboardReward));
      } catch {
        // the player deleted their account since
      }
    }
  }
  await marker.set({ finishedAt: Date.now(), paid }, { merge: true });
  console.log(`Paid ${paid} prizes for ${lastWeek}.`);
});

// ---------- gift cards ----------

async function requestRedemption(uid: string, token: Token, cardId: string, confirmedAdult: boolean) {
  const card = R.giftCards.find((c) => c.id === cardId);
  if (!card) throw new HttpsError("invalid-argument", "Unknown gift card.");
  const account = accountOf(token);
  const redemptionRef = db.collection("redemptions").doc();

  return withPlayer(uid, token, (p, tx, today, now) => {
    const fail = (message: string) => ({ ok: false, message, coins: 0, diamonds: 0, embers: 0 });
    const refusal = R.redemptionRefusal(p, account, today, card, confirmedAdult);
    if (refusal) return fail(refusal);
    const age = R.daysBetween(p.createdDay, today);

    // diamonds are taken now and returned if the request is rejected
    p.diamonds -= card.price;
    p.redemptions.push({ id: redemptionRef.id, brand: card.brand, rupees: card.rupees, price: card.price, status: "pending", code: "", note: "", day: today });
    tx.set(redemptionRef, {
      uid,
      cardId: card.id,
      brand: card.brand,
      rupees: card.rupees,
      price: card.price,
      paidWith: "diamonds",
      status: "pending",
      createdAt: now,
      // a snapshot for the reviewer, so they can spot abuse without opening the database
      account: account.label,
      phone: (token.phone_number as string) ?? "",
      email: (token.email as string) ?? "",
      displayName: p.displayName,
      accountAgeDays: age,
      adultConfirmed: true,
      diamondsAfter: p.diamonds,
    });
    return { ok: true, message: "Request sent! We review every request and send your code within 3 days.", coins: 0, diamonds: 0, embers: 0 };
  });
}

function requireAdmin(token: Token) {
  const allowed = adminEmails.value().split(",").map((s) => s.trim().toLowerCase()).filter(Boolean);
  const email = typeof token.email === "string" ? token.email.toLowerCase() : "";
  if (!email || token.email_verified !== true || !allowed.includes(email)) throw new HttpsError("permission-denied", "Not an admin.");
}

async function adminList() {
  const snap = await db.collection("redemptions").where("status", "==", "pending").orderBy("createdAt").limit(100).get();
  return { items: snap.docs.map((d) => ({ id: d.id, ...d.data() })) };
}

async function adminResolve(id: string, approve: boolean, code: string, note: string, adminEmail: string) {
  code = code.trim();
  if (approve && !code) throw new HttpsError("invalid-argument", "Enter the gift card code to approve.");
  let tell: { uid: string; rupees: number; brand: string } | null = null;
  const reply = await db.runTransaction(async (tx) => {
    tell = null;
    const ref = db.doc(`redemptions/${id}`);
    const snap = await tx.get(ref);
    if (!snap.exists || snap.get("status") !== "pending") throw new HttpsError("failed-precondition", "Already handled.");
    const uid = snap.get("uid") as string;
    const pRef = playerRef(uid);
    const pSnap = await tx.get(pRef);

    const status = approve ? "sent" : "rejected";
    tx.update(ref, { status, code: approve ? code : "", note, resolvedAt: Date.now(), resolvedBy: adminEmail });

    if (pSnap.exists) {
      const p = R.upgrade(pSnap.data() as Partial<R.Player>);
      const r = p.redemptions.find((x) => x.id === id);
      if (r) {
        r.status = status;
        r.code = approve ? code : "";
        r.note = note;
      }
      if (approve) p.notices.push(`Your ₹${snap.get("rupees")} ${snap.get("brand")} gift card is ready! See Redeem for the code.`);
      else {
        // v1 requests were paid in coins, v2 requests in diamonds: return what was paid
        const price = snap.get("price") as number;
        const inDiamonds = snap.get("paidWith") === "diamonds";
        if (inDiamonds) p.diamonds += price;
        else p.coins += price;
        p.notices.push(`Your gift card request was not approved${note ? ": " + note : "."} Your ${inDiamonds ? "diamonds were" : "coins were"} returned.`);
      }
      tx.set(pRef, p);
      tell = { uid, rupees: snap.get("rupees") as number, brand: snap.get("brand") as string };
    }
    return { ok: true };
  });
  const t = tell as { uid: string; rupees: number; brand: string } | null;
  if (t) await sendPush([t.uid], PU.redemption(approve, t.rupees, t.brand));
  return reply;
}

// ---------- privacy ----------

async function deleteMyData(uid: string) {
  const entries = await db.collectionGroup("entries").where("uid", "==", uid).get();
  const requests = await db.collection("redemptions").where("uid", "==", uid).get();
  const purchases = await db.collection("purchases").where("uid", "==", uid).get();
  const writes: Array<(b: WriteBatch) => void> = [
    ...entries.docs.map((d) => (b: WriteBatch) => b.delete(d.ref)),
    // coin-pack records stay for accounting and refunds, no longer tied to the player
    ...purchases.docs.map((d) => (b: WriteBatch) => b.update(d.ref, { uid: "deleted" })),
    // keep the redemption record for accounting, without anything that identifies the player
    ...requests.docs.map((d) => (b: WriteBatch) =>
      b.update(d.ref, { uid: "deleted", phone: "", email: "", account: "", displayName: "" })),
    (b) => b.delete(playerRef(uid)),
    (b) => b.delete(pushRef(uid)),
  ];
  for (let i = 0; i < writes.length; i += 400) {
    const batch = db.batch();
    writes.slice(i, i + 400).forEach((w) => w(batch));
    await batch.commit();
  }
  await getAuth().deleteUser(uid);
}

// ---------- push notifications (push.ts) ----------

const pushRef = (uid: string) => db.doc(`push/${uid}`);

const gameTitle = (gameId: string) => (R.findGame(gameId)?.title ?? "Tapzy").replace(/^Tapzy /, "");

/** The app sends its Firebase Installation ID after sign-in (on = notifications switched on in Profile). */
async function setPushId(uid: string, id: unknown, on: boolean) {
  if (!PU.validId(id)) throw new HttpsError("invalid-argument", "Bad push id.");
  await db.runTransaction(async (tx) => {
    const snap = await tx.get(pushRef(uid));
    const doc = snap.data() as PU.PushDoc | undefined;
    const now = Date.now();
    tx.set(pushRef(uid), on ? PU.addId(doc, id, now) : PU.removeIds(doc, [id], now));
  });
  return { ok: true };
}

/**
 * Sends to every phone of these players. Never throws: a push is a nice extra, and the action that caused
 * it (a payout, a match) has already been saved. Ids FCM reports dead are removed.
 * FCM's `tokens` field takes Installation IDs too during Google's move from tokens to FIDs; once
 * firebase-admin is 14.1 or newer, switch to `fids`.
 */
async function sendPush(uids: string[], push: PU.Push) {
  try {
    const docs = await Promise.all(uids.map((u) => pushRef(u).get()));
    for (const [i, snap] of docs.entries()) {
      const doc = snap.data() as PU.PushDoc | undefined;
      const ids = doc?.ids ?? [];
      if (ids.length === 0) continue;
      const res = await getMessaging().sendEachForMulticast({ tokens: ids, ...PU.payload(push) });
      const dead = PU.deadIds(ids, res.responses.map((r) => ({ success: r.success, error: r.error ? { code: r.error.code } : undefined })));
      if (dead.length > 0) await pushRef(uids[i]).set(PU.removeIds(doc, dead, Date.now()));
    }
  } catch (e) {
    console.warn("Push not sent:", e);
  }
}

/** The admin page's message to everyone with notifications on (the "all" topic). */
async function adminBroadcast(title: unknown, body: unknown, adminEmail: string) {
  const refusal = PU.broadcastRefusal(title, body);
  if (refusal) return { ok: false, message: refusal };
  const push = PU.broadcast(title as string, body as string);
  const messageId = await getMessaging().send({ topic: PU.PushRules.Topic, ...PU.payload(push) });
  await db.collection("broadcasts").add({ title: push.title, body: push.body, by: adminEmail, at: Date.now(), messageId });
  return { ok: true, message: "Sent." };
}
