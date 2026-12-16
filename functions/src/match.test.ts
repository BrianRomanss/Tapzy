// Run with: npm test
import { test } from "node:test";
import assert from "node:assert/strict";
import * as M from "./match";
import * as R from "./rules";

const t0 = 1_800_000_000_000;

function live(): M.MatchDoc {
  return M.newMatch("ludo", ["a", "b"], ["Asha", "Bilal"], false, t0);
}

test("quick match pairs with a player who is still searching, else waits", () => {
  const me = { uid: "b", name: "Bilal", at: t0 };
  assert.deepEqual(M.pairOrWait(undefined, me), { queue: me });
  const fresh = { uid: "a", name: "Asha", at: t0 - 5_000 };
  assert.equal(M.pairOrWait(fresh, me).partner?.uid, "a");
  assert.equal(M.pairOrWait(fresh, me).queue, null);
  const stale = { uid: "a", name: "Asha", at: t0 - 60_000 };
  assert.equal(M.pairOrWait(stale, me).partner, undefined, "someone who stopped searching is not paired");
  assert.equal(M.pairOrWait({ ...me, at: t0 - 1 }, me).partner, undefined, "never with yourself");
});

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
