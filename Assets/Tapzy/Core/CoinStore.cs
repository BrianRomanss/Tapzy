using System;
using System.Collections.Generic;
using System.Linq;
using HyperSpace.IAP;

namespace Tapzy.Core
{
    /// <summary>
    /// Coin packs, on the HyperSpace IAP package (Packages/com.hyperspacestudio.iap, Unity IAP 5). The store only
    /// reports a purchase; the backend checks it and credits the coins (<see cref="IBackend.CreditPurchase"/>,
    /// set as the package's validator), and only then is the purchase confirmed (consumed) with Google.
    /// If the app closes or the network drops in between, Google keeps the purchase pending and hands it
    /// back on the next launch, so nothing is lost or paid twice. A purchase the server rejects is never
    /// confirmed, and Google refunds it after 3 days.
    ///
    /// In the editor Unity IAP uses its fake store; in batch mode (tests, builds on a server) there is no
    /// store at all and a purchase goes straight to the backend with a made-up order id.
    /// </summary>
    public class CoinStore
    {
        /// <summary>The backend's answer to each order, so Buy can hand on the coins and new state.</summary>
        readonly Dictionary<string, ActionReply> replies = new Dictionary<string, ActionReply>();

        /// <summary>True when purchases skip the store (tests).</summary>
        public bool Simulated => Store.Simulated;

        public CoinStore()
        {
            Store.Validator = (info, finish) =>
                Services.Backend.CreditPurchase(ToReceipt(info), reply =>
                {
                    Services.Apply(reply.state);
                    if (!string.IsNullOrEmpty(info.orderId)) replies[info.orderId] = reply;
                    finish(reply.ok, reply.message);
                });
            Store.Initialize(Economy.CoinPacks.Select(p => new StoreProduct(p.id, ProductKind.Consumable, Fallback(p))).ToArray());
        }

        static string Fallback(CoinPack pack) => "₹" + pack.rupees;

        /// <summary>The store's local price ("₹49.00"), or the GDD's starting price until the store answers.</summary>
        public string PriceOf(CoinPack pack) => Store.PriceOf(pack.id, Fallback(pack));

        public void Buy(string packId, Action<ActionReply> done)
        {
            if (Economy.PackFor(packId) == null)
            {
                done?.Invoke(new ActionReply { message = "Unknown pack." });
                return;
            }
            Store.Buy(packId, result =>
            {
                var orderId = result.info?.orderId;
                if (orderId != null && replies.TryGetValue(orderId, out var reply))
                {
                    replies.Remove(orderId);
                    done?.Invoke(reply);
                    return;
                }
                var message = result.pending ? "Payment pending: your coins arrive as soon as it completes." : result.message;
                done?.Invoke(new ActionReply { ok = result.success, message = message, state = Services.State });
            });
        }

        /// <summary>The package's purchase, in the shape the backend (and the server) expects.</summary>
        public static PurchaseReceipt ToReceipt(PurchaseInfo info) => new PurchaseReceipt
        {
            productId = info.productId,
            orderId = info.orderId,
            purchaseToken = info.purchaseToken,
            store = info.store,
        };
    }
}
