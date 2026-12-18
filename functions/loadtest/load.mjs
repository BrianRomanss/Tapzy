// Load test: many players at once against the real server code (lib/index.js) and the Firestore
// emulator. Each simulated player signs in, checks in, spins, plays solo rounds, then searches
// Quick Match in a board game, plays the match through the move log (polling like the app does),
// and reports the result. At the end it checks that nothing was lost, matched twice or paid twice.
//
// Run (from functions/): npm run build, start the Firestore emulator, then
//   FIRESTORE_EMULATOR_HOST=127.0.0.1:8080 node loadtest/load.mjs [players]
// The emulator does not throttle like production Firestore (about 1 write a second per document is
// the sustained guideline there), so this finds contention and logic races, not production speed.

import { createRequire } from "node:module";
const require = createRequire(import.meta.url);

process.env.GCLOUD_PROJECT ??= "demo-tapzy";
process.env.ANDROID_PACKAGE ??= "com.hyperspacestudio.tapzy";
process.env.ADMIN_EMAILS ??= "";
const fft = require("firebase-functions-test")({ projectId: process.env.GCLOUD_PROJECT });
const fns = require("../lib/index.js");
const api = fft.wrap(fns.api);
const { getFirestore } = require("firebase-admin/firestore");
const db = getFirestore();

const PLAYERS = Number(process.argv[2] ?? 1000);
const START_SPREAD_MS = Number(process.env.SPREAD_MS ?? 10_000); // everyone opens the app within this window
const SEARCH_EVERY_MS = 2000, POLL_EVERY_MS = 1200, SEARCH_GIVE_UP_MS = 60_000, MATCH_MS = 34_000;
const BOARD_GAMES = ["ludo", "snakes_ladders", "carrom", "pool"];
const SOLO_GAMES = ["block_fit", "bubble_burst"];

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const lat = {}; // op -> ms[]
const errors = {}; // op -> { message: count }

async function call(uid, op, args = {}) {
  const t = performance.now();
  try {
    const token = { uid, firebase: { identities: { "google.com": [uid] }, sign_in_provider: "google.com" }, email: uid + "@test" };
    return await api({ data: { op, args }, auth: { uid, token } });
  } catch (e) {
    const key = (e.code ? e.code + ": " : "") + String(e.message ?? e).slice(0, 120);
    (errors[op] ??= {})[key] = ((errors[op] ??= {})[key] ?? 0) + 1;
    return null;
  } finally {
    (lat[op] ??= []).push(performance.now() - t);
  }
}

const outcome = { matched: 0, gaveUp: 0, soloOk: 0, soloRejected: 0, resultsOk: 0, resultsRejected: 0, moveRejects: 0 };
const rejectReasons = {};
const playerMatch = new Map(); // uid -> matchId

async function player(i) {
  const uid = "load" + String(i).padStart(5, "0");
  await sleep(Math.random() * START_SPREAD_MS);
  if (!(await call(uid, "signIn"))) return;
  await call(uid, "checkIn");
  await call(uid, "spin", { afterAd: false });

  for (let r = 0; r < 2; r++) {
    const gameId = SOLO_GAMES[(i + r) % SOLO_GAMES.length];
    const start = await call(uid, "startRound", { gameId });
    if (!start) continue;
    const t0 = Date.now();
    await sleep(6000 + Math.random() * 3000); // a short round
    const reply = await call(uid, "submitResult", {
      gameId, score: 500, duration: (Date.now() - t0) / 1000, seed: start.seed, mode: 0, level: 1, won: false,
    });
    if (reply?.accepted) outcome.soloOk++;
    else if (reply) { outcome.soloRejected++; rejectReasons[reply.rejectReason] = (rejectReasons[reply.rejectReason] ?? 0) + 1; }
  }

  // Quick Match, like the app: ask every 2 s until paired
  const gameId = BOARD_GAMES[i % BOARD_GAMES.length];
  const searchStart = Date.now();
  let match = null;
  while (!match && Date.now() - searchStart < SEARCH_GIVE_UP_MS) {
    const r = await call(uid, "quickMatch", { gameId });
    if (r?.status === "matched") match = r.match;
    else await sleep(SEARCH_EVERY_MS);
  }
  if (!match) {
    outcome.gaveUp++;
    await call(uid, "cancelMatch", { gameId });
    return;
  }
  outcome.matched++;
  playerMatch.set(uid, match.matchId);

  // play: the seat whose turn it is posts a move (with a server die); everyone polls every 1.2 s
  const startedAt = Date.now();
  let known = 0;
  while (Date.now() - startedAt < MATCH_MS) {
    const p = await call(uid, "matchPoll", { matchId: match.matchId, since: known });
    if (p?.moves) known += p.moves.length;
    if (known % 2 === match.seat) {
      const m = await call(uid, "matchMove", { matchId: match.matchId, seq: known, seat: match.seat, data: "roll", rollDice: true });
      if (m?.ok) known++;
      else if (m) outcome.moveRejects++;
    }
    await sleep(POLL_EVERY_MS);
  }
  // seat 0 wins; both report the same
  const reply = await call(uid, "submitResult", {
    gameId: match.gameId, score: 300, duration: (Date.now() - startedAt) / 1000, seed: match.seed, mode: 3, level: 1,
    won: match.seat === 0, matchId: match.matchId, opponentId: "",
  });
  if (reply?.accepted) outcome.resultsOk++;
  else if (reply) { outcome.resultsRejected++; rejectReasons[reply.rejectReason] = (rejectReasons[reply.rejectReason] ?? 0) + 1; }
}

