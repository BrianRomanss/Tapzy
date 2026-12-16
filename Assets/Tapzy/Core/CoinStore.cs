using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Purchasing;

namespace Tapzy.Core
{
    /// <summary>
    /// Coin packs through Google Play billing (Unity IAP 5). The store only reports a purchase; the
    /// backend checks it and credits the coins (<see cref="IBackend.CreditPurchase"/>), and only then is
    /// the purchase confirmed (consumed) with Google. If the app closes or the network drops in between,
    /// Google keeps the purchase pending and hands it back on the next launch, so nothing is lost or paid
    /// twice. A purchase the server rejects is never confirmed, and Google refunds it after 3 days.
    ///
    /// In the editor Unity IAP uses its fake store; in batch mode (tests, builds on a server) there is no
    /// store at all and a purchase goes straight to the backend with a made-up order id.
    /// </summary>
    public class CoinStore
    {
        StoreController store;
        bool connected;
        readonly Dictionary<string, string> prices = new Dictionary<string, string>();
        readonly Dictionary<string, Action<ActionReply>> waiting = new Dictionary<string, Action<ActionReply>>();

        /// <summary>True when purchases skip the store (tests).</summary>
        public bool Simulated => Application.isBatchMode;

        public CoinStore()
        {
            if (!Simulated) Connect();
        }

        async void Connect()
        {
            try
            {
                store = UnityIAPServices.StoreController();
                store.OnPurchasePending += OnPending;
                store.OnPurchaseFailed += OnFailed;
                store.OnPurchaseDeferred += OnDeferred;
                store.OnProductsFetched += OnProducts;
                store.OnProductsFetchFailed += f => Debug.LogWarning("Tapzy: coin packs unavailable: " + f.FailureReason);
                store.OnStoreDisconnected += d =>
                {
                    connected = false;
                    Debug.LogWarning("Tapzy: store disconnected: " + d.message);
                };
                await store.Connect();
                connected = true;
                // purchases left pending last time (app closed, no network) come back through OnPending
                store.ProcessPendingOrdersOnPurchasesFetched(true);
                store.FetchProducts(Economy.CoinPacks.Select(p => new ProductDefinition(p.id, ProductType.Consumable)).ToList());
            }
            catch (Exception e)
            {
                connected = false;
                Debug.LogWarning("Tapzy: could not connect to the store: " + e.Message);
            }
        }

        void OnProducts(List<Product> products)
        {
            // only Google Play's prices are real: the editor's fake store says $0.01 for everything
            if (Application.platform == RuntimePlatform.Android)
                foreach (var p in products)
                    if (p.metadata != null && !string.IsNullOrEmpty(p.metadata.localizedPriceString))
                        prices[p.definition.id] = p.metadata.localizedPriceString;
            store.FetchPurchases();
        }

        /// <summary>The store's local price ("₹49.00"), or the GDD's starting price until the store answers.</summary>
        public string PriceOf(CoinPack pack) => prices.TryGetValue(pack.id, out var s) ? s : "₹" + pack.rupees;

        public void Buy(string packId, Action<ActionReply> done)
        {
            if (Economy.PackFor(packId) == null)
            {
                done?.Invoke(new ActionReply { message = "Unknown pack." });
                return;
            }
            if (Simulated)
            {
                Credit(new PurchaseReceipt { productId = packId, orderId = "TEST-" + Guid.NewGuid().ToString("N"), store = "fake" }, done);
                return;
            }
            var product = connected ? store.GetProductById(packId) : null;
            if (product == null || !product.availableToPurchase)
            {
                done?.Invoke(new ActionReply { message = "The store isn't ready. Check your connection and try again." });
                return;
            }
            waiting[packId] = done;
            store.PurchaseProduct(product);
        }

        void OnPending(PendingOrder order)
        {
            var product = order.CartOrdered.Items().FirstOrDefault()?.Product;
            var id = product?.definition.id;
            var receipt = ReceiptFrom(id, order.Info);
            waiting.TryGetValue(id ?? "", out var done);
            waiting.Remove(id ?? "");
            Services.Backend.CreditPurchase(receipt, reply =>
            {
                // only a purchase the backend accepted (or had already credited) is consumed
                if (reply.ok) store.ConfirmPurchase(order);
                else Debug.LogWarning("Tapzy: purchase not credited yet: " + reply.message);
                Services.Finish(reply, done);
            });
        }

        void OnFailed(FailedOrder order)
        {
            var id = order.CartOrdered.Items().FirstOrDefault()?.Product?.definition.id ?? "";
            if (!waiting.TryGetValue(id, out var done)) return;
            waiting.Remove(id);
            var message = order.FailureReason == PurchaseFailureReason.UserCancelled ? "Purchase cancelled."
                : order.FailureReason == PurchaseFailureReason.ExistingPurchasePending ? "A purchase is still being processed."
                : "The purchase didn't go through.";
            done?.Invoke(new ActionReply { message = message });
        }

        void OnDeferred(DeferredOrder order)
        {
            var id = order.CartOrdered.Items().FirstOrDefault()?.Product?.definition.id ?? "";
            if (!waiting.TryGetValue(id, out var done)) return;
            waiting.Remove(id);
            done?.Invoke(new ActionReply { message = "Payment pending: your coins arrive as soon as it completes." });
        }

        void Credit(PurchaseReceipt receipt, Action<ActionReply> done) =>
            Services.Backend.CreditPurchase(receipt, reply => Services.Finish(reply, done));

        // ---------- receipts ----------

        [Serializable] class UnityReceipt { public string Store; public string TransactionID; public string Payload; }
        [Serializable] class GooglePayload { public string json; public string signature; }
        [Serializable] class GooglePurchase { public string orderId; public string productId; public string purchaseToken; }

        /// <summary>
        /// Pulls Google's order id and purchase token out of Unity's receipt (Store, TransactionID, and a
        /// Payload whose "json" is Google's purchase data). The server checks the token with Google.
        /// </summary>
        public static PurchaseReceipt ReceiptFrom(string productId, IOrderInfo info)
        {
            var r = new PurchaseReceipt { productId = productId, orderId = info?.TransactionID, store = "fake" };
            try
            {
                var unity = JsonUtility.FromJson<UnityReceipt>(info?.Receipt ?? "");
                if (unity == null) return r;
                r.store = unity.Store;
                if (unity.Store != "GooglePlay" || string.IsNullOrEmpty(unity.Payload)) return r;
                var payload = JsonUtility.FromJson<GooglePayload>(unity.Payload);
                var purchase = JsonUtility.FromJson<GooglePurchase>(payload.json);
                r.purchaseToken = purchase.purchaseToken;
                if (!string.IsNullOrEmpty(purchase.orderId)) r.orderId = purchase.orderId;
                if (!string.IsNullOrEmpty(purchase.productId)) r.productId = purchase.productId;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Tapzy: unreadable receipt: " + e.Message);
            }
            return r;
        }
    }
}
