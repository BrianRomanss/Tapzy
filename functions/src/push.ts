// Push notifications (Firebase Cloud Messaging): the pure parts, kept apart from Firestore and FCM so they can
// be unit tested (push.test.ts). index.ts does the I/O.
//
// Each phone registers with FCM and gets a Firebase Installation ID (FID). The app sends it with
// `setPushId`; the server keeps up to MaxIds per player in push/{uid} and drops the ones FCM reports dead.
// Everyone with notifications on is also in the "all" topic (the app subscribes), which the admin page's
// broadcast uses. The app's own switch (Profile > Notifications) removes the id and leaves the topic.

import type { MatchDoc } from "./match";

export const PushRules = {
  /** Phones per player (a player who reinstalls a lot keeps only the newest). */
  MaxIds: 5,
  /** An online player quiet this long when the other player moves gets one "come back" push per match. */
  NudgeAfterMs: 12_000,
  /** The Android channel the app creates (HyperSpace Notifications settings in Unity) and its small icon. */
  Channel: "general",
  Icon: "hs_notify_small",
  Topic: "all",
  MaxTitle: 65,
  MaxBody: 240,
  MaxId: 300,
};

/** What a push says, and the page the app opens when it is tapped. `toast`: also show it if the app is open. */
export interface Push {
  title: string;
  body: string;
  open: "home" | "calendar" | "redeem" | "match";
  toast: boolean;
}

export interface PushDoc { ids: string[]; updatedAt: number; }

/** Adds (or moves to the front) a phone's id, keeping the newest MaxIds. */
export function addId(doc: PushDoc | undefined, id: string, now: number): PushDoc {
  const ids = (doc?.ids ?? []).filter((x) => x !== id);
  ids.unshift(id);
  return { ids: ids.slice(0, PushRules.MaxIds), updatedAt: now };
}

export function removeIds(doc: PushDoc | undefined, gone: string[], now: number): PushDoc {
  return { ids: (doc?.ids ?? []).filter((x) => !gone.includes(x)), updatedAt: now };
}

export function validId(id: unknown): id is string {
  return typeof id === "string" && id.length >= 8 && id.length <= PushRules.MaxId && /^[A-Za-z0-9_:\-.]+$/.test(id);
}

/** FCM error codes that mean the id will never work again (the app was uninstalled or re-registered). */
const DeadCodes = new Set([
  "messaging/registration-token-not-registered",
  "messaging/invalid-registration-token",
  "messaging/invalid-argument",
]);

/** The ids to forget, given FCM's per-id results (same order as `ids`). */
export function deadIds(ids: string[], results: Array<{ success: boolean; error?: { code: string } }>): string[] {
  return ids.filter((_, i) => {
    const r = results[i];
    return r && !r.success && r.error !== undefined && DeadCodes.has(r.error.code);
  });
}

/** The players to nudge after `mover` posted a move: quiet for a while, still live, and not nudged in this match yet. */
export function toNudge(m: MatchDoc & { nudged?: string[] }, mover: string, now: number): string[] {
  if (m.status !== "live") return [];
  const nudged = m.nudged ?? [];
  return m.seats.filter((uid) =>
    uid !== mover && !nudged.includes(uid) && now - (m.lastSeen[uid] ?? 0) >= PushRules.NudgeAfterMs);
}

/** Title and body for the admin broadcast, or why they are refused. */
export function broadcastRefusal(title: unknown, body: unknown): string | null {
  if (typeof title !== "string" || !title.trim()) return "Enter a title.";
  if (typeof body !== "string" || !body.trim()) return "Enter a message.";
  if (title.length > PushRules.MaxTitle) return `Keep the title under ${PushRules.MaxTitle} characters.`;
  if (body.length > PushRules.MaxBody) return `Keep the message under ${PushRules.MaxBody} characters.`;
  return null;
}

// ---------- the messages ----------

export const roomJoined = (friend: string, game: string): Push =>
  ({ title: `${friend} joined your room`, body: `Your ${game} match has started. Tap to play!`, open: "match", toast: false });

export const matchWaiting = (opponent: string, game: string): Push =>
  ({ title: `${opponent} is waiting`, body: `Your ${game} match is still on. Come back before a bot takes your turn.`, open: "match", toast: false });

export const redemption = (approved: boolean, rupees: number, brand: string): Push => approved
  ? { title: "Your gift card is ready!", body: `Your ₹${rupees} ${brand} code is waiting in Redeem.`, open: "redeem", toast: true }
  : { title: "Gift card request update", body: "Your request was not approved and your diamonds were returned. Tap to see why.", open: "redeem", toast: true };

export const prize = (rank: number, game: string, coins: number): Push =>
  ({ title: `You came #${rank} in ${game}!`, body: `+${coins} coins from last week's leaderboard. Tap to collect.`, open: "home", toast: true });

export const broadcast = (title: string, body: string): Push =>
  ({ title: title.trim(), body: body.trim(), open: "home", toast: true });

/**
 * The FCM message body (without the target): shown by Android itself when the app is closed, on Tapzy's
 * channel and icon; `data` carries the page to open and whether to show it in the open app.
 */
export function payload(p: Push) {
  return {
    notification: { title: p.title.slice(0, PushRules.MaxTitle), body: p.body.slice(0, PushRules.MaxBody) },
    // title and body again in data: Android hands a tapped notification to the app as data only
    data: { open: p.open, toast: p.toast ? "1" : "0", title: p.title.slice(0, PushRules.MaxTitle), body: p.body.slice(0, PushRules.MaxBody) },
    android: { priority: "high" as const, notification: { channelId: PushRules.Channel, icon: PushRules.Icon } },
    apns: { payload: { aps: { sound: "default" } } },
  };
}