function pct(a, q) {
  if (!a.length) return 0;
  const s = [...a].sort((x, y) => x - y);
  return s[Math.min(s.length - 1, Math.floor(q * s.length))];
}

const t0 = Date.now();
console.log(`Load test: ${PLAYERS} players, all arriving within ${START_SPREAD_MS / 1000} s`);
await Promise.all(Array.from({ length: PLAYERS }, (_, i) => player(i)));
const seconds = (Date.now() - t0) / 1000;

// ---------- checks ----------
const problems = [];
const matchIds = new Set(playerMatch.values());
const perMatch = new Map();
for (const [uid, id] of playerMatch) perMatch.set(id, [...(perMatch.get(id) ?? []), uid]);
for (const [id, uids] of perMatch) if (uids.length !== 2) problems.push(`match ${id} has ${uids.length} of our players: ${uids.join(", ")}`);
let paidOnce = 0, unpaid = 0, live = 0;
for (const id of matchIds) {
  const m = (await db.doc(`matches/${id}`).get()).data();
  if (!m) { problems.push(`match ${id} missing`); continue; }
  if (m.status !== "over") live++;
  if (m.paid.length === 1) paidOnce++;
  else if (m.paid.length === 0) unpaid++;
  else problems.push(`match ${id} paid ${m.paid.length} times`);
  for (let s = 0; s < m.moves.length; s++) if (m.moves[s].seat !== s % 2) { problems.push(`match ${id} move ${s} out of turn`); break; }
}
const callsTotal = Object.values(lat).reduce((n, a) => n + a.length, 0);

console.log(`\nFinished in ${seconds.toFixed(0)} s: ${callsTotal} server calls (${(callsTotal / seconds).toFixed(0)} a second on average)`);
console.log("Outcome:", outcome);
if (Object.keys(rejectReasons).length) console.log("Rejected because:", rejectReasons);
console.log(`Matches: ${matchIds.size}, paid exactly once: ${paidOnce}, unpaid: ${unpaid}, still live: ${live}`);
console.log("\nLatency per call (ms):  count   p50   p95   p99   max");
for (const [op, a] of Object.entries(lat).sort())
  console.log(`  ${op.padEnd(14)} ${String(a.length).padStart(7)} ${pct(a, 0.5).toFixed(0).padStart(5)} ${pct(a, 0.95).toFixed(0).padStart(5)} ${pct(a, 0.99).toFixed(0).padStart(5)} ${Math.max(...a).toFixed(0).padStart(6)}`);
const errorCount = Object.values(errors).reduce((n, e) => n + Object.values(e).reduce((a, b) => a + b, 0), 0);
console.log(`\nErrors: ${errorCount}`);
for (const [op, e] of Object.entries(errors)) for (const [msg, n] of Object.entries(e)) console.log(`  ${op}: ${n} x ${msg}`);
console.log(problems.length ? `\nPROBLEMS (${problems.length}):\n  ` + problems.slice(0, 20).join("\n  ") : "\nNo lost, doubled or out-of-turn matches.");
fft.cleanup();
process.exit(0);
