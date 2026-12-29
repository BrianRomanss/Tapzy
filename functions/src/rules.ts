// The GDD v2 economy: coins, diamonds and Embers, per-game diamond limits, the monthly calendar,
// the daily spin, daily and weekly missions, and skins. A straight port of
// Assets/Tapzy/Core/LocalBackend.cs and Rules.cs, but here it runs on the server with the server's
// clock (India time), so it cannot be cheated by editing the app or the phone's date. Nothing in this
// file touches the database: index.ts loads a Player, calls these functions, and saves the result in
// one transaction.
//
// The reply shapes match the C# classes the app reads with JsonUtility (PlayerState, RoundReply,
// ActionReply, SpinReply in Models.cs) field for field; enums travel as their numbers.
//
// Ground rules (GDD): diamonds come only from wins, missions and calendar chests; Embers only from
// missions and only restore calendar days; nothing sells diamonds or Embers or turns coins into them.

import { randomInt } from "crypto";
import catalogueJson from "./catalogue.json";
import skinsJson from "./skins.json";

// Keep in step with Assets/Tapzy/Core/Models.cs (Economy).
export const Economy = {
  DiamondsPerRupee: 300,
  DiamondsDailyMax: 50,

  SoloCoinsMin: 10,
  SoloCoinsMax: 40,
  BotMatchCoins: 30,
  OnlineMatchCoins: 50,
  PassAndPlayCoins: 20,

  CheckInBase: 50,
  CheckInPerStreakDay: 10,
  CheckInMax: 150,
  ChestAt: [7, 14, 21, 28],
  ChestDiamonds: [10, 15, 20, 30],
  RestoreCost: [5, 10, 20],

  EmberCap: 30,

  DailyMissions: 3,
  WeeklyMissions: 5,
  DailyMissionDiamonds: 4,
  DailyMissionCoins: 50,
  DailyMissionEmbers: 1,
  DailyBonusDiamonds: 4,
  DailyBonusEmbers: 1,
  WeeklyMissionDiamonds: 8,
  WeeklyMissionCoins: 200,
  WeeklyMissionEmbers: 2,

  SpinCoins: [20, 40, 60, 100, 150, 200, 300, 500],
  SpinChance: [25, 22, 18, 14, 10, 6, 3, 2],

  PrivateRoomDiamondWins: 2,

  LeaderboardReward: 2000,
  LeaderboardWinners: 10,
  RedeemMinAccountAgeDays: 14,
};

export function checkInCoins(streakBefore: number): number {
  return Math.min(Economy.CheckInMax, Economy.CheckInBase + Economy.CheckInPerStreakDay * Math.max(0, streakBefore));
}

/** Embers for the next restore this month, or -1 when none is left. */
export function restoreCostFor(used: number): number {
  return used >= 0 && used < Economy.RestoreCost.length ? Economy.RestoreCost[used] : -1;
}

// ---------- catalogue (exported from Unity: Tapzy > Online > Export Catalogue For Server) ----------

export interface GameDef {
  id: string;
  title: string;
  kind: string; // "Arcade" or "Board"
  order: number;
  diamondLimit: number;
  target1: number;
  target2: number;
  maxScorePerSecond: number;
  scoreBase: number;
  minDuration: number;
  missionScore: number;
  winMedium: number;
  winHard: number;
  winOnline: number;
  botLevels: boolean;
  passAndPlay: boolean;
}

export const games: GameDef[] = (catalogueJson as GameDef[]).slice().sort((a, b) => a.order - b.order);
export const findGame = (id: string) => games.find((g) => g.id === id);
export const isBoard = (g: GameDef) => g.kind === "Board";
const shortTitle = (g: GameDef) => (g.title.startsWith("Tapzy ") ? g.title.slice(6) : g.title);

export interface SkinDef {
  id: string;
  gameId: string;
  slot: string;
  name: string;
  tier: string; // Default, Common, Rare, Epic, Exclusive
  forSale: boolean;
  coinPrice: number;
  diamondPrice: number;
}

export const skins: SkinDef[] = skinsJson as SkinDef[];
export const findSkin = (id: string): SkinDef | undefined => skins.find((s) => s.id === id) ?? monthSkin(id);

const MONTHS = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

/**
 * A month's set from the 28-day chest is owned once ("exclusive.2026_12") and works in every slot of every game:
 * "exclusive.2026_12/carrom/Board" is December Gold on the Carrom board. Same as Skins.Find in Core/Skins.cs.
 */
function monthSkin(id: string): SkinDef | undefined {
  const m = /^exclusive\.\d{4}_(0[1-9]|1[0-2])\/([a-z_]+)\/([A-Za-z]+)$/.exec(id);
  if (!m || !skins.some((s) => s.gameId === m[2] && s.slot === m[3])) return undefined;
  return { id, gameId: m[2], slot: m[3], name: `${MONTHS[Number(m[1]) - 1]} Gold`, tier: "Exclusive", forSale: false, coinPrice: 0, diamondPrice: 0 };
}

/** What a player must own to equip a skin. */
const ownId = (s: SkinDef) => (s.tier === "Exclusive" ? s.id.split("/")[0] : s.id);
export const monthlyExclusiveId = (year: number, month: number) => `exclusive.${year}_${String(month).padStart(2, "0")}`;

export interface GiftCard { id: string; brand: string; rupees: number; price: number; }

/** Gift cards, priced in diamonds (the only currency that becomes a gift card). */
export const giftCards: GiftCard[] = ["Amazon Pay", "Google Play"].flatMap((brand) =>
  [10, 25, 50].map((rupees) => ({
    id: brand.replace(/ /g, "").toLowerCase() + "_" + rupees,
    brand,
    rupees,
    price: rupees * Economy.DiamondsPerRupee,
  })));

