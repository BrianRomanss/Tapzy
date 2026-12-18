using System;

namespace HyperSpace.IAP
{
    /// <summary>What a purchase is, as the store reported it. Send it to your server to check it.</summary>
    [Serializable]
    public class PurchaseInfo
    {
        public string productId;
        public ProductKind kind;
        /// <summary>Google's order id (GPA.xxxx), Apple's transaction id, or "TEST-..." when simulated.</summary>
        public string orderId;
        /// <summary>Google Play's purchase token: what a server checks with the Play Developer API. Empty elsewhere.</summary>
        public string purchaseToken;
        /// <summary>"GooglePlay", "AppleAppStore", "fake" (editor test store or simulated).</summary>
        public string store;
        /// <summary>Unity IAP's whole receipt JSON, for Apple or anything not pulled out above.</summary>
        public string receipt;
        /// <summary>True for a non-consumable or subscription the store handed back (reinstall, Restore), not a new purchase.</summary>
        public bool restored;
    }

    /// <summary>The outcome of <see cref="Store.Buy"/>.</summary>
    public class PurchaseResult
    {
        /// <summary>Paid, checked (when there is a validator) and granted.</summary>
        public bool success;
        /// <summary>The player chose a slow payment method; <see cref="Store.Purchased"/> fires when it clears.</summary>
        public bool pending;
        public bool cancelled;
        /// <summary>A short sentence you can show the player.</summary>
        public string message;
        public PurchaseInfo info;
    }
}
