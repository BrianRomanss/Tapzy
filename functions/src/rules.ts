// The coin economy. A straight port of Assets/Tapzy/Core/LocalBackend.cs, but here it runs on
// the server with the server's clock, so it cannot be cheated by editing the app or the phone's
// date. Nothing in this file touches the database: index.ts loads a Player, calls these
// functions, and saves the result in one transaction.

import { randomInt } from "crypto";
import catalogueJson from "./catalogue.json";

// Keep in step with Assets/Tapzy/Core/Models.cs (Economy).
export const Economy = {
  DailyCap: 100,
  LoginBase: 10,
  LoginPerStreakDay: 2,
  MaxStreakDay: 7,
  MissionReward: 20,
  MissionsPerDay: 3,
  FirstRoundReward: 2,
  LeaderboardReward: 200,
  LeaderboardWinners: 10,
  CoinsPerRupee: 500,
  RedeemMinAccountAgeDays: 14,
};

export function loginReward(streakDay: number): number {
  const d = Math.min(Math.max(streakDay, 1), Economy.MaxStreakDay);
  return Economy.LoginBase + Economy.LoginPerStreakDay * (d - 1);
}

// ---------- catalogue ----------

export interface GameDef {
  id: string;
  title: string;
  kind?: string; // "Arcade" or "Board"
  order: number;
  diamondLimit?: number; // GDD v2: most diamonds this game pays a day
  target1?: number; // solo score for 1 diamond (0 = not a score win)
  target2?: number; // solo score for 2 diamonds
  maxScorePerSecond: number;
  scoreBase: number;
  minDuration: number;
  missionScore: number;
}

// Exported from the Unity catalogue (Tapzy > Online > Export Catalogue For Server).
export const games: GameDef[] = (catalogueJson as GameDef[]).slice().sort((a, b) => a.order - b.order);
export const findGame = (id: string) => games.find((g) => g.id === id);

export interface GiftCard { id: string; brand: string; rupees: number; price: number; }