// ---------- time (India Standard Time: the day rolls over at midnight IST) ----------

const IST_OFFSET_MS = 5.5 * 60 * 60 * 1000;
const DAY_MS = 24 * 60 * 60 * 1000;

export function dayKey(nowMs: number): string {
  return new Date(nowMs + IST_OFFSET_MS).toISOString().slice(0, 10);
}

export function addDays(key: string, days: number): string {
  return new Date(Date.parse(key + "T00:00:00Z") + days * DAY_MS).toISOString().slice(0, 10);
}

/** 0 = Monday ... 6 = Sunday. */
export function sinceMonday(key: string): number {
  return (new Date(key + "T00:00:00Z").getUTCDay() + 6) % 7;
}

/** The Monday that starts the week containing `key`. */
export function weekKey(key: string): string {
  return addDays(key, -sinceMonday(key));
}

export function daysBetween(from: string, to: string): number {
  return Math.round((Date.parse(to + "T00:00:00Z") - Date.parse(from + "T00:00:00Z")) / DAY_MS);
}

/** Days since 2000-01-01, as LocalBackend counts them. */
export const dayNumber = (key: string) => daysBetween("2000-01-01", key);
export const keyOfDay = (n: number) => addDays("2000-01-01", n);
const monthKey = (key: string) => key.slice(0, 7);
const daysInMonth = (year: number, month: number) => new Date(Date.UTC(year, month, 0)).getUTCDate();
const MonthNames = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

/** Seconds from now until the next midnight in India. */
export function secondsToMidnight(nowMs: number): number {
  const local = nowMs + IST_OFFSET_MS;
  return Math.max(0, Math.ceil((DAY_MS - (local % DAY_MS)) / 1000));
}

// ---------- enums (same numbers as C#) ----------

export enum GameMode { Solo = 0, Bot = 1, PassAndPlay = 2, Online = 3 }
export enum BotLevel { Easy = 0, Medium = 1, Hard = 2 }
export enum MissionType { PlayDifferentGames = 0, ScoreInGame = 1, FinishGame = 2, WinGame = 3, WinHardBot = 4, CheckInDays = 5 }

// ---------- player document ----------

/** Matches C# MissionState. */
export interface Mission {
  id: string;
  type: MissionType;
  gameId: string;
  target: number;
  progress: number;
  completed: boolean;
  claimed: boolean;
  weekly: boolean;
  description: string;
  coins: number;
  diamonds: number;
  embers: number;
}

export interface Best { best: number; week: string; weekBest: number; }
export interface OpenRound { seed: number; gameId: string; at: number; }
export interface GameDay { diamondsToday: number; rounds: number; }

export interface RedemptionInfo {
  id: string;
  brand: string;
  rupees: number;
  price: number;
  status: "pending" | "sent" | "rejected";
  code: string;
  note: string;
  day: string;
}

export const Schema = 2;

export interface Player {
  schema: number;
  displayName: string;
  createdDay: string;
  sessions: number;

  coins: number;
  diamonds: number;
  embers: number;

  // today
  day: string;
  diamondsToday: number;
  games: Record<string, GameDay>;
  limitHitYesterday: string[];
  missions: Mission[];
  dailyBonusClaimed: boolean;
  privateWins: Record<string, number>;

  // this week
  week: string;
  weekly: Mission[];
  gamesThisWeek: string[];

  // calendar: day numbers since 2000-01-01, kept across months for the streak
  checkedDays: number[];
  restoredDays: number[];
  month: string;
  chestsOpened: number[];
  restoresUsed: number;

  // spin
  freeSpinUsed: boolean;
  adSpinUsed: boolean;
  lastSpinCoins: number;
  lastSpinDay: string;

  bests: Record<string, Best>;
  openRounds: OpenRound[];
  lastGameId: string;
  lastRoundCoins: number;

  ownedSkins: string[];
  /** "gameId/slot" to skin id; default skins are not stored. */
  equipped: Record<string, string>;

  redemptions: RedemptionInfo[];
  /** Messages shown once on the next call (leaderboard prizes, redemption updates, refunds). */
  notices: string[];

  /** The online match this player is in (to rejoin after a disconnect), or "". */
  match: string;
}

export function newPlayer(nowMs: number): Player {
  return {
    schema: Schema,
    displayName: "Player" + randomInt(1000, 10000),
    createdDay: dayKey(nowMs),
    sessions: 0,
    coins: 0,
    diamonds: 0,
    embers: 0,
    day: "",
    diamondsToday: 0,
    games: {},
    limitHitYesterday: [],
    missions: [],
    dailyBonusClaimed: false,
    privateWins: {},
    week: "",
    weekly: [],
    gamesThisWeek: [],
    checkedDays: [],
    restoredDays: [],
    month: "",
    chestsOpened: [],
    restoresUsed: 0,
    freeSpinUsed: false,
    adSpinUsed: false,
    lastSpinCoins: 0,
    lastSpinDay: "",
    bests: {},
    openRounds: [],
    lastGameId: "",
    lastRoundCoins: 0,
    ownedSkins: [],
    equipped: {},
    redemptions: [],
    notices: [],
    match: "",
  };
}

/**
 * Fills in fields added after a player document was first created, and moves a v1 player onto v2:
 * the v1 coin balance stays as coins; the v1 daily cap, login streak and missions are dropped.
 */
export function upgrade(doc: Partial<Player> & { balance?: number }): Player {
  const fresh = newPlayer(Date.now());
  if (doc.schema !== Schema) {
    const v1 = doc as Record<string, unknown>;
    return {
      ...fresh,
      displayName: (v1.displayName as string) ?? fresh.displayName,
      createdDay: (v1.createdDay as string) ?? fresh.createdDay,
      sessions: (v1.sessions as number) ?? 0,
      coins: Math.max(0, (v1.balance as number) ?? 0),
      bests: (v1.bests as Record<string, Best>) ?? {},
      redemptions: (v1.redemptions as RedemptionInfo[]) ?? [],
      notices: (v1.notices as string[]) ?? [],
    };
  }
  const { balance: _old, ...rest } = doc;
  return { ...fresh, ...rest } as Player;
}

