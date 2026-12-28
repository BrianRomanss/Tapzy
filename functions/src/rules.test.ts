// Run with: npm test
// The GDD v2 rules on the server: the same ground rules as Assets/Tapzy/Tests/Editor/EconomyTests.cs.
import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import * as R from "./rules";

const uid = "player1";
const day = "2026-12-01"; // a Tuesday
const noon = (key: string) => Date.parse(key + "T06:30:00Z"); // 12:00 IST

function fresh(key = day): R.Player {
  const p = R.newPlayer(noon(key));
  R.roll(p, key, uid);
  return p;
}

function result(over: Partial<R.GameResult>): R.GameResult {
  return {
    gameId: "carrom", score: 100, duration: 120, seed: 0, mode: R.GameMode.Bot, level: R.BotLevel.Medium,
    won: true, tier: 0, ownWin: false, placement: 1, usedItem: false, opponentId: "", privateRoom: false, ...over,
  };
}

/** Starts and submits a round the honest way: the seed comes from startRound and enough time passes. */
function play(p: R.Player, over: Partial<R.GameResult>, key = day) {
  const r = result(over);
  const start = noon(key);
  r.seed = R.startRound(p, r.gameId, start);
  return R.submitResult(p, r, start + (r.duration + 1) * 1000).reply;
}

test("day keys use India time", () => {
  assert.equal(R.dayKey(Date.parse("2026-12-01T18:29:00Z")), "2026-12-01");
  assert.equal(R.dayKey(Date.parse("2026-12-01T18:31:00Z")), "2026-12-02");
  assert.equal(R.weekKey("2026-12-01"), "2026-11-30");
  assert.equal(R.secondsToMidnight(Date.parse("2026-12-01T18:29:00Z")), 60);
});

test("three daily and five weekly missions, with a solo and a board mission each day", () => {
  const p = fresh();
  assert.equal(p.missions.length, R.Economy.DailyMissions);
  assert.equal(p.weekly.length, R.Economy.WeeklyMissions);
  const kinds = p.missions.filter((m) => m.gameId).map((m) => R.isBoard(R.findGame(m.gameId)!));
  assert.ok(kinds.includes(true) && kinds.includes(false));
  assert.deepEqual(fresh().missions.map((m) => m.description), p.missions.map((m) => m.description), "the same all day");
});

test("check-in pays 50 plus 10 per streak day, up to 150, once a day", () => {
  const p = fresh();
  assert.equal(R.checkIn(p, day).coins, 50);
  assert.equal(R.checkIn(p, day).ok, false);
  let key = day;
  const paid: number[] = [];
  for (let i = 1; i <= 12; i++) {
    key = R.addDays(day, i);
    R.roll(p, key, uid);
    paid.push(R.checkIn(p, key).coins);
  }
  assert.deepEqual(paid.slice(0, 3), [60, 70, 80]);
  assert.equal(Math.max(...paid), R.Economy.CheckInMax);
});

test("restores cost 5, 10, then 20 Embers, at most 3 a month, never before joining", () => {
  const p = fresh("2026-12-01");
  const key = "2026-12-10";
  R.roll(p, key, uid);
  assert.equal(R.restoreDay(p, key, 3).ok, false, "no Embers yet");
  p.embers = 30;
  assert.equal(R.restoreDay(p, key, 3).ok, true);
  assert.equal(p.embers, 25);
  assert.equal(R.restoreDay(p, key, 4).ok, true);
  assert.equal(p.embers, 15, "the second costs 10");
  assert.equal(R.restoreDay(p, key, 5).ok, false, "the third costs 20: more than is left");
  p.embers = 20; // earned from missions meanwhile (the wallet caps at 30, so 35 can never be held at once)
  assert.equal(R.restoreDay(p, key, 5).ok, true);
  assert.equal(p.embers, 0);
  p.embers = 30;
  assert.equal(R.restoreDay(p, key, 6).ok, false, "a 4th restore is not allowed");
  const late = fresh("2026-12-05");
  late.embers = 10;
  R.roll(late, key, uid);
  assert.equal(R.restoreDay(late, key, 2).ok, false, "joined after that day");
  assert.equal(R.restoreDay(late, key, 10).ok, false, "today is not a past day");
});

