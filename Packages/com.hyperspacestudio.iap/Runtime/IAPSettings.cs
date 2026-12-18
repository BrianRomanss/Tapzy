using System;
using System.Collections.Generic;
using UnityEngine;

namespace HyperSpace.IAP
{
    public enum ProductKind
    {
        /// <summary>Bought again and again (coins, gems). Never "owned".</summary>
        Consumable,
        /// <summary>Bought once and kept for ever (remove ads, a level pack).</summary>
        NonConsumable,
        /// <summary>Renews until cancelled (VIP pass).</summary>
        Subscription,
    }

    /// <summary>One product, with the same id as in Google Play Console / App Store Connect.</summary>
    [Serializable]
    public class StoreProduct
    {
        public string id;
        public ProductKind kind;
        [Tooltip("Shown until the store answers with the real local price, e.g. \"₹49\" or \"$0.99\".")]
        public string fallbackPrice;

        public StoreProduct() { }

        public StoreProduct(string id, ProductKind kind, string fallbackPrice = "")
        {
            this.id = id;
            this.kind = kind;
            this.fallbackPrice = fallbackPrice;
        }
    }

    /// <summary>
    /// The project's products, kept at Assets/Resources/HyperSpaceIAPSettings.asset (made for you the first
    /// time the editor loads the package; menu: HyperSpace Studio > IAP > Settings). Products can also be added in
    /// code with <see cref="Store.Initialize"/>.
    /// </summary>
    public class IAPSettings : ScriptableObject
    {
        public const string ResourceName = "HyperSpaceIAPSettings";

        public List<StoreProduct> products = new List<StoreProduct>();

        [Tooltip("Connect to the store when the game starts (if any product is listed here). Off: on the first Store call.")]
        public bool connectOnStart = true;

        [Tooltip("In batch mode (tests, CI) skip the store: Buy succeeds at once with a made-up order id.")]
        public bool simulateInBatchMode = true;

        static IAPSettings cached;

        public static IAPSettings Load()
        {
            if (cached != null) return cached;
            cached = Resources.Load<IAPSettings>(ResourceName);
            if (cached == null) cached = CreateInstance<IAPSettings>();
            return cached;
        }
    }
}