// ---------- seeded choices (missions are the same all day for a player) ----------

function hash(s: string): number {
  let h = 2166136261;
  for (let i = 0; i < s.length; i++) h = Math.imul(h ^ s.charCodeAt(i), 16777619);
  return h >>> 0;
}

/** A small seeded generator (mulberry32): next(n) is 0..n-1. */
function seeded(seed: string) {
  let a = hash(seed);
  return {
    next(n: number): number {
      a = (a + 0x6d2b79f5) >>> 0;
      let t = a;
      t = Math.imul(t ^ (t >>> 15), t | 1);
      t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
      const r = ((t ^ (t >>> 14)) >>> 0) / 4294967296;
      return Math.floor(r * n);
    },
  };
}

// ---------- the day, week and month ----------

/** Starts a new day, week or month if the date changed. */
export function roll(p: Player, today: string, uid: string): void {
  const month = monthKey(today);
  if (p.month !== month) {
    // unopened chests are lost on the 1st; the streak carries on
    p.month = month;
    p.chestsOpened = [];
    p.restoresUsed = 0;
  }

  const week = weekKey(today);
  if (p.week !== week || p.weekly.length === 0) {
    p.week = week;
    p.gamesThisWeek = [];
    p.weekly = makeWeekly(week, uid);
    updateCheckInMissions(p, today);
  }

  if (p.day !== today) {
    p.limitHitYesterday = [];
    if (p.day === addDays(today, -1))
      for (const [gameId, d] of Object.entries(p.games)) {
        const def = findGame(gameId);
        if (def && def.diamondLimit > 0 && d.diamondsToday >= def.diamondLimit) p.limitHitYesterday.push(gameId);
      }
    p.day = today;
    p.diamondsToday = 0;
    p.games = {};
    p.privateWins = {};
    p.freeSpinUsed = p.adSpinUsed = false;
    p.lastRoundCoins = 0;
    p.dailyBonusClaimed = false;
    p.missions = makeDaily(p, today, uid);
  } else if (p.missions.length === 0) {
    p.missions = makeDaily(p, today, uid);
  }

  // keep the calendar history bounded: a year is plenty for any streak display
  const cutoff = dayNumber(today) - 400;
  p.checkedDays = p.checkedDays.filter((d) => d >= cutoff);
  p.restoredDays = p.restoredDays.filter((d) => d >= cutoff);
}

function daily(type: MissionType, gameId: string, target: number, description: string): Mission {
  return {
    id: "", type, gameId, target, progress: 0, completed: false, claimed: false, weekly: false, description,
    coins: Economy.DailyMissionCoins, diamonds: Economy.DailyMissionDiamonds, embers: Economy.DailyMissionEmbers,
  };
}

function weeklyMission(type: MissionType, gameId: string, target: number, description: string): Mission {
  return {
    id: "", type, gameId, target, progress: 0, completed: false, claimed: false, weekly: true, description,
    coins: Economy.WeeklyMissionCoins, diamonds: Economy.WeeklyMissionDiamonds, embers: Economy.WeeklyMissionEmbers,
  };
}

const n0 = (v: number) => v.toLocaleString("en-US");

/**
 * Three daily missions: at least one solo-game and one board-game mission, none online, and never one
 * for a game whose diamond limit the player hit yesterday.
 */
export function makeDaily(p: Player, today: string, uid: string): Mission[] {
  const list: Mission[] = [];
  if (games.length === 0) return list;
  let pool = games.filter((g) => !p.limitHitYesterday.includes(g.id));
  if (pool.length === 0) pool = games;
  let solo = pool.filter((g) => !isBoard(g));
  let board = pool.filter(isBoard);
  if (solo.length === 0) solo = games.filter((g) => !isBoard(g));
  if (board.length === 0) board = games.filter(isBoard);
  const rng = seeded(today + uid);

  let s: GameDef | undefined;
  let b: GameDef | undefined;
  if (solo.length > 0) {
    s = solo[rng.next(solo.length)];
    list.push(daily(MissionType.ScoreInGame, s.id, s.missionScore, `Score ${n0(s.missionScore)} in ${shortTitle(s)}`));
  }
  if (board.length > 0) {
    b = board[rng.next(board.length)];
    list.push(rng.next(2) === 0
      ? daily(MissionType.FinishGame, b.id, 1, `Finish a ${shortTitle(b)} match`)
      : daily(MissionType.WinGame, b.id, 1, `Win a ${shortTitle(b)} match`));
  }
  const others = pool.filter((g) => g !== s && g !== b);
  if (others.length > 0 && rng.next(2) === 0) {
    const o = others[rng.next(others.length)];
    list.push(isBoard(o)
      ? daily(MissionType.FinishGame, o.id, 2, `Finish 2 ${shortTitle(o)} matches`)
      : daily(MissionType.FinishGame, o.id, 2, `Play 2 rounds of ${shortTitle(o)}`));
  } else {
    const count = Math.min(3, games.length);
    list.push(daily(MissionType.PlayDifferentGames, "", count, `Play ${count} different games`));
  }
  list.forEach((m, i) => (m.id = `d${today}_${i}`));
  return list;
}

