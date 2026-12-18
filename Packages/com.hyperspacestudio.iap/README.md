# HyperSpace IAP

In-app purchases with one static class, `HyperSpace.IAP.Store`. It runs on Unity IAP 5 (Google Play and the Apple App Store).

- List your products in a settings asset (or in code), call `Store.Buy`, and grant the item in one event.
- A purchase is confirmed with the store only **after** you have granted it. If the app closes halfway through, the store hands the purchase back on the next launch, so the player never loses one. The package remembers which orders it has granted, so a purchase that comes back is not granted twice.
- You can optionally check each purchase on your own server before it is confirmed.
- **Editor:** Unity's fake store pops up. **Batch mode (tests, CI):** no store at all, and `Buy` succeeds at once with a `TEST-...` order id.

## 1. Add it to a project

Pick one (the same as HyperSpace Ads):

- **Copy:** copy the `com.hyperspacestudio.iap` folder into the new project's `Packages/` folder.
- **Shared folder:** add `"com.hyperspacestudio.iap": "file:C:/path/to/com.hyperspacestudio.iap"` to `Packages/manifest.json`.
- **Git:** add `"com.hyperspacestudio.iap": "https://github.com/<you>/<repo>.git?path=/Packages/com.hyperspacestudio.iap"`.

Unity IAP 5.1.0 (`com.unity.purchasing`) comes with it as a dependency. When the editor opens the project, the package makes `Assets/Resources/HyperSpaceIAPSettings.asset`.

## 2. Add your products

Open **HyperSpace Studio > IAP > Settings** and add one row per product:

| Field | Example | Notes |
|---|---|---|
| Id | `coins_small` | Exactly the product id from Play Console / App Store Connect |
| Kind | Consumable | **Consumable** (coins, gems), **NonConsumable** (remove ads), **Subscription** |
| Fallback Price | `₹19` | Shown until the store sends the real local price |

You can add products in code instead (or as well). Call this as early as you like; you can call it again with more products:

```csharp
Store.Initialize(
    new StoreProduct("coins_small", ProductKind.Consumable, "₹19"),
    new StoreProduct("remove_ads", ProductKind.NonConsumable, "₹99"));
```

## 3. Use it

```csharp
using HyperSpace.IAP;

void Awake()
{
    // Grant items here. This fires for new purchases, for ones that finish after a restart,
    // for slow payments that clear later, and for owned items restored on a new install.
    Store.Purchased += info =>
    {
        switch (info.productId)
        {
            case "coins_small": coins += 1500; break;
            case "remove_ads": HyperSpace.Ads.Ads.AdsRemoved = true; break;
        }
    };
}

// Buy button
Store.Buy("coins_small", result =>
{
    ShowToast(result.message);   // "Purchase complete.", "Purchase cancelled.", ...
    // result.success / result.pending / result.cancelled if you need them
});

// Price label: the store's local price ("₹19.00") once it's known, the fallback before that
priceText.text = Store.PriceOf("coins_small");
Store.Ready += () => priceText.text = Store.PriceOf("coins_small");

// Owned? (non-consumables; subscriptions = active right now)
if (Store.Owns("remove_ads")) HideRemoveAdsButton();

// iOS needs a "Restore purchases" button (Google Play restores by itself)
Store.Restore((ok, error) => ShowToast(ok ? "Purchases restored." : error));
```

Grant items in `Purchased`, **not** in the `Buy` callback. Only `Purchased` sees purchases that complete after a restart or a slow payment.

## 4. Optional: check purchases on your server

Set a validator, and every new purchase goes to it before it is granted and confirmed:

```csharp
Store.Validator = (info, finish) =>
{
    // info.productId, info.orderId, info.purchaseToken (Google), info.store, info.receipt (raw)
    MyServer.Verify(info, ok => finish(ok, ok ? null : "Couldn't verify the purchase."));
};
```

- `finish(true, message)` grants and confirms the purchase.
- `finish(false, why)` does **not** confirm it. The store offers the purchase again on the next launch. If it is never confirmed, Google refunds it after 3 days.
- If your server credits the player's account itself, do that inside the validator and don't use `Purchased` for that product.

On Google Play, the server checks `purchaseToken` with the Play Developer API (`purchases.products.get`). Tapzy's `functions/src/purchases.ts` is a working example.

## 5. Store setup (once per game)

1. **Google Play:** upload a build that contains Unity IAP to a test track. Then create the in-app products with the same ids. Add your Google account as a licence tester, so purchases are free test purchases.
2. **App Store:** create the in-app purchases in App Store Connect, and test with a sandbox account.
3. Prices come from the store. The fallback price only shows until the store answers, and always shows in the editor.

## Settings (HyperSpace Studio > IAP > Settings)

| Setting | Default | What it does |
|---|---|---|
| Products | empty | The product list (see above) |
| Connect On Start | on | Connects to the store when the game starts, if any product is listed |
| Simulate In Batch Mode | on | In tests and CI, `Buy` skips the store and succeeds at once |

## Notes

- Messages in `PurchaseResult.message` are short English sentences you can show the player as they are.
- `Owns` for non-consumables is saved on the device (PlayerPrefs). It is also rebuilt from the store on a new install. For anything worth cheating for, keep ownership on your server.
- For subscriptions, `Owns` asks the store, so it is only true once the store has connected. For expiry dates, use your server or Unity IAP's `SubscriptionInfo`.

## Files

```
Runtime/Store.cs          the static API
Runtime/IAPSettings.cs    the settings asset, StoreProduct, ProductKind
Runtime/PurchaseInfo.cs   PurchaseInfo and PurchaseResult
Editor/IAPEditorSetup.cs  makes the settings asset
```