export const giftCards: GiftCard[] = ["Amazon Pay", "Google Play"].flatMap((brand) =>
  [10, 25, 50].map((rupees) => ({
    id: brand.replace(/ /g, "").toLowerCase() + "_" + rupees,
    brand,
    rupees,
    price: rupees * Economy.CoinsPerRupee,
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

/** The Monday that starts the week containing `key`. */
export function weekKey(key: string): string {
  const sinceMonday = (new Date(key + "T00:00:00Z").getUTCDay() + 6) % 7;
  return addDays(key, -sinceMonday);
}

export function daysBetween(from: string, to: string): number {
  return Math.round((Date.parse(to + "T00:00:00Z") - Date.parse(from + "T00:00:00Z")) / DAY_MS);
}

// ---------- player document ----------

// Same numbering as the C# enum MissionType.
export enum MissionType { PlayDifferentGames = 0, ScoreInGame = 1, PlayRounds = 2, PlayGame = 3 }

export interface Mission {
  id: string;
  type: MissionType;
  gameId: string;
  target: number;
  progress: number;
  completed: boolean;
  boosted: boolean;
  description: string;
  reward: number;
}

export interface Best { best: number; week: string; weekBest: number; }
export interface OpenRound { seed: number; gameId: string; at: number; }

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

export interface Player {
  displayName: string;
  createdDay: string;
  sessions: number;
  balance: number;

  day: string;
  earnedToday: number;
  roundsToday: number;
  gamesToday: string[];
  firstRoundPaid: string[];
  missions: Mission[];

  streak: number;
  lastLoginDay: string;

  bests: Record<string, Best>;
  openRounds: OpenRound[];

  lastRoundCoins: number;
  lastRoundMissions: string[];

  redemptions: RedemptionInfo[];
  /** Messages shown once on the next sign-in (leaderboard prizes, redemption updates). */
  notices: string[];
}

export function newPlayer(nowMs: number): Player {
  return {
    displayName: "Player" + randomInt(1000, 10000),
    createdDay: dayKey(nowMs),
    sessions: 0,
    balance: 0,
    day: "",
    earnedToday: 0,
    roundsToday: 0,
    gamesToday: [],
    firstRoundPaid: [],
    missions: [],
    streak: 0,
    lastLoginDay: "",
    bests: {},
    openRounds: [],
    lastRoundCoins: 0,
    lastRoundMissions: [],
    redemptions: [],
    notices: [],
  };
}

/** Fills in fields added after a player document was first created. */
export function upgrade(p: Partial<Player>): Player {
  return { ...newPlayer(Date.now()), ...p } as Player;
}

// ---------- rules ----------

/** Adds coins up to the daily cap and returns how many were actually granted. */
export function grant(p: Player, coins: number): number {
  const granted = Math.max(0, Math.min(coins, Economy.DailyCap - p.earnedToday));
  p.earnedToday += granted;
  p.balance += granted;
  return granted;
}

/** Starts a new day if the date changed. */
export function roll(p: Player, today: string): void {
  if (p.day === today) {
    if (p.missions.length === 0) p.missions = makeMissions(today);
    return;
  }
  p.day = today;
  p.earnedToday = 0;
  p.roundsToday = 0;
  p.gamesToday = [];
  p.firstRoundPaid = [];
  p.lastRoundCoins = 0;
  p.lastRoundMissions = [];
  p.missions = makeMissions(today);
  if (p.lastLoginDay !== today && p.lastLoginDay !== addDays(today, -1)) p.streak = 0;
}

const mod = (a: number, n: number) => ((a % n) + n) % n;

function mission(type: MissionType, gameId: string, target: number, description: string): Mission {
  return { id: "", type, gameId, target, progress: 0, completed: false, boosted: false, description, reward: Economy.MissionReward };
}

export function makeMissions(today: string): Mission[] {
  const list: Mission[] = [];
  const n = games.length;
  if (n === 0) return list;
  const dayNumber = daysBetween("2026-01-01", today);

  // 1: variety, so players try every game
  if (n >= 2) {
    const count = Math.min(3, n);
    list.push(mission(MissionType.PlayDifferentGames, "", count, `Play ${count} different games`));
  } else list.push(mission(MissionType.PlayRounds, "", 3, "Play 3 rounds"));

  // 2: skill, in a game that rotates daily
  const skill = games[mod(dayNumber, n)];
  list.push(mission(MissionType.ScoreInGame, skill.id, skill.missionScore,
    `Score ${skill.missionScore.toLocaleString("en-US")} in ${skill.title}`));

  // 3: volume, alternating between any game and one particular other game
  const other = games[mod(dayNumber + 1 + Math.floor(n / 2), n)];
  if (n >= 2 && dayNumber % 2 === 0 && other !== skill)
    list.push(mission(MissionType.PlayGame, other.id, 2, `Play 2 rounds of ${other.title}`));
  else list.push(mission(MissionType.PlayRounds, "", 5, "Play 5 rounds"));

  list.forEach((m, i) => (m.id = `${today}_${i}`));
  return list;
}

export interface LoginReply { granted: boolean; coins: number; streakDay: number; }

export function claimDailyLogin(p: Player, today: string): LoginReply {
  const reply: LoginReply = { granted: false, coins: 0, streakDay: 0 };
  if (p.lastLoginDay === today) return reply;
  p.streak = p.lastLoginDay === addDays(today, -1) ? Math.min(p.streak + 1, Economy.MaxStreakDay) : 1;
  p.lastLoginDay = today;
  reply.granted = true;
  reply.streakDay = p.streak;
  reply.coins = grant(p, loginReward(p.streak));
  return reply;
}

export const MaxOpenRounds = 8;

export function startRound(p: Player, gameId: string, nowMs: number): number {
  if (!findGame(gameId)) throw new RuleError("Unknown game.");
  // fits in a JavaScript number exactly and in a C# long
  const seed = randomInt(1, 2 ** 47);
  p.openRounds.push({ seed, gameId, at: nowMs });
  while (p.openRounds.length > MaxOpenRounds) p.openRounds.shift();
  return seed;
}

export interface GameResult { gameId: string; score: number; duration: number; seed: number; }
export interface CoinLine { label: string; coins: number; }

export interface RoundReply {
  accepted: boolean;
  rejectReason: string;
  gameId: string;
  score: number;
  personalBest: number;
  newBest: boolean;
  coinsEarned: number;
  capReached: boolean;
  doubleCoins: number;
  lines: CoinLine[];
}

/** Seconds of network delay and loading allowed between StartRound and the round's real start. */
const ClockSlackSeconds = 15;

export function submitResult(p: Player, r: GameResult, nowMs: number): { reply: RoundReply; weekBestChanged: boolean } {
  p.lastRoundCoins = 0;
  p.lastRoundMissions = [];
  const reply: RoundReply = {
    accepted: false, rejectReason: "", gameId: r.gameId, score: r.score, personalBest: 0, newBest: false,
    coinsEarned: 0, capReached: false, doubleCoins: 0, lines: [],
  };
  const def = findGame(r.gameId);
  const openIndex = p.openRounds.findIndex((o) => o.seed === r.seed && o.gameId === r.gameId);
  const open = openIndex >= 0 ? p.openRounds.splice(openIndex, 1)[0] : undefined;
  const elapsed = open ? (nowMs - open.at) / 1000 : 0;

  // the same checks as LocalBackend, plus one the device could not make: the round cannot
  // claim to have lasted longer than the time that really passed since it started
  if (!def) reply.rejectReason = "Unknown game.";
  else if (!open) reply.rejectReason = "This round was already submitted.";
  else if (!Number.isInteger(r.score) || r.score < 0) reply.rejectReason = "Invalid score.";
  else if (!(r.duration >= def.minDuration)) reply.rejectReason = "Round was too short to count.";
  else if (r.duration > elapsed + ClockSlackSeconds) reply.rejectReason = "Round time could not be verified.";
  else if (r.score > def.scoreBase + def.maxScorePerSecond * r.duration) reply.rejectReason = "Score could not be verified.";

  const best = bestFor(p, r.gameId);
  if (reply.rejectReason) {
    reply.personalBest = best.best;
    return { reply, weekBestChanged: false };
  }
  reply.accepted = true;

  const week = weekKey(p.day);
  if (best.week !== week) {
    best.week = week;
    best.weekBest = 0;
  }
  const weekBestChanged = r.score > best.weekBest;
  best.weekBest = Math.max(best.weekBest, r.score);
  if (r.score > best.best) {
    reply.newBest = best.best > 0;
    best.best = r.score;
  }
  reply.personalBest = best.best;

  p.roundsToday++;
  if (!p.gamesToday.includes(r.gameId)) p.gamesToday.push(r.gameId);

  const addLine = (label: string, coins: number) => {
    reply.lines.push({ label, coins });
    reply.coinsEarned += coins;
  };

  if (!p.firstRoundPaid.includes(r.gameId)) {
    p.firstRoundPaid.push(r.gameId);
    addLine("First round today", grant(p, Economy.FirstRoundReward));
  }

  for (const m of p.missions) {
    if (m.completed) continue;
    switch (m.type) {
      case MissionType.PlayDifferentGames: m.progress = p.gamesToday.length; break;
      case MissionType.PlayRounds: m.progress = p.roundsToday; break;
      case MissionType.ScoreInGame: if (m.gameId === r.gameId) m.progress = Math.max(m.progress, r.score); break;
      case MissionType.PlayGame: if (m.gameId === r.gameId) m.progress++; break;
    }
    if (m.progress < m.target) continue;
    m.progress = m.target;
    m.completed = true;
    addLine("Mission: " + m.description, grant(p, m.reward));
    p.lastRoundMissions.push(m.id);
  }

  reply.capReached = p.earnedToday >= Economy.DailyCap;
  p.lastRoundCoins = reply.coinsEarned;
  reply.doubleCoins = Math.min(reply.coinsEarned, Economy.DailyCap - p.earnedToday);
  return { reply, weekBestChanged };
}

export interface ActionReply { ok: boolean; message: string; coins: number; }

const capMessage = "Daily limit reached. Come back tomorrow!";

export function boostMission(p: Player, missionId: string): ActionReply {
  const reply: ActionReply = { ok: false, message: "", coins: 0 };
  const m = p.missions.find((x) => x.id === missionId);
  if (!m || !m.completed) reply.message = "Finish the mission first.";
  else if (m.boosted) reply.message = "Already boosted.";
  else {
    m.boosted = true;
    reply.coins = grant(p, m.reward);
    reply.ok = true;
    reply.message = reply.coins > 0 ? `+${reply.coins} coins` : capMessage;
  }
  return reply;
}

export function doubleRound(p: Player): ActionReply {
  const reply: ActionReply = { ok: false, message: "", coins: 0 };
  if (p.lastRoundCoins <= 0) {
    reply.message = "Nothing to double.";
    return reply;
  }
  reply.coins = grant(p, p.lastRoundCoins);
  reply.ok = true;
  reply.message = reply.coins > 0 ? `+${reply.coins} bonus coins` : capMessage;
  // their reward has now been doubled, so the separate mission boost is used up
  for (const id of p.lastRoundMissions) {
    const m = p.missions.find((x) => x.id === id);
    if (m) m.boosted = true;
  }
  p.lastRoundCoins = 0;
  p.lastRoundMissions = [];
  return reply;
}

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

export function toState(uid: string, p: Player, today: string, account: Account) {
  const claimable = p.lastLoginDay !== today;
  const streakDay = claimable
    ? (p.lastLoginDay === addDays(today, -1) ? Math.min(p.streak + 1, Economy.MaxStreakDay) : 1)
    : Math.max(1, p.streak);
  return {
    playerId: uid,
    displayName: p.displayName,
    isGuest: !account.google && !account.phone,
    linkedGoogle: account.google,
    linkedPhone: account.phone,
    accountLabel: account.label,
    accountAgeDays: Math.max(0, daysBetween(p.createdDay, today)),
    sessions: p.sessions,
    balance: p.balance,
    earnedToday: p.earnedToday,
    dailyCap: Economy.DailyCap,
    streakDay,
    loginClaimable: claimable,
    loginReward: loginReward(streakDay),
    missions: p.missions,
    bests: Object.entries(p.bests).map(([gameId, b]) => ({ gameId, ...b })),
    redemptions: p.redemptions.slice(-10).reverse(),
    notices: p.notices,
  };
}

/** A rule was broken; the message is shown to the player. */
export class RuleError extends Error {}