export function makeWeekly(week: string, uid: string): Mission[] {
  const list: Mission[] = [];
  if (games.length === 0) return list;
  const rng = seeded(week + uid);
  const solo = games.filter((g) => !isBoard(g));
  const board = games.filter(isBoard);
  const variety = Math.min(5, games.length);
  list.push(weeklyMission(MissionType.PlayDifferentGames, "", variety, `Play ${variety} different games`));
  if (board.some((g) => g.botLevels)) list.push(weeklyMission(MissionType.WinHardBot, "", 3, "Win 3 matches against a Hard bot"));
  list.push(weeklyMission(MissionType.CheckInDays, "", 6, "Check in 6 days this week"));
  if (board.length > 0) {
    const b = board[rng.next(board.length)];
    list.push(weeklyMission(MissionType.FinishGame, b.id, 5, `Finish 5 ${shortTitle(b)} matches`));
  }
  if (solo.length > 0) {
    const s = solo[rng.next(solo.length)];
    list.push(weeklyMission(MissionType.WinGame, s.id, 5, `Reach the target in ${shortTitle(s)} 5 times`));
  }
  list.forEach((m, i) => (m.id = `w${week}_${i}`));
  return list;
}

function updateCheckInMissions(p: Player, today: string) {
  const monday = dayNumber(weekKey(today));
  const todayN = dayNumber(today);
  const count = p.checkedDays.filter((d) => d >= monday && d <= todayN).length;
  for (const m of p.weekly) {
    if (m.type !== MissionType.CheckInDays || m.completed) continue;
    m.progress = Math.min(m.target, count);
    m.completed = m.progress >= m.target;
  }
}

// ---------- currencies ----------

/**
 * Adds diamonds. Only games, daily missions and the daily bonus count toward "diamonds today" (the daily 50 is
 * 34 from games plus 16 from those); chests and weekly missions are extras on top, or a chest day would fill the
 * bar and the games would think they could no longer pay.
 */
function grantDiamonds(p: Player, n: number, countsToday = true) {
  if (n <= 0) return;
  p.diamonds += n;
  if (countsToday) p.diamondsToday += n;
}

/** Adds Embers up to the wallet cap of 30 and returns how many were added. */
function grantEmbers(p: Player, n: number): number {
  const granted = Math.max(0, Math.min(n, Economy.EmberCap - p.embers));
  p.embers += granted;
  return granted;
}

export interface ActionReply { ok: boolean; message: string; coins: number; diamonds: number; embers: number; }
const reply = (): ActionReply => ({ ok: false, message: "", coins: 0, diamonds: 0, embers: 0 });

// ---------- calendar ----------

function streakEndingAt(p: Player, n: number): number {
  const set = new Set(p.checkedDays);
  let k = 0;
  while (set.has(n - k)) k++;
  return k;
}

export function checkIn(p: Player, today: string): ActionReply {
  const r = reply();
  const t = dayNumber(today);
  if (p.checkedDays.includes(t)) {
    r.message = "Already checked in today.";
    return r;
  }
  const coins = checkInCoins(streakEndingAt(p, t - 1));
  p.checkedDays.push(t);
  p.coins += coins;
  r.ok = true;
  r.coins = coins;
  r.message = `+${coins} coins`;
  updateCheckInMissions(p, today);
  return r;
}

export function restoreDay(p: Player, today: string, dayOfMonth: number): ActionReply {
  const r = reply();
  const todayOfMonth = Number(today.slice(8, 10));
  const cost = restoreCostFor(p.restoresUsed);
  if (!Number.isInteger(dayOfMonth) || dayOfMonth < 1 || dayOfMonth >= todayOfMonth) {
    r.message = "Only a missed day earlier this month can be restored.";
    return r;
  }
  const n = dayNumber(today.slice(0, 8) + String(dayOfMonth).padStart(2, "0"));
  if (p.checkedDays.includes(n)) r.message = "That day is already checked in.";
  else if (n < dayNumber(p.createdDay)) r.message = "You joined Tapzy after that day.";
  else if (cost < 0) r.message = "No restores left this month.";
  else if (p.embers < cost) r.message = `You need ${cost} Embers. Missions pay Embers.`;
  else {
    // Embers only: no coins, bought or earned, can ever restore a day (ground rule 2)
    p.embers -= cost;
    p.restoresUsed++;
    p.checkedDays.push(n);
    p.restoredDays.push(n);
    r.ok = true;
    r.message = "Day restored";
    updateCheckInMissions(p, today);
  }
  return r;
}

function checkInsThisMonth(p: Player, today: string): number {
  const first = dayNumber(today.slice(0, 8) + "01");
  const last = first + daysInMonth(Number(today.slice(0, 4)), Number(today.slice(5, 7))) - 1;
  return p.checkedDays.filter((d) => d >= first && d <= last).length;
}

export function openChest(p: Player, today: string, index: number): ActionReply {
  const r = reply();
  const checkIns = checkInsThisMonth(p, today);
  if (!Number.isInteger(index) || index < 0 || index >= Economy.ChestAt.length) r.message = "No such chest.";
  else if (p.chestsOpened.includes(index)) r.message = "Already opened.";
  else if (checkIns < Economy.ChestAt[index]) r.message = `${Economy.ChestAt[index] - checkIns} more check-ins to open this chest.`;
  else {
    p.chestsOpened.push(index);
    r.diamonds = Economy.ChestDiamonds[index];
    grantDiamonds(p, r.diamonds, false);
    if (index === Economy.ChestAt.length - 1) {
      const exclusive = monthlyExclusiveId(Number(today.slice(0, 4)), Number(today.slice(5, 7)));
      if (!p.ownedSkins.includes(exclusive)) p.ownedSkins.push(exclusive);
    }
    r.ok = true;
    r.message = `+${r.diamonds} diamonds`;
  }
  return r;
}

// ---------- spin ----------

