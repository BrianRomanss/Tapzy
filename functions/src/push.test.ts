// Run with: npm test
import { test } from "node:test";
import assert from "node:assert/strict";
import * as P from "./push";
import * as M from "./match";

const t0 = 1_800_000_000_000;

test("ids: newest first, no repeats, at most five", () => {
  let doc: P.PushDoc | undefined;
  for (let i = 0; i < 7; i++) doc = P.addId(doc, `id-number-${i}`, t0 + i);
  assert.equal(doc!.ids.length, P.PushRules.MaxIds);
  assert.equal(doc!.ids[0], "id-number-6");
  doc = P.addId(doc, "id-number-4", t0 + 9);
  assert.deepEqual(doc.ids.slice(0, 2), ["id-number-4", "id-number-6"]);
  assert.equal(new Set(doc.ids).size, doc.ids.length);
  doc = P.removeIds(doc, ["id-number-4"], t0 + 10);
  assert.equal(doc.ids.includes("id-number-4"), false);
});

test("ids are checked", () => {
  assert.equal(P.validId("cXyZ_123:APA91b-abc.def"), true);
  assert.equal(P.validId("short"), false);
  assert.equal(P.validId("has spaces in it"), false);
  assert.equal(P.validId(42), false);
  assert.equal(P.validId("x".repeat(400)), false);
});

test("only ids FCM calls dead are dropped", () => {
  const ids = ["a1234567", "b1234567", "c1234567", "d1234567"];
  const dead = P.deadIds(ids, [
    { success: true },
    { success: false, error: { code: "messaging/registration-token-not-registered" } },
    { success: false, error: { code: "messaging/internal-error" } }, // try again next time
    { success: false, error: { code: "messaging/invalid-argument" } },
  ]);
  assert.deepEqual(dead, ["b1234567", "d1234567"]);
});

test("a quiet player is nudged once per match", () => {
  const m = M.newMatch("ludo", ["a", "b"], ["Asha", "Bilal"], false, t0);
  assert.deepEqual(P.toNudge(m, "a", t0 + 5_000), [], "b was just here");
  assert.deepEqual(P.toNudge(m, "a", t0 + 15_000), ["b"]);
  assert.deepEqual(P.toNudge({ ...m, nudged: ["b"] }, "a", t0 + 60_000), [], "already nudged");
  assert.deepEqual(P.toNudge({ ...m, status: "over" }, "a", t0 + 60_000), [], "match over");
  m.lastSeen.b = t0 + 14_000;
  assert.deepEqual(P.toNudge(m, "a", t0 + 15_000), [], "b came back");
});

test("broadcasts need a short title and message", () => {
  assert.equal(P.broadcastRefusal("Weekend bonus", "Double coins all weekend!"), null);
  assert.notEqual(P.broadcastRefusal("", "x"), null);
  assert.notEqual(P.broadcastRefusal("x", "  "), null);
  assert.notEqual(P.broadcastRefusal("x".repeat(80), "y"), null);
  assert.notEqual(P.broadcastRefusal("x", "y".repeat(300)), null);
});

test("payload: Tapzy's channel and icon, page to open, toast flag as text", () => {
  const p = P.payload(P.redemption(true, 100, "Amazon"));
  assert.equal(p.android.notification.channelId, "general");
  assert.equal(p.android.notification.icon, "hs_notify_small");
  assert.equal(p.data.open, "redeem");
  assert.equal(p.data.toast, "1");
  assert.equal(p.data.title, p.notification.title);
  assert.match(p.notification.body, /₹100 Amazon/);
  assert.equal(P.payload(P.roomJoined("Asha", "Ludo")).data.toast, "0", "the app is already showing the match");
});