test("chests need 7, 14, 21, 28 check-ins; the 28th also gives the monthly exclusive", () => {
  const p = fresh("2026-12-01");
  assert.equal(R.openChest(p, day, 0).ok, false);
  for (let d = 1; d <= 28; d++) {
    const key = `2026-12-${String(d).padStart(2, "0")}`;
    R.roll(p, key, uid);
    R.checkIn(p, key);
  }
  const key = "2026-12-28";
  assert.deepEqual([0, 1, 2, 3].map((i) => R.openChest(p, key, i).diamonds), [10, 15, 20, 30]);
  assert.equal(p.diamondsToday, 0, "chests are extras: they do not use up the daily 50");
  assert.equal(R.openChest(p, key, 0).ok, false, "once each");
  assert.ok(p.ownedSkins.includes(R.monthlyExclusiveId(2026, 12)));
  R.roll(p, "2027-01-01", uid);
  assert.deepEqual(p.chestsOpened, [], "chests reset on the 1st");
});

test("the spin pays coins only: the free spin, then one after an ad", () => {
  const p = fresh();
  assert.equal(R.spin(p, true).ok, false, "free spin first");
  const free = R.spin(p, false, 7);
  assert.equal(free.coins, 500);
  assert.equal(p.diamonds, 0);
  assert.equal(R.spin(p, false).ok, false);
  assert.equal(R.spin(p, true).ok, true);
  assert.equal(R.spin(p, true).ok, false);
  const counts = new Array(8).fill(0);
  for (let i = 0; i < 100; i++) counts[R.pickSpinWedge((t) => i % t)]++;
  assert.deepEqual(counts, R.Economy.SpinChance, "the published odds");
});

test("board wins pay by bot level, inside the game's daily limit", () => {
  const p = fresh();
  assert.equal(play(p, { level: R.BotLevel.Easy }).diamondsEarned, 0, "Easy pays coins only");
  assert.equal(play(p, { level: R.BotLevel.Medium }).diamondsEarned, 1);
  assert.equal(play(p, { level: R.BotLevel.Hard }).diamondsEarned, 2);
  assert.equal(play(p, { won: false }).diamondsEarned, 0, "a loss pays coins only");
  assert.equal(play(p, { won: false }).coinsEarned, R.Economy.BotMatchCoins);
  assert.equal(play(p, { level: R.BotLevel.Hard }).diamondsEarned, 2, "3 earlier + 2 = Carrom's limit of 5");
  const capped = play(p, { level: R.BotLevel.Hard });
  assert.equal(capped.diamondsEarned, 0);
  assert.match(capped.diamondNote, /limit reached/);
  R.roll(p, R.addDays(day, 1), uid);
  assert.equal(play(p, { level: R.BotLevel.Hard }, R.addDays(day, 1)).diamondsEarned, 2, "the limit resets the next day");
});

test("pass-and-play and continued rounds pay coins only; modes must fit the game", () => {
  const p = fresh();
  const pp = play(p, { mode: R.GameMode.PassAndPlay });
  assert.ok(pp.accepted);
  assert.equal(pp.diamondsEarned, 0);
  assert.equal(pp.won, false, "never a win: one person can play every side");
  assert.equal(play(p, { mode: R.GameMode.Solo }).accepted, false, "a board game is not solo");
  assert.equal(play(p, { gameId: "block_fit", mode: R.GameMode.Bot, score: 2000, duration: 60 }).accepted, false);
  assert.equal(play(p, { mode: R.GameMode.Online }).accepted, false, "an online result must come with its match");
  const continued = play(p, { gameId: "block_fit", mode: R.GameMode.Solo, score: 5000, duration: 120, usedItem: true });
  assert.ok(continued.accepted);
  assert.equal(continued.diamondsEarned, 0);
});

test("solo games pay 1 or 2 diamonds by target, and 10 to 40 coins by score", () => {
  const p = fresh();
  const solo = { gameId: "block_fit", mode: R.GameMode.Solo, duration: 120 };
  assert.equal(play(p, { ...solo, score: 1000 }).diamondsEarned, 0);
  assert.equal(play(p, { ...solo, score: 1500 }).diamondsEarned, 1);
  const two = play(p, { ...solo, score: 4000 });
  assert.equal(two.diamondsEarned, 2);
  assert.equal(two.coinsEarned, R.Economy.SoloCoinsMax);
  assert.equal(play(p, { ...solo, score: 0 }).coinsEarned, R.Economy.SoloCoinsMin);
});