export function pickSpinWedge(roll: (total: number) => number = (t) => randomInt(t)): number {
  const total = Economy.SpinChance.reduce((a, b) => a + b, 0);
  let x = roll(total);
  for (let i = 0; i < Economy.SpinChance.length; i++) {
    x -= Economy.SpinChance[i];
    if (x < 0) return i;
  }
  return 0;
}

export interface SpinReply { ok: boolean; message: string; wedge: number; coins: number; }

export function spin(p: Player, afterAd: boolean, wedge = pickSpinWedge()): SpinReply {
  const r: SpinReply = { ok: false, message: "", wedge: 0, coins: 0 };
  if (!afterAd && p.freeSpinUsed) r.message = "Today's free spin is used. Come back tomorrow!";
  else if (afterAd && !p.freeSpinUsed) r.message = "Use the free spin first.";
  else if (afterAd && p.adSpinUsed) r.message = "That was today's extra spin.";
  else {
    if (afterAd) p.adSpinUsed = true;
    else p.freeSpinUsed = true;
    // picked here, before the wheel moves; the wheel only shows it. Coins only, never diamonds.
    r.wedge = wedge;
    r.coins = Economy.SpinCoins[wedge];
    p.coins += r.coins;
    p.lastSpinCoins = r.coins;
    p.lastSpinDay = p.day;
    r.ok = true;
    r.message = `+${r.coins} coins`;
  }
  return r;
}

// ---------- missions ----------

export const DailyBonusId = "daily_bonus";

export function claimMission(p: Player, missionId: string): ActionReply {
  const r = reply();
  if (missionId === DailyBonusId) {
    if (p.dailyBonusClaimed) r.message = "Already claimed.";
    else if (p.missions.length === 0 || !p.missions.every((m) => m.completed)) r.message = "Finish all three daily missions first.";
    else {
      p.dailyBonusClaimed = true;
      r.diamonds = Economy.DailyBonusDiamonds;
      grantDiamonds(p, r.diamonds);
      r.embers = grantEmbers(p, Economy.DailyBonusEmbers);
      r.ok = true;
      r.message = `+${r.diamonds} diamonds`;
    }
    return r;
  }
  const m = p.missions.find((x) => x.id === missionId) ?? p.weekly.find((x) => x.id === missionId);
  if (!m) r.message = "That mission has ended.";
  else if (!m.completed) r.message = "Finish the mission first.";
  else if (m.claimed) r.message = "Already claimed.";
  else {
    m.claimed = true;
    p.coins += m.coins;
    r.coins = m.coins;
    r.diamonds = m.diamonds;
    grantDiamonds(p, m.diamonds, !m.weekly);
    r.embers = grantEmbers(p, m.embers);
    r.ok = true;
    r.message = `+${m.diamonds} diamonds  +${m.coins} coins`;
  }
  return r;
}

// ---------- rounds ----------

export const MaxOpenRounds = 8;

export function startRound(p: Player, gameId: string, nowMs: number): number {
  if (!findGame(gameId)) throw new RuleError("Unknown game.");
  // fits in a JavaScript number exactly and in a C# long
  const seed = randomInt(1, 2 ** 47);
  p.openRounds.push({ seed, gameId, at: nowMs });
  while (p.openRounds.length > MaxOpenRounds) p.openRounds.shift();
  return seed;
}

/** Matches C# GameResult (enums as numbers). */
export interface GameResult {
  gameId: string;
  score: number;
  duration: number;
  seed: number;
  mode: GameMode;
  level: BotLevel;
  won: boolean;
  tier: number;
  ownWin: boolean;
  placement: number;
  usedItem: boolean;
  opponentId: string;
  privateRoom: boolean;
  /** Online: the match this result belongs to. */
  matchId?: string;
}

/**
 * Online results are checked against the match instead of a round seed: when the match started (for the
 * time check) and whether both players agree this player won (index.ts settles that with match.ts).
 */
export interface OnlineCheck {
  startedAt: number;
  confirmedWin: boolean;
  /** The player reports a win that the other player has not confirmed yet: diamonds follow when they do. */
  winPending: boolean;
}

export interface CoinLine { label: string; coins: number; }

/** Matches C# RoundReply. */
export interface RoundReply {
  accepted: boolean;
  rejectReason: string;
  gameId: string;
  score: number;
  personalBest: number;
  previousBest: number;
  newBest: boolean;
  won: boolean;
  coinsEarned: number;
  diamondsEarned: number;
  diamondNote: string;
  gameDiamondsToday: number;
  gameDiamondLimit: number;
  diamondsToday: number;
  diamondsDailyMax: number;
  doubleCoins: number;
  missionsDone: string[];
  lines: CoinLine[];
}

// --- the pure reward rules (Assets/Tapzy/Core/Rules.cs) ---

export function checkMode(def: GameDef, r: GameResult): string | null {
  if (isBoard(def) && r.mode === GameMode.Solo) return "This game is played against someone.";
  if (!isBoard(def) && r.mode !== GameMode.Solo) return "This game is played solo.";
  if (r.mode === GameMode.PassAndPlay && !def.passAndPlay) return "Pass and Play is not available for this game yet.";
  return null;
}

const plural = (d: number) => (d === 1 ? "1 diamond" : `${d} diamonds`);

export function soloTier(def: GameDef, r: GameResult): number {
  if (def.target1 > 0 && !r.ownWin) {
    if (def.target2 > 0 && r.score >= def.target2) return 2;
    return r.score >= def.target1 ? 1 : 0;
  }
  return Math.max(0, Math.min(2, Math.trunc(r.tier) || 0));
}

