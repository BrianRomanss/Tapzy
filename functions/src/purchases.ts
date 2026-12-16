// Coin packs sold through Google Play billing: the pure rules, kept apart from Firestore and the
// Google API so they can be unit tested (purchases.test.ts). index.ts does the I/O.
//
// Ground rules (GDD): only coins can be bought. A purchase never pays diamonds or Embers, and every
// purchase is logged so a refunded pack takes its coins back.

import { createHash } from "node:crypto";

/** Product id (a consumable in the Play Console) to coins. Keep in step with Economy.CoinPacks in Unity. */
export const CoinPacks: Readonly<Record<string, number>> = {
  "tapzy.coins.small": 1500,
  "tapzy.coins.medium": 4500,
  "tapzy.coins.large": 10000,
  "tapzy.coins.mega": 22000,
};

export function packCoins(productId: string): number | undefined {
  return Object.prototype.hasOwnProperty.call(CoinPacks, productId) ? CoinPacks[productId] : undefined;
}

/** The fields of Google's ProductPurchase resource (purchases.products.get) that matter here. */
export interface PlayProductPurchase {
  /** 0 purchased, 1 canceled, 2 pending. */
  purchaseState?: number;
  /** 0 yet to be consumed, 1 consumed. */
  consumptionState?: number;
  orderId?: string;
  /** Absent for a real purchase; 0 for a license-tester purchase, 1 promo, 2 rewarded. */
  purchaseType?: number;
}

/** Why Google's answer does not allow crediting, or null when it does. */
export function playRejection(g: PlayProductPurchase, allowTestPurchases: boolean): string | null {
  if (g.purchaseState === 2) return "Payment pending: your coins arrive as soon as it completes.";
  if (g.purchaseState !== 0) return "This purchase was cancelled.";
  if (g.purchaseType === 0 && !allowTestPurchases) return "Test purchases are not accepted.";
  return null;
}

/** One purchase document per purchase token (Google's token is unique per purchase; test orders have no order id). */
export function purchaseDocId(purchaseToken: string): string {
  return createHash("sha256").update(purchaseToken).digest("hex");
}

/** purchases/{purchaseDocId}: every credited pack, so a repeat pays nothing and a refund can find it. */
export interface PurchaseRecord {
  uid: string;
  productId: string;
  orderId: string;
  coins: number;
  at: number;
  refunded: boolean;
  /** Coins actually taken back on refund (the wallet never goes below zero). */
  clawedBack: number;
}

export interface Wallet {
  coins: number;
}

/** Credits a pack the first time its token is seen. Returns the coins paid (0 for a repeat). */
export function credit(wallet: Wallet, existing: PurchaseRecord | undefined, coins: number): number {
  if (existing) return 0;
  wallet.coins += coins;
  return coins;
}

/** A refunded pack takes its coins back, as many as the wallet still holds. Returns the coins taken. */
export function clawBack(wallet: Wallet, record: PurchaseRecord): number {
  if (record.refunded) return 0;
  const taken = Math.min(record.coins, Math.max(0, wallet.coins));
  wallet.coins -= taken;
  record.refunded = true;
  record.clawedBack = taken;
  return taken;
}
