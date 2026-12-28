// Online matches (GDD: "How an online match works"): the pure rules, kept apart from Firestore so they
// can be unit tested (match.test.ts). index.ts does the I/O.
//
// A match is one document holding the seats, a shared seed, and the move log. Every phone posts its
// moves to the log and applies the log in order, its own moves included, so all phones play the same
// match. The server never plays the games; it keeps the log in order, rolls the dice, notices who has
// gone quiet, and pays diamonds only when both players report the same winner.

import { randomInt } from "crypto";

export const MatchRules = {
  /** A queued player is paired only while they are still searching (the app re-queues every few seconds). */
  QueueFreshMs: 25_000,
  /** A private room's code works this long. */
  RoomFreshMs: 15 * 60 * 1000,
  /** GDD: 30 seconds to reconnect; after that the other phone may play the seat with a bot. */
  AwayMs: 30_000,
  /** Matches are deleted this long after they start. */
  KeepMs: 24 * 60 * 60 * 1000,
  MaxMoves: 3000,
  /** A poll refreshes "still here" at most this often (a write per poll would be a write every 1.2 s per phone). */
  SeenEveryMs: 10_000,
  /** Quick Match: one caller per game pairs everyone waiting, at most this often. */
  PairEveryMs: 1500,
  /** Quick Match: players paired per pass (the rest wait for the next pass, 1.5 s later). */
  PairBatch: 300,
  MaxMoveBytes: 4000,
  /** Emotes are numbers, 0 up to here: six fixed pictures, never text. */
  Emotes: 6,
  /** One emote per player at most this often (the app waits 2 s). */
  EmoteEveryMs: 1500,
};

export interface QueueEntry { uid: string; name: string; at: number; }

export interface LoggedMove {
  seat: number;
  data: string;
  /** A die the server rolled for this move, 1 to 6, or 0. */
  dice: number;
  at: number;
  /** Who posted it: the seat's player, or the other player's phone standing in with a bot. */
  by: string;
}

export interface MatchDoc {
  gameId: string;
  seats: string[];
  names: string[];
  seed: number;
  privateRoom: boolean;
  createdAt: number;
  status: "live" | "over";
  lastSeen: Record<string, number>;
  moves: LoggedMove[];
  /** Each player's reported winner: a seat, or -1 for a draw. */
  claims: Record<string, number>;
  /** Players already paid for an online win in this match, so a win is never paid twice. */
  paid: string[];
  /** Each seat's latest emote. They stay out of the move log, so they can never get in a move's way. */
  emotes?: Record<string, Emote>;
  /** Players already sent a "come back" push in this match (push.ts), so it is sent once. */
  nudged?: string[];
}

export interface Emote { e: number; at: number; }

export function newMatch(gameId: string, seats: string[], names: string[], privateRoom: boolean, now: number): MatchDoc {
  const lastSeen: Record<string, number> = {};
  for (const uid of seats) lastSeen[uid] = now;
  return {
    gameId, seats, names, privateRoom, createdAt: now, status: "live", lastSeen, moves: [], claims: {}, paid: [],
    // the game's own seeded randomness (the opening layout); fits a C# long and a JS number exactly
    seed: randomInt(1, 2 ** 47),
  };
}

/**
 * Quick Match at scale: searchers only write their own queue entry (no two searchers write the same
 * document), and one caller per game at a time pairs everyone waiting, longest-waiting first. Returns the
 * pairs, the player who waited longer first (they take seat 0 and move first). Stale entries (players who
 * stopped searching) and duplicates are skipped; an odd one out waits for the next pass.
 */
export function pairUp(waiting: QueueEntry[], now: number): [QueueEntry, QueueEntry][] {
  const seen = new Set<string>();
  const fresh = waiting
    .filter((w) => now - w.at < MatchRules.QueueFreshMs && !seen.has(w.uid) && seen.add(w.uid))
    .sort((a, b) => a.at - b.at);
  const pairs: [QueueEntry, QueueEntry][] = [];
  for (let i = 0; i + 1 < fresh.length; i += 2) pairs.push([fresh[i], fresh[i + 1]]);
  return pairs;
}

/** True when a poll should save "still here": not on every poll, but well inside the 30 s away limit. */
export const seenIsStale = (m: MatchDoc, uid: string, now: number) => now - (m.lastSeen[uid] ?? 0) >= MatchRules.SeenEveryMs;

/** A 6-digit room code (GDD: a friend types it in). */
export function roomCode(): string {
  return String(randomInt(0, 1_000_000)).padStart(6, "0");
}

export const roomFresh = (createdAt: number, now: number) => now - createdAt < MatchRules.RoomFreshMs;

export const seatOf = (m: MatchDoc, uid: string) => m.seats.indexOf(uid);

/**
 * True while this player can (re)join the match: it is live and they have not reported a result yet.
 * A player who already reported is done with it, even if the other player never reports.
 */
export const rejoinable = (m: MatchDoc, uid: string) => m.status === "live" && seatOf(m, uid) >= 0 && m.claims[uid] === undefined;