test("a round needs a seed, counts once, and cannot claim more time or score than possible", () => {
  const p = fresh();
  const r = result({});
  r.seed = 12345;
  assert.equal(R.submitResult(p, r, noon(day)).reply.rejectReason, "This round was already submitted.");
  r.seed = R.startRound(p, "carrom", noon(day));
  assert.match(R.submitResult(p, r, noon(day) + 10_000).reply.rejectReason, /time could not be verified/);
  r.seed = R.startRound(p, "carrom", noon(day));
  r.score = 10_000_000;
  assert.match(R.submitResult(p, r, noon(day) + 200_000).reply.rejectReason, /Score could not be verified/);
  assert.throws(() => R.startRound(p, "nope", 0), R.RuleError);
});

test("missions pay diamonds, coins and Embers once; Embers cap at 30; the bonus needs all three", () => {
  const p = fresh();
  assert.equal(R.claimMission(p, R.DailyBonusId).ok, false);
  for (const m of p.missions) m.completed = true;
  p.embers = 29;
  const first = R.claimMission(p, p.missions[0].id);
  assert.equal(first.diamonds, R.Economy.DailyMissionDiamonds);
  assert.equal(first.coins, R.Economy.DailyMissionCoins);
  assert.equal(first.embers, 1);
  assert.equal(R.claimMission(p, p.missions[0].id).ok, false, "once");
  assert.equal(R.claimMission(p, p.missions[1].id).embers, 0, "the Ember wallet is full");
  const bonus = R.claimMission(p, R.DailyBonusId);
  assert.equal(bonus.diamonds, R.Economy.DailyBonusDiamonds);
  assert.equal(R.claimMission(p, R.DailyBonusId).ok, false);
});

test("missions progress from rounds", () => {
  const p = fresh();
  const board = p.missions.find((m) => m.gameId && R.isBoard(R.findGame(m.gameId)!))!;
  const reply = play(p, { gameId: board.gameId, level: R.BotLevel.Medium, won: true });
  assert.ok(board.progress >= 1);
  assert.ok(board.completed === board.progress >= board.target);
  if (board.completed) assert.ok(reply.missionsDone.includes(board.description));
});

test("skins are bought with coins or diamonds, never a mix, and equipped", () => {
  const p = fresh();
  assert.equal(R.buySkin(p, "carrom.red_lacquer", false).ok, false, "no coins yet");
  p.coins = 1500;
  assert.equal(R.buySkin(p, "carrom.red_lacquer", false).ok, true);
  assert.equal(p.coins, 0);
  assert.equal(p.equipped["carrom/Board"], "carrom.red_lacquer", "a new skin is equipped");
  assert.equal(R.buySkin(p, "carrom.red_lacquer", true).ok, false, "already owned");
  p.diamonds = 150;
  assert.equal(R.buySkin(p, "carrom.neon_night", true).ok, true);
  assert.equal(p.diamonds, 0);
  assert.equal(R.buySkin(p, "carrom.classic_wood", false).ok, false, "defaults are not for sale");
  assert.equal(R.equipSkin(p, "carrom.classic_wood").ok, true);
  assert.equal(p.equipped["carrom/Board"], undefined, "the default look is not stored");
  assert.equal(R.equipSkin(p, "carrom.galaxy_swirl").ok, false, "buy it first");
});

test("a month's set is owned once and can be equipped in every slot of every game", () => {
  const p = fresh();
  assert.equal(R.equipSkin(p, "exclusive.2026_12/carrom/Board").ok, false, "not before the chest");
  p.ownedSkins.push(R.monthlyExclusiveId(2026, 12));
  const slots = new Set(R.skins.map((s) => `${s.gameId}/${s.slot}`));
  assert.equal(slots.size, 14);
  for (const slot of slots) {
    const id = `exclusive.2026_12/${slot}`;
    const r = R.equipSkin(p, id);
    assert.equal(r.ok, true, id);
    assert.equal(r.message, "December Gold equipped");
    assert.equal(p.equipped[slot], id);
    assert.equal(R.equipSkin(p, `exclusive.2027_01/${slot}`).ok, false, "January's chest was not opened");
    assert.equal(R.buySkin(p, id, true).ok, false, "never sold");
  }
  for (const bad of ["exclusive.2026_12", "exclusive.2026_13/carrom/Board", "exclusive.2026_12/carrom/Dice", "exclusive.2026_12/chess/Board", "exclusive.2026_12/carrom/Board/x"])
    assert.equal(R.equipSkin(p, bad).ok, false, bad);
  R.equipSkin(p, "carrom.classic_wood");
  assert.equal(p.equipped["carrom/Board"], undefined, "back to the default look");
});