/** Diamonds this result is worth before the game's daily limit, and one line saying why. */
export function diamondsFor(def: GameDef, r: GameResult): { diamonds: number; note: string } {
  if (isBoard(def)) {
    if (r.mode === GameMode.PassAndPlay) return { diamonds: 0, note: "Pass and Play pays coins only" };
    if (!r.won) return { diamonds: 0, note: "Win to earn diamonds" };
    if (r.usedItem) return { diamonds: 0, note: "A round with a gameplay item pays coins only" };
    if (r.mode === GameMode.Online) return { diamonds: def.winOnline, note: `Online win: ${plural(def.winOnline)}` };
    if (!def.botLevels) return { diamonds: def.winMedium, note: `Win vs bots: ${plural(def.winMedium)}` };
    if (r.level === BotLevel.Easy) return { diamonds: 0, note: "Easy bots pay coins only" };
    if (r.level === BotLevel.Hard) return { diamonds: def.winHard, note: `Hard win: ${plural(def.winHard)}` };
    return { diamonds: def.winMedium, note: `Medium win: ${plural(def.winMedium)}` };
  }
  const tier = soloTier(def, r);
  if (tier === 0)
    return { diamonds: 0, note: r.ownWin ? "Earn more stars to get diamonds" : def.target1 > 0 ? `Reach ${n0(def.target1)} points to earn a diamond` : "Reach the target to earn diamonds" };
  if (r.usedItem) return { diamonds: 0, note: "Continued rounds pay coins only" };
  const note = def.target1 > 0 && !r.ownWin
    ? `${n0(tier >= 2 ? def.target2 : def.target1)} points: ${plural(tier)}`
    : `Target reached: ${plural(tier)}`;
  return { diamonds: tier, note };
}

export function isWin(def: GameDef, r: GameResult): boolean {
  if (isBoard(def)) return r.won && r.mode !== GameMode.PassAndPlay;
  return soloTier(def, r) > 0;
}

export function coinsFor(def: GameDef, r: GameResult): number {
  switch (r.mode) {
    case GameMode.Bot: return Economy.BotMatchCoins;
    case GameMode.Online: return Economy.OnlineMatchCoins;
    case GameMode.PassAndPlay: return Economy.PassAndPlayCoins;
  }
  const reference = def.target2 > 0 ? def.target2 : def.target1 > 0 ? def.target1 * 2 : Math.max(1, def.missionScore * 2);
  const t = Math.max(0, Math.min(1, r.score / reference));
  return Economy.SoloCoinsMin + Math.round((Economy.SoloCoinsMax - Economy.SoloCoinsMin) * t);
}

/** Seconds of network delay and loading allowed between StartRound and the round's real start. */
const ClockSlackSeconds = 15;

export function submitResult(p: Player, r: GameResult, nowMs: number, online?: OnlineCheck): { reply: RoundReply; weekBestChanged: boolean } {
  p.lastRoundCoins = 0;
  const reply: RoundReply = {
    accepted: false, rejectReason: "", gameId: r.gameId, score: r.score, personalBest: 0, previousBest: 0, newBest: false,
    won: false, coinsEarned: 0, diamondsEarned: 0, diamondNote: "", gameDiamondsToday: 0, gameDiamondLimit: 0,
    diamondsToday: p.diamondsToday, diamondsDailyMax: Economy.DiamondsDailyMax, doubleCoins: 0, missionsDone: [], lines: [],
  };
  const def = findGame(r.gameId);
  // a round started with a seed from startRound; an online match is checked against the match instead
  const openIndex = online ? -1 : p.openRounds.findIndex((o) => o.seed === r.seed && o.gameId === r.gameId);
  const open = online ? { seed: r.seed, gameId: r.gameId, at: online.startedAt } : openIndex >= 0 ? p.openRounds.splice(openIndex, 1)[0] : undefined;
  const elapsed = open ? (nowMs - open.at) / 1000 : 0;
  // online, the match's real length counts: a phone that rejoined late has a short clock of its own
  const duration = online ? Math.max(r.duration, elapsed) : r.duration;

  // the same checks as LocalBackend, plus one the device could not make: the round cannot
  // claim to have lasted longer than the time that really passed since it started
  if (!def) reply.rejectReason = "Unknown game.";
  else if (!open) reply.rejectReason = "This round was already submitted.";
  else if (!Number.isInteger(r.score) || r.score < 0) reply.rejectReason = "Invalid score.";
  else if (!(duration >= def.minDuration)) reply.rejectReason = "Round was too short to count.";
  else if (r.duration > elapsed + ClockSlackSeconds) reply.rejectReason = "Round time could not be verified.";
  else if (r.score > def.scoreBase + def.maxScorePerSecond * duration) reply.rejectReason = "Score could not be verified.";
  else if (r.mode === GameMode.Online && !online) reply.rejectReason = "Online results must come with their match.";
  else if (online && r.mode !== GameMode.Online) reply.rejectReason = "This round was not an online match.";
  else reply.rejectReason = checkMode(def, r) ?? "";

  const best = bestFor(p, r.gameId);
  if (reply.rejectReason || !def) {
    reply.personalBest = reply.previousBest = best.best;
    return { reply, weekBestChanged: false };
  }
  reply.accepted = true;
  p.lastGameId = def.id;

  const week = weekKey(p.day);
  if (best.week !== week) {
    best.week = week;
    best.weekBest = 0;
  }
  const weekBestChanged = r.score > best.weekBest;
  best.weekBest = Math.max(best.weekBest, r.score);
  reply.previousBest = best.best;
  if (r.score > best.best) {
    reply.newBest = best.best > 0;
    best.best = r.score;
  }
  reply.personalBest = best.best;

  const day = (p.games[def.id] ??= { diamondsToday: 0, rounds: 0 });
  day.rounds++;
  if (!p.gamesThisWeek.includes(def.id)) p.gamesThisWeek.push(def.id);

  // coins: every finished round, win or lose (nobody loses to a winner)
  const coins = coinsFor(def, r);
  p.coins += coins;
  reply.lines.push({ label: r.mode === GameMode.Solo ? "Round finished" : "Match finished", coins });
  reply.coinsEarned += coins;
  p.lastRoundCoins = coins;
  reply.doubleCoins = coins;

  // diamonds: wins only, inside this game's daily limit. Online, a win counts once both players agree on it.
  const counted = online ? { ...r, won: online.confirmedWin } : r;
  reply.won = isWin(def, counted);
  let { diamonds: raw, note } = diamondsFor(def, counted);
  if (online?.winPending) note = "Your diamonds arrive when your opponent's result matches";
  if (raw > 0 && r.privateRoom && r.opponentId) {
    const earlier = p.privateWins[r.opponentId] ?? 0;
    p.privateWins[r.opponentId] = earlier + 1;
    if (earlier >= Economy.PrivateRoomDiamondWins) {
      raw = 0;
      note = `Private rooms pay diamonds for ${Economy.PrivateRoomDiamondWins} wins a day per friend`;
    }
  }
  const left = Math.max(0, def.diamondLimit - day.diamondsToday);
  const paid = Math.min(raw, left);
  if (raw > 0 && paid < raw) note = paid > 0 ? `${note} (${paid} left today)` : `${def.title} limit reached today`;
  day.diamondsToday += paid;
  grantDiamonds(p, paid);
  reply.diamondsEarned = paid;
  reply.diamondNote = note;
  reply.gameDiamondsToday = day.diamondsToday;
  reply.gameDiamondLimit = def.diamondLimit;

  for (const m of p.missions) progress(p, m, def, r, reply.won, reply);
  for (const m of p.weekly) progress(p, m, def, r, reply.won, reply);

  reply.diamondsToday = p.diamondsToday;
  return { reply, weekBestChanged };
}

