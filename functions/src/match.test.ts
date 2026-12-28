// Run with: npm test
import { test } from "node:test";
import assert from "node:assert/strict";
import * as M from "./match";
import * as R from "./rules";

const t0 = 1_800_000_000_000;

function live(): M.MatchDoc {
  return M.newMatch("ludo", ["a", "b"], ["Asha", "Bilal"], false, t0);
}

test("room codes have 6 digits and last 15 minutes", () => {
  for (let i = 0; i < 50; i++) assert.match(M.roomCode(), /^\d{6}$/);
  assert.equal(M.roomFresh(t0, t0 + 14 * 60_000), true);
  assert.equal(M.roomFresh(t0, t0 + 16 * 60_000), false);
});

test("moves go into the log in order, each by its own seat", () => {
  const m = live();
  assert.equal(M.appendMove(m, "a", 0, 0, "{}", false, t0 + 1000).ok, true);
  assert.equal(M.appendMove(m, "b", 0, 1, "{}", false, t0 + 2000).ok, false, "seq 0 is taken: out of turn");
  assert.equal(M.appendMove(m, "b", 1, 1, "{}", false, t0 + 2000).ok, true);
  assert.equal(M.appendMove(m, "b", 2, 0, "{}", false, t0 + 3000).ok, false, "not for a player who is still here");
  assert.equal(M.appendMove(m, "x", 2, 0, "{}", false, t0 + 3000).ok, false, "only the match's players");
  assert.equal(M.appendMove(m, "a", 2, 0, "x".repeat(5000), false, t0 + 3000).ok, false, "moves are small");
  assert.equal(m.moves.length, 2);
});

test("the server rolls the dice", () => {
  const m = live();
  const r = M.appendMove(m, "a", 0, 0, "{}", true, t0, () => 6);
  assert.equal(r.dice, 6);
  assert.equal(m.moves[0].dice, 6);
  const rolls = new Set<number>();
  for (let i = 1; i < 200; i++) rolls.add(M.appendMove(m, "a", i, 0, "{}", true, t0).dice);
  assert.deepEqual([...rolls].sort(), [1, 2, 3, 4, 5, 6]);
  assert.equal(M.appendMove(m, "a", 200, 0, "{}", false, t0).dice, 0, "a move that does not roll has no die");
});

test("after 30 seconds away, the other phone may play the seat with a bot", () => {
  const m = live();
  M.poll(m, "a", 0, t0 + 10_000);
  M.poll(m, "b", 0, t0 + 10_000);
  assert.equal(M.appendMove(m, "a", 0, 1, "{}", false, t0 + 35_000).ok, false, "b was here 25 s ago");
  assert.equal(M.appendMove(m, "a", 0, 1, "{}", false, t0 + 41_000).ok, true, "b gone 31 s: a's bot plays b's seat");
  assert.equal(m.moves[0].by, "a");
  const p = M.poll(m, "a", 0, t0 + 41_000);
  assert.deepEqual(p.away, [0, 31]);
  assert.equal(p.moves.length, 1);
  assert.deepEqual(M.poll(m, "b", 1, t0 + 42_000).moves, [], "a rejoining phone asks from where it is");
});

test("a win is paid once, when both players agree or the other has left", () => {
  const m = live();
  M.poll(m, "a", 0, t0 + 100_000);
  M.poll(m, "b", 0, t0 + 100_000);
  assert.equal(M.claim(m, "a", 0, t0 + 101_000), "pending", "b is still here and has not reported");
  assert.equal(M.unpaidWinner(m, t0 + 101_000), null);
  assert.equal(M.claim(m, "b", 0, t0 + 102_000), "agreed");
  assert.equal(M.unpaidWinner(m, t0 + 102_000), "a");
  m.paid.push("a");
  assert.equal(M.unpaidWinner(m, t0 + 103_000), null, "never paid twice");
  assert.equal(m.status, "over");

  const d = live();
  M.claim(d, "a", 0, t0 + 1000);
  assert.equal(M.claim(d, "b", 1, t0 + 2000), "disputed", "both say they won: coins only");
  assert.equal(M.unpaidWinner(d, t0 + 2000), null);

  const gone = live();
  M.poll(gone, "b", 0, t0 + 1000);
  assert.equal(M.claim(gone, "a", 0, t0 + 60_000), "agreed", "b left the match");
  assert.equal(M.unpaidWinner(gone, t0 + 60_000), "a");
});

