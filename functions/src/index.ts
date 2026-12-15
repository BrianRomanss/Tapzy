// Tapzy's server. One callable function, `api`, answers every call the app makes (one per
// method of IBackend in Assets/Tapzy/Core/IBackend.cs) plus the admin calls used by
// admin/index.html. A scheduled function pays the weekly leaderboard prizes.
//
// Database layout (Firestore, locked to clients by firestore.rules):
//   players/{uid}                                the Player document from rules.ts
//   boards/{week}_{gameId}/entries/{uid}         { uid, name, score } weekly best per game
//   redemptions/{id}                             gift card requests waiting for review
//   prizes/{week}                                marks a week's prizes as paid

import { setGlobalOptions } from "firebase-functions/v2";
import { onCall, HttpsError } from "firebase-functions/v2/https";
import { onSchedule } from "firebase-functions/v2/scheduler";
import { defineString } from "firebase-functions/params";
import { initializeApp } from "firebase-admin/app";
import { getFirestore, FieldValue, Transaction, WriteBatch } from "firebase-admin/firestore";
import { getAuth, DecodedIdToken } from "firebase-admin/auth";
import * as R from "./rules";

initializeApp();
const db = getFirestore();

// Mumbai: closest to players in India. Keep in step with OnlineConfig.Region in Unity.
setGlobalOptions({ region: "asia-south1", maxInstances: 20, memory: "256MiB" });

/** Comma-separated Google account emails allowed to use the admin page. Set on first deploy. */
const adminEmails = defineString("ADMIN_EMAILS", { description: "Emails allowed to review redemptions, comma separated" });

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
    R.roll(p, today);
    const reply = fn(p, tx, today, now);
    const state = R.toState(uid, p, today, accountOf(token));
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

      case "claimDailyLogin":
        return withPlayer(uid, token, (p, _tx, today) => R.claimDailyLogin(p, today));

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
        };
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

      case "boostMission": {
        const missionId = str(args.missionId, "mission");
        return withPlayer(uid, token, (p) => R.boostMission(p, missionId));
      }

      case "doubleRound":
        return withPlayer(uid, token, (p) => R.doubleRound(p));

      case "setDisplayName": {
        const name = R.validateName(args.name);
        return withPlayer(uid, token, (p, tx, today) => {
          if (!name) return { ok: false, message: "Use 3 to 16 letters or numbers.", coins: 0 };
          p.displayName = name;
          // rename this week's leaderboard rows too
          const week = R.weekKey(today);
          for (const [gameId, b] of Object.entries(p.bests))
            if (b.week === week && b.weekBest > 0) tx.set(boardRef(week, gameId).doc(uid), { name }, { merge: true });
          return { ok: true, message: "Saved.", coins: 0 };
        });
      }

      case "getLeaderboard":
        return getLeaderboard(uid, str(args.gameId, "game"));

      // ----- gift cards -----
      case "getGiftCards":
        return { cards: R.giftCards };

      case "requestRedemption":
        return requestRedemption(uid, token, str(args.cardId, "card"));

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

      default:
        throw new HttpsError("invalid-argument", "Unknown call.");
    }
  } catch (e) {
    if (e instanceof R.RuleError) throw new HttpsError("failed-precondition", e.message);
    throw e;
  }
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
        // prizes are a bonus on top of the daily cap
        await playerRef(d.id).update({ balance: FieldValue.increment(R.Economy.LeaderboardReward), notices: FieldValue.arrayUnion(notice) });
        paid++;
      } catch {
        // the player deleted their account since
      }
    }
  }
  await marker.set({ finishedAt: Date.now(), paid }, { merge: true });
  console.log(`Paid ${paid} prizes for ${lastWeek}.`);
});

// ---------- gift cards ----------

async function requestRedemption(uid: string, token: Token, cardId: string) {
  const card = R.giftCards.find((c) => c.id === cardId);
  if (!card) throw new HttpsError("invalid-argument", "Unknown gift card.");
  const account = accountOf(token);
  const redemptionRef = db.collection("redemptions").doc();

  return withPlayer(uid, token, (p, tx, today, now) => {
    const fail = (message: string) => ({ ok: false, message, coins: 0 });
    if (!account.google && !account.phone) return fail("Sign in with Google or your phone number to redeem.");
    const age = R.daysBetween(p.createdDay, today);
    if (age < R.Economy.RedeemMinAccountAgeDays)
      return fail(`Your account must be ${R.Economy.RedeemMinAccountAgeDays} days old to redeem (${R.Economy.RedeemMinAccountAgeDays - age} to go).`);
    if (p.redemptions.some((r) => r.status === "pending")) return fail("You already have a request waiting for review.");
    if (p.balance < card.price) return fail("Not enough coins yet.");

    // coins are taken now and refunded if the request is rejected
    p.balance -= card.price;
    p.redemptions.push({ id: redemptionRef.id, brand: card.brand, rupees: card.rupees, price: card.price, status: "pending", code: "", note: "", day: today });
    tx.set(redemptionRef, {
      uid,
      cardId: card.id,
      brand: card.brand,
      rupees: card.rupees,
      price: card.price,
      status: "pending",
      createdAt: now,
      // a snapshot for the reviewer, so they can spot abuse without opening the database
      account: account.label,
      phone: (token.phone_number as string) ?? "",
      email: (token.email as string) ?? "",
      displayName: p.displayName,
      accountAgeDays: age,
      balanceAfter: p.balance,
    });
    return { ok: true, message: "Request sent! We review every request and send your code within 3 days.", coins: 0 };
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
  return db.runTransaction(async (tx) => {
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
        p.balance += snap.get("price") as number;
        p.notices.push(`Your gift card request was not approved${note ? ": " + note : "."} Your coins were returned.`);
      }
      tx.set(pRef, p);
    }
    return { ok: true };
  });
}

// ---------- privacy ----------

async function deleteMyData(uid: string) {
  const entries = await db.collectionGroup("entries").where("uid", "==", uid).get();
  const requests = await db.collection("redemptions").where("uid", "==", uid).get();
  const writes: Array<(b: WriteBatch) => void> = [
    ...entries.docs.map((d) => (b: WriteBatch) => b.delete(d.ref)),
    // keep the redemption record for accounting, without anything that identifies the player
    ...requests.docs.map((d) => (b: WriteBatch) =>
      b.update(d.ref, { uid: "deleted", phone: "", email: "", account: "", displayName: "" })),
    (b) => b.delete(playerRef(uid)),
  ];
  for (let i = 0; i < writes.length; i += 400) {
    const batch = db.batch();
    writes.slice(i, i + 400).forEach((w) => w(batch));
    await batch.commit();
  }
  await getAuth().deleteUser(uid);
}
