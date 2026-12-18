using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Purchasing;

namespace HyperSpace.IAP
{
    /// <summary>
    /// The whole purchasing API, on Unity IAP 5.
    /// <code>
    /// Store.Purchased += info => { if (info.productId == "coins_100") coins += 100; };
    /// Store.Buy("coins_100", result => ShowToast(result.message));
    /// priceLabel.text = Store.PriceOf("coins_100");
    /// if (Store.Owns("remove_ads")) ...
    /// </code>
    /// A purchase is confirmed (consumed) with the store only after it was granted, and after your
    /// <see cref="Validator"/> accepted it if you set one. If the app closes in between, the store keeps
    /// the purchase pending and hands it back on the next launch, so nothing is lost; the package also
    /// remembers order ids it granted, so a purchase handed back twice is not granted twice.
    /// </summary>
    public static class Store
    {
        const string OwnedKey = "hyperspace.iap.owned";
        const string GrantedKey = "hyperspace.iap.granted";
        const int GrantedKept = 100;

        static StoreController store;
        static bool started, connected;
        static readonly Dictionary<string, StoreProduct> products = new Dictionary<string, StoreProduct>();
        static readonly Dictionary<string, string> prices = new Dictionary<string, string>();
        static readonly Dictionary<string, Action<PurchaseResult>> waiting = new Dictionary<string, Action<PurchaseResult>>();
        static HashSet<string> owned;
        static List<string> granted;

        /// <summary>
        /// Fires once for every purchase to grant: new ones, ones finished after a restart, slow payments
        /// that cleared, and owned items the store hands back (reinstall, Restore; info.restored is true).
        /// Grant the item here. It fires after the <see cref="Validator"/> accepted the purchase.
        /// </summary>
        public static event Action<PurchaseInfo> Purchased;

        /// <summary>Fires when the store has connected and sent its products and prices.</summary>
        public static event Action Ready;

        /// <summary>
        /// Optional server check. Called with each new purchase before it is granted and confirmed; call
        /// finish(true, message) to accept or finish(false, why) to refuse. A refused purchase is never
        /// confirmed, so the store refunds it (Google after 3 days). Leave null to accept every purchase.
        /// If your server grants the item itself (it credits the player's account), do that here and
        /// ignore <see cref="Purchased"/>.
        /// </summary>
        public static Action<PurchaseInfo, Action<bool, string>> Validator;

        public static IAPSettings Settings => IAPSettings.Load();

        /// <summary>True when purchases skip the store (batch mode: tests, CI).</summary>
        public static bool Simulated => Settings.simulateInBatchMode && Application.isBatchMode;

        /// <summary>True once the store is connected and has sent the products.</summary>
        public static bool IsReady { get; private set; }

        public static IEnumerable<StoreProduct> Products => products.Values;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            store = null;
            started = connected = false;
            IsReady = false;
            products.Clear();
            prices.Clear();
            waiting.Clear();
            owned = null;
            granted = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (Settings.connectOnStart && Settings.products.Count > 0) Initialize();
        }

        /// <summary>
        /// Connects to the store with the products from the settings asset plus <paramref name="more"/>.
        /// Safe to call again with more products: they are fetched too.
        /// </summary>
        public static void Initialize(params StoreProduct[] more)
        {
            var added = false;
            foreach (var p in Settings.products.Concat(more ?? Array.Empty<StoreProduct>()))
            {
                if (p == null || string.IsNullOrWhiteSpace(p.id)) continue;
                if (products.ContainsKey(p.id))
                {
                    products[p.id] = p;
                    continue;
                }
                products[p.id] = p;
                added = true;
            }
            if (Simulated) return;
            if (!started)
            {
                started = true;
                Connect();
            }
            else if (connected && added) Fetch();
        }

        static async void Connect()
        {
            try
            {
                store = UnityIAPServices.StoreController();
                store.OnPurchasePending += OnPending;
                store.OnPurchaseFailed += OnFailed;
                store.OnPurchaseDeferred += OnDeferred;
                store.OnPurchasesFetched += OnPurchasesFetched;
                store.OnPurchaseConfirmed += order => NoteOwned(order, false);
                store.OnProductsFetched += OnProducts;
                store.OnProductsFetchFailed += f => Debug.LogWarning("HyperSpace IAP: products unavailable: " + f.FailureReason);
                store.OnStoreDisconnected += d =>
                {
                    connected = false;
                    IsReady = false;
                    Debug.LogWarning("HyperSpace IAP: store disconnected: " + d.message);
                };
                await store.Connect();
                connected = true;
                // purchases left pending last time (app closed, no network) come back through OnPending
                store.ProcessPendingOrdersOnPurchasesFetched(true);
                Fetch();
            }
            catch (Exception e)
            {
                connected = false;
                started = false; // the next Initialize or Buy tries again
                Debug.LogWarning("HyperSpace IAP: could not connect to the store: " + e.Message);
            }
        }