test("a v1 player moves to v2 keeping their coins and bests", () => {
  const v1 = { displayName: "Old", createdDay: "2026-11-01", sessions: 9, balance: 777, earnedToday: 50, bests: { carrom: { best: 5, week: "", weekBest: 0 } } };
  const p = R.upgrade(v1 as unknown as Partial<R.Player>);
  assert.equal(p.schema, R.Schema);
  assert.equal(p.coins, 777);
  assert.equal(p.diamonds, 0);
  assert.equal(p.bests.carrom.best, 5);
  assert.equal((p as unknown as Record<string, unknown>).balance, undefined);
  assert.equal(R.upgrade(p).coins, 777, "a v2 player is left alone");
});

test("the state has every field the app reads", () => {
  const p = fresh();
  R.checkIn(p, day);
  const s = R.toState(uid, p, day, { google: false, phone: false, label: "" }, noon(day));
  assert.equal(s.games.length, R.games.length);
  assert.equal(s.calendar.today, 1);
  assert.equal(s.calendar.checkedInToday, true);
  assert.equal(s.calendar.monthName, "December");
  assert.equal(s.calendar.daysInMonth, 31);
  assert.equal(s.calendar.firstWeekday, 1, "1 Dec 2026 is a Tuesday");
  assert.equal(s.spin.freeReady, true);
  assert.equal(s.diamondsDailyMax, 50);
  assert.equal(s.isGuest, true);
  for (const key of ["coins", "diamonds", "embers", "missions", "weekly", "ownedSkins", "equipped", "bests", "dailyResetSeconds"])
    assert.ok(key in s, key);
});

test("gift cards are priced in diamonds", () => {
  assert.deepEqual(R.giftCards.find((c) => c.id === "amazonpay_10"), { id: "amazonpay_10", brand: "Amazon Pay", rupees: 10, price: 3000 });
});

test("a gift card needs a signed-in adult, a 14-day-old account, no pending request and the diamonds", () => {
  const p = fresh("2026-12-01");
  const card = R.giftCards.find((c) => c.id === "amazonpay_10")!;
  const phone = { google: false, phone: true, label: "+91 ••••• 1234" };
  const later = "2026-12-20";
  p.diamonds = 3000;
  assert.match(R.redemptionRefusal(p, { google: false, phone: false, label: "" }, later, card, true)!, /Sign in/, "guests cannot redeem");
  assert.match(R.redemptionRefusal(p, phone, later, card, false)!, /18/, "18+ must be confirmed");
  assert.match(R.redemptionRefusal(p, phone, "2026-12-10", card, true)!, /14 days old to redeem \(5 to go\)/);
  assert.equal(R.redemptionRefusal(p, phone, later, card, true), null);
  p.diamonds = 2999;
  assert.match(R.redemptionRefusal(p, phone, later, card, true)!, /Not enough diamonds/);
  p.diamonds = 9000;
  p.redemptions.push({ id: "r1", brand: "Amazon Pay", rupees: 10, price: 3000, status: "pending", code: "", note: "", day: later });
  assert.match(R.redemptionRefusal(p, phone, later, card, true)!, /waiting for review/, "one request at a time");
});

test("names are checked", () => {
  assert.equal(R.validateName("ab"), null);
  assert.equal(R.validateName("Raj_99"), "Raj_99");
  assert.equal(R.validateName("नमस्ते"), "नमस्ते");
  assert.equal(R.validateName("<script>"), null);
});

test("writes sample replies for the Unity contract test", () => {
  // Assets/Tapzy/Tests/Editor/ServerContractTests.cs reads these with JsonUtility, the way the app does
  const p = fresh();
  R.checkIn(p, day);
  p.coins = 2000;
  R.buySkin(p, "carrom.red_lacquer", false);
  const round = play(p, { level: R.BotLevel.Hard });
  const state = R.toState(uid, p, day, { google: true, phone: false, label: "a@b.c" }, noon(day));
  const dir = join(__dirname, "..", "fixtures");
  mkdirSync(dir, { recursive: true });
  writeFileSync(join(dir, "state.json"), JSON.stringify({ result: { state } }, null, 2));
  writeFileSync(join(dir, "round.json"), JSON.stringify({ result: { ...round, state } }, null, 2));
});