/**
 * Online: the other player's result has just confirmed this player's earlier win. Pays its diamonds now,
 * inside the game's daily limit and the private-room limit, with a notice. Returns the diamonds paid.
 */
export function creditOnlineWin(p: Player, gameId: string, privateRoom: boolean, opponentId: string): number {
  const def = findGame(gameId);
  if (!def) return 0;
  let raw = def.winOnline;
  if (privateRoom && opponentId) {
    const earlier = p.privateWins[opponentId] ?? 0;
    p.privateWins[opponentId] = earlier + 1;
    if (earlier >= Economy.PrivateRoomDiamondWins) raw = 0;
  }
  const day = (p.games[def.id] ??= { diamondsToday: 0, rounds: 0 });
  const paid = Math.min(raw, Math.max(0, def.diamondLimit - day.diamondsToday));
  day.diamondsToday += paid;
  grantDiamonds(p, paid);
  if (paid > 0) p.notices.push(`Your online win in ${def.title} was confirmed: +${paid} ${paid === 1 ? "diamond" : "diamonds"}!`);
  return paid;
}

function progress(p: Player, m: Mission, def: GameDef, r: GameResult, won: boolean, reply: RoundReply) {
  if (m.completed) return;
  switch (m.type) {
    case MissionType.PlayDifferentGames:
      m.progress = m.weekly ? p.gamesThisWeek.length : Object.values(p.games).filter((g) => g.rounds > 0).length;
      break;
    case MissionType.ScoreInGame:
      if (m.gameId === def.id) m.progress = Math.max(m.progress, r.score);
      break;
    case MissionType.FinishGame:
      if (m.gameId === def.id) m.progress++;
      break;
    case MissionType.WinGame:
      if (m.gameId === def.id && won) m.progress++;
      break;
    case MissionType.WinHardBot:
      if (won && r.mode === GameMode.Bot && r.level === BotLevel.Hard && def.botLevels) m.progress++;
      break;
    default:
      return;
  }
  if (m.progress < m.target) return;
  m.progress = m.target;
  m.completed = true;
  reply.missionsDone.push(m.description);
}

export function doubleRound(p: Player): ActionReply {
  const r = reply();
  if (p.lastRoundCoins <= 0) {
    r.message = "Nothing to double.";
    return r;
  }
  r.coins = p.lastRoundCoins;
  p.coins += r.coins;
  p.lastRoundCoins = 0;
  r.ok = true;
  r.message = `+${r.coins} bonus coins`;
  return r;
}

// ---------- skins ----------

export function buySkin(p: Player, skinId: string, withDiamonds: boolean): ActionReply {
  const r = reply();
  const skin = findSkin(skinId);
  if (!skin) r.message = "Unknown skin.";
  else if (!skin.forSale) r.message = "This skin is not for sale.";
  else if (p.ownedSkins.includes(skinId)) r.message = "You already own it.";
  else if (withDiamonds && p.diamonds < skin.diamondPrice) r.message = "Not enough diamonds.";
  else if (!withDiamonds && p.coins < skin.coinPrice) r.message = "Not enough coins.";
  else {
    // one currency or the other, never a mix
    if (withDiamonds) p.diamonds -= skin.diamondPrice;
    else p.coins -= skin.coinPrice;
    p.ownedSkins.push(skinId);
    setEquipped(p, skin);
    r.ok = true;
    r.message = `${skin.name} is yours`;
  }
  return r;
}

export function equipSkin(p: Player, skinId: string): ActionReply {
  const r = reply();
  const skin = findSkin(skinId);
  if (!skin) r.message = "Unknown skin.";
  else if (skin.tier !== "Default" && !p.ownedSkins.includes(ownId(skin)))
    r.message = skin.tier === "Exclusive" ? "Open that month's 28-day chest first." : "Buy it first.";
  else {
    setEquipped(p, skin);
    r.ok = true;
    r.message = `${skin.name} equipped`;
  }
  return r;
}

function setEquipped(p: Player, skin: SkinDef) {
  const key = `${skin.gameId}/${skin.slot}`;
  if (skin.tier === "Default") delete p.equipped[key];
  else p.equipped[key] = skin.id;
}