        static void Fetch()
        {
            if (products.Count == 0) return;
            store.FetchProducts(products.Values.Select(p => new ProductDefinition(p.id, TypeOf(p.kind))).ToList());
        }

        static ProductType TypeOf(ProductKind kind) =>
            kind == ProductKind.NonConsumable ? ProductType.NonConsumable
            : kind == ProductKind.Subscription ? ProductType.Subscription
            : ProductType.Consumable;

        static void OnProducts(List<Product> fetched)
        {
            // only real stores' prices: the editor's fake store says $0.01 for everything
            if (Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.IPhonePlayer)
                foreach (var p in fetched)
                    if (p.metadata != null && !string.IsNullOrEmpty(p.metadata.localizedPriceString))
                        prices[p.definition.id] = p.metadata.localizedPriceString;
            IsReady = true;
            store.FetchPurchases();
            Ready?.Invoke();
        }

        // ---------- asking ----------

        /// <summary>The store's local price ("₹49.00", "$0.99"), or the fallback until the store answers.</summary>
        public static string PriceOf(string productId, string fallback = null)
        {
            Initialize();
            if (prices.TryGetValue(productId, out var price)) return price;
            if (fallback != null) return fallback;
            return products.TryGetValue(productId, out var p) ? p.fallbackPrice ?? "" : "";
        }

        /// <summary>
        /// True if the player owns this non-consumable (remembered on the device, and restored from the
        /// store), or has this subscription active right now (from the store only). Always false for consumables.
        /// </summary>
        public static bool Owns(string productId)
        {
            if (!products.TryGetValue(productId, out var p)) return Owned.Contains(productId);
            if (p.kind == ProductKind.Consumable) return false;
            if (p.kind == ProductKind.NonConsumable) return Owned.Contains(productId);
            if (store == null) return false;
            return store.GetPurchases().Any(o => o is ConfirmedOrder && o.CartOrdered.Items().Any(i => i.Product?.definition.id == productId));
        }

        // ---------- buying ----------

        /// <summary>Starts a purchase. <paramref name="done"/> is called once with the outcome.</summary>
        public static void Buy(string productId, Action<PurchaseResult> done = null)
        {
            Initialize();
            if (!products.TryGetValue(productId, out var def))
            {
                done?.Invoke(new PurchaseResult { message = "Unknown product." });
                return;
            }
            if (def.kind == ProductKind.NonConsumable && Owned.Contains(productId))
            {
                done?.Invoke(new PurchaseResult { success = true, message = "You already own this." });
                return;
            }
            if (Simulated)
            {
                var info = new PurchaseInfo { productId = productId, kind = def.kind, orderId = "TEST-" + Guid.NewGuid().ToString("N"), store = "fake" };
                Process(info, done, null);
                return;
            }
            var product = connected ? store.GetProductById(productId) : null;
            if (product == null || !product.availableToPurchase)
            {
                done?.Invoke(new PurchaseResult { message = "The store isn't ready. Check your connection and try again." });
                return;
            }
            if (waiting.ContainsKey(productId))
            {
                done?.Invoke(new PurchaseResult { message = "A purchase is still being processed." });
                return;
            }
            waiting[productId] = done;
            store.PurchaseProduct(product);
        }

        /// <summary>
        /// Asks the store for everything the player owns (needed on iOS behind a "Restore purchases"
        /// button; Google Play restores by itself). Owned items come back through <see cref="Purchased"/>.
        /// </summary>
        public static void Restore(Action<bool, string> done = null)
        {
            Initialize();
            if (Simulated)
            {
                done?.Invoke(true, null);
                return;
            }
            if (!connected)
            {
                done?.Invoke(false, "The store isn't ready.");
                return;
            }
            store.RestoreTransactions((ok, error) =>
            {
                if (ok) store.FetchPurchases();
                done?.Invoke(ok, error);
            });
        }

        static void OnPending(PendingOrder order)
        {
            var product = order.CartOrdered.Items().FirstOrDefault()?.Product;
            var id = product?.definition.id ?? "";
            waiting.TryGetValue(id, out var done);
            waiting.Remove(id);
            var kind = products.TryGetValue(id, out var def) ? def.kind : KindOf(product);
            Process(ReceiptFrom(id, kind, order.Info), done, order);
        }

        /// <summary>Validator, then grant, then confirm with the store.</summary>
        static void Process(PurchaseInfo info, Action<PurchaseResult> done, PendingOrder order)
        {
            void Accept(string message)
            {
                Grant(info);
                if (order != null) store.ConfirmPurchase(order);
                done?.Invoke(new PurchaseResult { success = true, message = string.IsNullOrEmpty(message) ? "Purchase complete." : message, info = info });
            }

            if (Validator == null)
            {
                Accept(null);
                return;
            }
            Validator(info, (ok, message) =>
            {
                if (ok)
                {
                    Accept(message);
                    return;
                }
                // not confirmed: the store keeps it pending and offers it again on the next launch
                Debug.LogWarning("HyperSpace IAP: purchase " + info.orderId + " not accepted yet: " + message);
                done?.Invoke(new PurchaseResult { message = string.IsNullOrEmpty(message) ? "The purchase couldn't be checked. Try again later." : message, info = info });
            });
        }

