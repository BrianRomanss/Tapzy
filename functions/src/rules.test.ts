// Run with: npm test
import { test } from "node:test";
import assert from "node:assert/strict";
import * as R from "./rules";

const day = "2026-12-01"; // a Tuesday
const noon = Date.parse(day + "T06:30:00Z"); // 12:00 IST

function fresh(): R.Player {
  const p = R.newPlayer(noon);
  R.roll(p, day);
  return p;
}

test("day keys use India time", () => {
  assert.equal(R.dayKey(Date.parse("2026-12-01T18:29:00Z")), "2026-12-01");
  assert.equal(R.dayKey(Date.parse("2026-12-01T18:31:00Z")), "2026-12-02");
  assert.equal(R.weekKey("2026-12-01"), "2026-11-30");
  assert.equal(R.weekKey("2026-11-30"), "2026-11-30");
});

test("three missions a day", () => {
  assert.equal(fresh().missions.length, R.Economy.MissionsPerDay);
});

test("login streak grows and resets", () => {
  const p = fresh();
  assert.equal(R.claimDailyLogin(p, day).coins, R.loginReward(1));
  assert.equal(R.claimDailyLogin(p, day).granted, false);
  const next = R.addDays(day, 1);
  R.roll(p, next);
  assert.equal(R.claimDailyLogin(p, next).streakDay, 2);
  const later = R.addDays(next, 3);
  R.roll(p, later);
  assert.equal(R.claimDailyLogin(p, later).streakDay, 1);
});

test("daily cap holds", () => {
  const p = fresh();
  assert.equal(R.grant(p, 70), 70);
  assert.equal(R.grant(p, 70), 30);
  assert.equal(R.grant(p, 5), 0);
  assert.equal(p.balance, 100);
});

test("a round needs a seed and can only be submitted once", () => {
  const p = fresh();
  const seed = R.startRound(p, "juice_slash", noon);
  const result = { gameId: "juice_slash", score: 100, duration: 10, seed };
  const first = R.submitResult(p, result, noon + 12_000).reply;
  assert.equal(first.accepted, true);
  assert.equal(first.coinsEarned >= R.Economy.FirstRoundReward, true);
  assert.equal(R.submitResult(p, result, noon + 13_000).reply.accepted, false);
  assert.equal(R.submitResult(p, { ...result, seed: 12345 }, noon).reply.accepted, false);
});

test("rounds cannot claim more time than really passed", () => {
  const p = fresh();
  const seed = R.startRound(p, "juice_slash", noon);
  const r = R.submitResult(p, { gameId: "juice_slash", score: 6000, duration: 100, seed }, noon + 5_000).reply;
  assert.equal(r.accepted, false);
  assert.equal(r.rejectReason, "Round time could not be verified.");
});

test("impossible scores are rejected", () => {
  const p = fresh();
  const seed = R.startRound(p, "juice_slash", noon);
  const r = R.submitResult(p, { gameId: "juice_slash", score: 1_000_000, duration: 10, seed }, noon + 10_000).reply;
  assert.equal(r.rejectReason, "Score could not be verified.");
});

test("double round pays once and uses up mission boosts", () => {
  const p = fresh();
  const seed = R.startRound(p, "juice_slash", noon);
  const reply = R.submitResult(p, { gameId: "juice_slash", score: 10, duration: 5, seed }, noon + 6_000).reply;
  const d = R.doubleRound(p);
  assert.equal(d.coins, reply.coinsEarned);
  assert.equal(R.doubleRound(p).ok, false);
});

test("names are checked", () => {
  assert.equal(R.validateName("  Ravi  "), "Ravi");
  assert.equal(R.validateName("ab"), null);
  assert.equal(R.validateName("<script>"), null);
  assert.equal(R.validateName("राहुल"), "राहुल");
});