// ---------- gift cards ----------

/**
 * Why this player cannot request this card now, or null when they can. A signed-in account (not a
 * guest), 18 or older (GDD), at least 14 days old, one request under review at a time, and enough diamonds.
 */
export function redemptionRefusal(p: Player, account: Account, today: string, card: GiftCard, confirmedAdult: boolean): string | null {
  if (!account.google && !account.phone) return "Sign in with Google or your phone number to redeem.";
  if (!confirmedAdult) return "Gift cards are for players 18 and older.";
  const age = daysBetween(p.createdDay, today);
  if (age < Economy.RedeemMinAccountAgeDays)
    return `Your account must be ${Economy.RedeemMinAccountAgeDays} days old to redeem (${Economy.RedeemMinAccountAgeDays - age} to go).`;
  if (p.redemptions.some((r) => r.status === "pending")) return "You already have a request waiting for review.";
  if (p.diamonds < card.price) return "Not enough diamonds yet.";
  return null;
}

// ---------- names ----------

export function validateName(name: unknown): string | null {
  if (typeof name !== "string") return null;
  const n = name.trim();
  if (n.length < 3 || n.length > 16) return null;
  // letters and their marks (any script, so Hindi vowel signs work), digits, space, _ . -
  if (!/^[\p{L}\p{M}\p{N} _.\-]+$/u.test(n)) return null;
  return n;
}

export function bestFor(p: Player, gameId: string): Best {
  if (!p.bests[gameId]) p.bests[gameId] = { best: 0, week: "", weekBest: 0 };
  return p.bests[gameId];
}

// ---------- what the app displays (matches C# PlayerState) ----------

export interface Account { google: boolean; phone: boolean; label: string; }

function calendar(p: Player, today: string) {
  const year = Number(today.slice(0, 4));
  const month = Number(today.slice(5, 7));
  const todayOfMonth = Number(today.slice(8, 10));
  const todayN = dayNumber(today);
  const firstKey = today.slice(0, 8) + "01";
  const firstN = dayNumber(firstKey);
  const total = daysInMonth(year, month);
  const checked = new Set(p.checkedDays);
  const restored = new Set(p.restoredDays);
  const joined = dayNumber(p.createdDay);

  const checkedDays: number[] = [];
  const restoredDays: number[] = [];
  const missedDays: number[] = [];
  for (let d = 1; d <= total; d++) {
    const n = firstN + d - 1;
    if (checked.has(n)) {
      checkedDays.push(d);
      if (restored.has(n)) restoredDays.push(d);
    } else if (d < todayOfMonth && n >= joined) missedDays.push(d); // days before joining were never missed
  }
  const checkedInToday = checked.has(todayN);
  const streak = checkedInToday ? streakEndingAt(p, todayN) : streakEndingAt(p, todayN - 1);
  let latestMissed = 0;
  let streakIfRestored = 0;
  if (missedDays.length > 0) {
    latestMissed = missedDays[missedDays.length - 1];
    // the streak if that day were checked in: the run before it joins the run after it
    const missedN = firstN + latestMissed - 1;
    const withIt = { ...p, checkedDays: [...p.checkedDays, missedN] };
    streakIfRestored = checkedInToday ? streakEndingAt(withIt, todayN) : streakEndingAt(withIt, todayN - 1);
  }
  return {
    year,
    month,
    monthName: MonthNames[month - 1],
    daysInMonth: total,
    firstWeekday: sinceMonday(firstKey),
    today: todayOfMonth,
    checkedInToday,
    todayCoins: checkedInToday ? 0 : checkInCoins(streakEndingAt(p, todayN - 1)),
    checkedDays,
    restoredDays,
    missedDays,
    checkIns: checkedDays.length,
    chestsOpened: p.chestsOpened.slice(),
    restoresUsed: p.restoresUsed,
    nextRestoreCost: restoreCostFor(p.restoresUsed),
    streak,
    latestMissed,
    streakIfRestored,
  };
}

export function toState(uid: string, p: Player, today: string, account: Account, nowMs: number) {
  return {
    playerId: uid,
    displayName: p.displayName,
    isGuest: !account.google && !account.phone,
    linkedGoogle: account.google,
    linkedPhone: account.phone,
    accountLabel: account.label,
    accountAgeDays: Math.max(0, daysBetween(p.createdDay, today)),
    sessions: p.sessions,
    coins: p.coins,
    diamonds: p.diamonds,
    embers: p.embers,
    diamondsToday: p.diamondsToday,
    diamondsDailyMax: Economy.DiamondsDailyMax,
    games: games.map((g) => ({
      gameId: g.id, limit: g.diamondLimit, diamondsToday: p.games[g.id]?.diamondsToday ?? 0, rounds: p.games[g.id]?.rounds ?? 0,
    })),
    calendar: calendar(p, today),
    spin: {
      freeReady: !p.freeSpinUsed,
      adReady: p.freeSpinUsed && !p.adSpinUsed,
      lastCoins: p.lastSpinCoins,
      lastWasToday: p.lastSpinDay === p.day,
    },
    missions: p.missions,
    weekly: p.weekly,
    dailyBonusClaimed: p.dailyBonusClaimed,
    dailyResetSeconds: secondsToMidnight(nowMs),
    bests: Object.entries(p.bests).map(([gameId, b]) => ({ gameId, ...b })),
    ownedSkins: p.ownedSkins,
    equipped: Object.entries(p.equipped).map(([key, skinId]) => ({ key, skinId })),
    lastGameId: p.lastGameId,
    redemptions: p.redemptions.slice(-10).reverse(),
    notices: p.notices,
  };
}

/** A rule was broken; the message is shown to the player. */
export class RuleError extends Error {}
