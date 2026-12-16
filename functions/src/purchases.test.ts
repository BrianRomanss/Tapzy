// Run with: npm test
import { test } from "node:test";
import assert from "node:assert/strict";
import * as P from "./purchases";

function record(coins: number): P.PurchaseRecord {
  return { uid: "u", productId: "tapzy.coins.small", orderId: "GPA.1", coins, at: 0, refunded: false, clawedBack: 0 };
}

test("packs match the Unity catalogue", () => {
  assert.equal(P.packCoins("tapzy.coins.small"), 1500);
  assert.equal(P.packCoins("tapzy.coins.medium"), 4500);
  assert.equal(P.packCoins("tapzy.coins.large"), 10000);
  assert.equal(P.packCoins("tapzy.coins.mega"), 22000);
  assert.equal(P.packCoins("tapzy.diamonds"), undefined, "nothing but coins is for sale");
  assert.equal(P.packCoins("toString"), undefined, "no prototype keys");
});

test("only a completed purchase is credited", () => {
  assert.equal(P.playRejection({ purchaseState: 0 }, false), null);
  assert.notEqual(P.playRejection({ purchaseState: 1 }, false), null, "cancelled");
  assert.notEqual(P.playRejection({ purchaseState: 2 }, false), null, "pending");
  assert.notEqual(P.playRejection({}, false), null, "no state");
  assert.notEqual(P.playRejection({ purchaseState: 0, purchaseType: 0 }, false), null, "license tester, not allowed");
  assert.equal(P.playRejection({ purchaseState: 0, purchaseType: 0 }, true), null, "license tester, allowed for the closed test");
});

test("a purchase pays once", () => {
  const w = { coins: 100 };
  assert.equal(P.credit(w, undefined, 1500), 1500);
  assert.equal(w.coins, 1600);
  assert.equal(P.credit(w, record(1500), 1500), 0, "the same token again pays nothing");
  assert.equal(w.coins, 1600);
});

test("a refund takes the coins back, never below zero, once", () => {
  const w = { coins: 2000 };
  const r = record(1500);
  assert.equal(P.clawBack(w, r), 1500);
  assert.equal(w.coins, 500);
  assert.equal(r.refunded, true);
  assert.equal(P.clawBack(w, r), 0, "applied once");

  const spent = { coins: 300 };
  const r2 = record(1500);
  assert.equal(P.clawBack(spent, r2), 300);
  assert.equal(spent.coins, 0);
  assert.equal(r2.clawedBack, 300);
});

test("document ids are stable and do not expose the token", () => {
  assert.equal(P.purchaseDocId("abc"), P.purchaseDocId("abc"));
  assert.notEqual(P.purchaseDocId("abc"), P.purchaseDocId("abd"));
  assert.equal(P.purchaseDocId("abc").includes("abc"), false);
});