test("an online result pays only a confirmed win, and a confirmed win can be credited later", () => {
  const p = R.newPlayer(t0);
  const day = R.dayKey(t0);
  R.roll(p, day, "a");
  const r: R.GameResult = {
    gameId: "ludo", score: 300, duration: 300, seed: 1, mode: R.GameMode.Online, level: R.BotLevel.Medium,
    won: true, tier: 0, ownWin: false, placement: 1, usedItem: false, opponentId: "b", privateRoom: false, matchId: "m1",
  };
  const pending = R.submitResult(p, r, t0 + 400_000, { startedAt: t0, confirmedWin: false, winPending: true }).reply;
  assert.ok(pending.accepted);
  assert.equal(pending.diamondsEarned, 0);
  assert.equal(pending.coinsEarned, R.Economy.OnlineMatchCoins);
  assert.match(pending.diamondNote, /opponent's result/);
  assert.equal(R.creditOnlineWin(p, "ludo", false, "b"), R.findGame("ludo")!.winOnline);
  assert.equal(p.notices.length, 1);

  const q = R.newPlayer(t0);
  R.roll(q, day, "c");
  const paid = R.submitResult(q, r, t0 + 400_000, { startedAt: t0, confirmedWin: true, winPending: false }).reply;
  assert.equal(paid.diamondsEarned, R.findGame("ludo")!.winOnline);
  const tooFast = R.submitResult(R.newPlayer(t0), { ...r, duration: 500 }, t0 + 60_000, { startedAt: t0, confirmedWin: true, winPending: false }).reply;
  assert.equal(tooFast.accepted, false, "a match cannot claim more time than has passed since it started");
});

test("a player who reported is never sent back into the match, and a settled match is over", () => {
  // the opponent quit: a finishes against the stand-in bot and reports
  const quit = live();
  M.poll(quit, "b", 0, t0 + 1000);
  assert.ok(M.rejoinable(quit, "a") && M.rejoinable(quit, "b"));
  assert.equal(M.claim(quit, "a", 0, t0 + 120_000), "agreed");
  assert.equal(quit.status, "over", "no one is waiting on b, so the match ends");
  assert.equal(M.rejoinable(quit, "a"), false, "a reported: not back into it");
  assert.equal(M.rejoinable(quit, "b"), false, "b left more than 30 s ago: the match is over");

  // still waiting on the other player: live for them, done for the reporter
  const wait = live();
  M.poll(wait, "b", 0, t0 + 100_000);
  assert.equal(M.claim(wait, "a", 0, t0 + 101_000), "pending");
  assert.equal(wait.status, "live");
  assert.equal(M.rejoinable(wait, "a"), false);
  assert.equal(M.rejoinable(wait, "b"), true);
  // b leaves without reporting: a's win becomes payable
  assert.equal(M.unpaidWinner(wait, t0 + 101_000), null);
  assert.equal(M.unpaidWinner(wait, t0 + 140_000), "a");

  // both say they won: disputed, and over
  const d = live();
  M.poll(d, "b", 0, t0 + 1000);
  M.claim(d, "a", 0, t0 + 2000);
  assert.equal(M.claim(d, "b", 1, t0 + 3000), "disputed");
  assert.equal(d.status, "over");

  assert.equal(M.rejoinable(live(), "stranger"), false);
});

test("a phone that rejoined late still counts the match's real length", () => {
  const p = R.newPlayer(t0);
  R.roll(p, R.dayKey(t0), "a");
  const r: R.GameResult = {
    gameId: "ludo", score: 300, duration: 8, seed: 1, mode: R.GameMode.Online, level: R.BotLevel.Medium,
    won: true, tier: 0, ownWin: false, placement: 1, usedItem: false, opponentId: "b", privateRoom: false, matchId: "m1",
  };
  // the match started 5 minutes ago; this phone's own clock says 8 seconds
  const late = R.submitResult(p, r, t0 + 300_000, { startedAt: t0, confirmedWin: true, winPending: false }).reply;
  assert.ok(late.accepted, late.rejectReason);
  assert.equal(late.diamondsEarned, R.findGame("ludo")!.winOnline);
  // but a match that really was short is still refused
  const q = R.newPlayer(t0);
  R.roll(q, R.dayKey(t0), "c");
  const short = R.submitResult(q, r, t0 + 9_000, { startedAt: t0, confirmedWin: true, winPending: false }).reply;
  assert.equal(short.accepted, false);
});

test("quick match at scale: everyone waiting is paired longest-waiting first, never twice or stale", () => {
  const waiting = [
    { uid: "c", name: "C", at: t0 - 3000 },
    { uid: "stale", name: "S", at: t0 - 30_000 },
    { uid: "a", name: "A", at: t0 - 9000 },
    { uid: "a", name: "A", at: t0 - 1000 },
    { uid: "b", name: "B", at: t0 - 5000 },
    { uid: "d", name: "D", at: t0 - 2000 },
    { uid: "e", name: "E", at: t0 - 500 },
  ];
  const pairs = M.pairUp(waiting, t0);
  assert.deepEqual(pairs.map(([x, y]) => x.uid + y.uid), ["ab", "cd"], "e is the odd one out and waits");
  assert.deepEqual(M.pairUp([], t0), []);
  const m = live();
  M.poll(m, "a", 0, t0 + 1000);
  assert.equal(M.seenIsStale(m, "a", t0 + 5000), false, "no write on every poll");
  assert.equal(M.seenIsStale(m, "a", t0 + 11_000), true, "but well inside the 30 s away limit");
});

test("an emote is one of six numbers, from a player of the match, not too often, and never touches the moves", () => {
  const m = M.newMatch("ludo", ["a", "b"], ["A", "B"], false, t0);
  assert.deepEqual(M.poll(m, "b", 0, t0).emotes, [{ e: -1, at: 0 }, { e: -1, at: 0 }], "none so far");
  assert.equal(M.emote(m, "stranger", 0, t0), null);
  for (const bad of [-1, 6, 1.5, NaN]) assert.equal(M.emote(m, "a", bad, t0), null, String(bad));
  const sent = M.emote(m, "a", 3, t0 + 100);
  assert.deepEqual(sent, { seat: 0, emote: { e: 3, at: t0 + 100 } });
  m.emotes = { [sent!.seat]: sent!.emote };
  assert.deepEqual(M.poll(m, "b", 0, t0 + 200).emotes[0], { e: 3, at: t0 + 100 }, "the other phone sees it");
  assert.equal(M.emote(m, "a", 1, t0 + 900), null, "too soon");
  assert.ok(M.emote(m, "b", 1, t0 + 900), "the other player has a clock of their own");
  assert.ok(M.emote(m, "a", 1, t0 + 1700));
  assert.equal(m.moves.length, 0);
  assert.ok(M.appendMove(m, "a", 0, 0, "{}", true, t0 + 1800).ok, "the next move is still the next move");
  m.status = "over";
  assert.equal(M.emote(m, "b", 1, t0 + 9000), null);
});