/** Milliseconds since a seat's phone last polled or posted. */
export function awayMs(m: MatchDoc, seat: number, now: number): number {
  const uid = m.seats[seat];
  return Math.max(0, now - (m.lastSeen[uid] ?? m.createdAt));
}

export interface MoveReply { ok: boolean; message: string; dice: number; seq: number; }

/**
 * Appends a move to the log. It must be the next entry (seq = log length), posted by the seat's own
 * player, or by the other player's phone standing in for a seat that has been away 30 seconds.
 * A move that rolls gets its die from the server.
 */
export function appendMove(m: MatchDoc, uid: string, seq: number, seat: number, data: string, rollDice: boolean,
  now: number, roll: () => number = () => randomInt(1, 7)): MoveReply {
  const fail = (message: string): MoveReply => ({ ok: false, message, dice: 0, seq: m.moves.length });
  const mine = seatOf(m, uid);
  if (mine < 0) return fail("You are not in this match.");
  if (m.status !== "live") return fail("This match has ended.");
  if (!Number.isInteger(seat) || seat < 0 || seat >= m.seats.length) return fail("No such seat.");
  if (seq !== m.moves.length) return fail("Out of turn."); // someone else's move went first; the app catches up
  if (typeof data !== "string" || data.length > MatchRules.MaxMoveBytes) return fail("Bad move.");
  if (m.moves.length >= MatchRules.MaxMoves) return fail("This match is too long.");
  if (seat !== mine && awayMs(m, seat, now) <= MatchRules.AwayMs) return fail("That player is still here.");
  const dice = rollDice ? roll() : 0;
  m.moves.push({ seat, data, dice, at: now, by: uid });
  m.lastSeen[uid] = now;
  return { ok: true, message: "", dice, seq };
}

export interface PollReply {
  status: string;
  moves: { seq: number; seat: number; data: string; dice: number }[];
  /** Seconds since each seat's phone was heard from. */
  away: number[];
  /** Each seat's latest emote, e = -1 for none. */
  emotes: Emote[];
}

/** What a phone sees when it checks the match (and proof it is still here). */
export function poll(m: MatchDoc, uid: string, since: number, now: number): PollReply {
  if (seatOf(m, uid) >= 0) m.lastSeen[uid] = now;
  const from = Math.max(0, Math.floor(since) || 0);
  return {
    status: m.status,
    moves: m.moves.slice(from).map((x, i) => ({ seq: from + i, seat: x.seat, data: x.data, dice: x.dice })),
    away: m.seats.map((_, s) => Math.round(awayMs(m, s, now) / 1000)),
    emotes: m.seats.map((_, s) => m.emotes?.[s] ?? { e: -1, at: 0 }),
  };
}

/** The emote to save for this player's seat, or null if it is not one of the six, not their match, or too soon after the last. */
export function emote(m: MatchDoc, uid: string, e: number, now: number): { seat: number; emote: Emote } | null {
  const seat = seatOf(m, uid);
  if (seat < 0 || m.status !== "live") return null;
  if (!Number.isInteger(e) || e < 0 || e >= MatchRules.Emotes) return null;
  const last = m.emotes?.[seat];
  if (last && now - last.at < MatchRules.EmoteEveryMs) return null;
  return { seat, emote: { e, at: now } };
}

export type ClaimOutcome = "agreed" | "pending" | "disputed";

/**
 * Records who a player says won (a seat, or -1 for a draw) and decides whether wins can be paid:
 * agreed when both players report the same winner, or when the other player has gone away (left the
 * match); pending while the other player is still here and has not reported; disputed when they differ.
 * A dispute pays coins only.
 */
export function claim(m: MatchDoc, uid: string, winnerSeat: number, now: number): ClaimOutcome {
  if (seatOf(m, uid) < 0) return "disputed";
  m.claims[uid] = winnerSeat;
  m.lastSeen[uid] = now;
  const others = m.seats.filter((s) => s !== uid);
  let pending = false, disputed = false;
  for (const other of others) {
    const theirs = m.claims[other];
    if (theirs === undefined) {
      if (awayMs(m, m.seats.indexOf(other), now) <= MatchRules.AwayMs) pending = true;
    } else if (theirs !== winnerSeat) disputed = true;
  }
  // settled (agreed, disputed, or the others left): the match is over, so no one is sent back into it
  if (disputed || !pending || Object.keys(m.claims).length >= m.seats.length) m.status = "over";
  return disputed ? "disputed" : pending ? "pending" : "agreed";
}

/**
 * The agreed winner's uid once every present player has reported the same winner, and only if that
 * player has not been paid yet; else null.
 */
export function unpaidWinner(m: MatchDoc, now: number): string | null {
  const values = Object.values(m.claims);
  if (values.length === 0) return null;
  const winnerSeat = values[0];
  if (values.some((v) => v !== winnerSeat) || winnerSeat < 0 || winnerSeat >= m.seats.length) return null;
  for (const uid of m.seats)
    if (m.claims[uid] === undefined && awayMs(m, m.seats.indexOf(uid), now) <= MatchRules.AwayMs) return null;
  const winner = m.seats[winnerSeat];
  return m.paid.includes(winner) ? null : winner;
}