        static void Grant(PurchaseInfo info)
        {
            var key = info.orderId ?? info.purchaseToken ?? "";
            if (key.Length > 0)
            {
                if (Granted.Contains(key)) return; // handed back twice: already granted
                Granted.Add(key);
                while (Granted.Count > GrantedKept) Granted.RemoveAt(0);
                PlayerPrefs.SetString(GrantedKey, string.Join("\n", Granted));
            }
            if (info.kind != ProductKind.Consumable && Owned.Add(info.productId))
                PlayerPrefs.SetString(OwnedKey, string.Join("\n", Owned));
            PlayerPrefs.Save();
            Purchased?.Invoke(info);
        }

        static void OnFailed(FailedOrder order)
        {
            var id = order.CartOrdered.Items().FirstOrDefault()?.Product?.definition.id ?? "";
            if (!waiting.TryGetValue(id, out var done)) return;
            waiting.Remove(id);
            var reason = order.FailureReason;
            var message = reason == PurchaseFailureReason.UserCancelled ? "Purchase cancelled."
                : reason == PurchaseFailureReason.ExistingPurchasePending ? "A purchase is still being processed."
                : reason == PurchaseFailureReason.DuplicateTransaction ? "You already own this."
                : "The purchase didn't go through.";
            done?.Invoke(new PurchaseResult { cancelled = reason == PurchaseFailureReason.UserCancelled, message = message });
        }

        static void OnDeferred(DeferredOrder order)
        {
            var id = order.CartOrdered.Items().FirstOrDefault()?.Product?.definition.id ?? "";
            if (!waiting.TryGetValue(id, out var done)) return;
            waiting.Remove(id);
            done?.Invoke(new PurchaseResult { pending = true, message = "Payment pending: it arrives as soon as the payment clears." });
        }

        static void OnPurchasesFetched(Orders orders)
        {
            foreach (var order in orders.ConfirmedOrders) NoteOwned(order, true);
        }

        /// <summary>Owned items the store reports (reinstall, another device, Restore) are granted once.</summary>
        static void NoteOwned(Order order, bool restored)
        {
            foreach (var item in order.CartOrdered.Items())
            {
                var id = item.Product?.definition.id;
                if (string.IsNullOrEmpty(id)) continue;
                var kind = products.TryGetValue(id, out var def) ? def.kind : KindOf(item.Product);
                if (kind != ProductKind.NonConsumable || Owned.Contains(id)) continue;
                var info = ReceiptFrom(id, kind, order.Info);
                info.restored = restored;
                Grant(info);
            }
        }

        static ProductKind KindOf(Product product) =>
            product?.definition.type == ProductType.NonConsumable ? ProductKind.NonConsumable
            : product?.definition.type == ProductType.Subscription ? ProductKind.Subscription
            : ProductKind.Consumable;

        static HashSet<string> Owned => owned ??= new HashSet<string>(Split(PlayerPrefs.GetString(OwnedKey, "")));
        static List<string> Granted => granted ??= Split(PlayerPrefs.GetString(GrantedKey, "")).ToList();

        static IEnumerable<string> Split(string s) => s.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);

        // ---------- receipts ----------

        [Serializable] class UnityReceipt { public string Store; public string TransactionID; public string Payload; }
        [Serializable] class GooglePayload { public string json; public string signature; }
        [Serializable] class GooglePurchase { public string orderId; public string productId; public string purchaseToken; }

        /// <summary>
        /// Pulls the order id, and Google's purchase token, out of Unity's receipt (Store, TransactionID,
        /// and for Google a Payload whose "json" is Google's purchase data).
        /// </summary>
        public static PurchaseInfo ReceiptFrom(string productId, ProductKind kind, IOrderInfo info)
        {
            var r = new PurchaseInfo { productId = productId, kind = kind, orderId = info?.TransactionID, store = "fake", receipt = info?.Receipt };
            try
            {
                var unity = JsonUtility.FromJson<UnityReceipt>(info?.Receipt ?? "");
                if (unity == null) return r;
                if (!string.IsNullOrEmpty(unity.Store)) r.store = unity.Store;
                if (unity.Store != "GooglePlay" || string.IsNullOrEmpty(unity.Payload)) return r;
                var payload = JsonUtility.FromJson<GooglePayload>(unity.Payload);
                var purchase = JsonUtility.FromJson<GooglePurchase>(payload.json);
                r.purchaseToken = purchase.purchaseToken;
                if (!string.IsNullOrEmpty(purchase.orderId)) r.orderId = purchase.orderId;
                if (!string.IsNullOrEmpty(purchase.productId)) r.productId = purchase.productId;
            }
            catch (Exception e)
            {
                Debug.LogWarning("HyperSpace IAP: unreadable receipt: " + e.Message);
            }
            return r;
        }
    }
}
