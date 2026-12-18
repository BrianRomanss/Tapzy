using System;
using System.Collections.Generic;
using HyperSpace.Ads.Editor;
using HyperSpace.IAP;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Tapzy.Tests
{
    /// <summary>
    /// The reusable packages (Packages/com.hyperspacestudio.ads and .iap): the manifest edit that installs
    /// AdMob in a fresh project, and the IAP purchase flow in simulated (batch) mode.
    /// </summary>
    public class PackageTests
    {
        // ---------- HyperSpace Ads: installing AdMob into a project's manifest ----------

        const string Url = "https://package.openupm.com";

        static string Install(string json)
        {
            json = AdsEditorSetup.AddDependency(json, "com.google.ads.mobile", "11.7.0");
            return AdsEditorSetup.AddScopedRegistry(json, "OpenUPM", Url, "com.google.ads.mobile", "com.google.external-dependency-manager");
        }

        static void AssertInstalled(string json)
        {
            var o = JObject.Parse(json); // still valid JSON
            Assert.AreEqual("11.7.0", (string)o["dependencies"]["com.google.ads.mobile"]);
            var registry = ((JArray)o["scopedRegistries"]).Children<JObject>();
            JObject openUpm = null;
            foreach (var r in registry)
                if ((string)r["url"] == Url) openUpm = r;
            Assert.IsNotNull(openUpm, "OpenUPM registry present");
            var scopes = new List<string>(openUpm["scopes"].ToObject<string[]>());
            CollectionAssert.Contains(scopes, "com.google.ads.mobile");
            CollectionAssert.Contains(scopes, "com.google.external-dependency-manager");
        }

        [Test]
        public void AdMobInstallsIntoAFreshManifest()
        {
            var fresh = "{\n  \"dependencies\": {\n    \"com.unity.ugui\": \"2.0.0\"\n  }\n}\n";
            var once = Install(fresh);
            AssertInstalled(once);
            Assert.AreEqual("2.0.0", (string)JObject.Parse(once)["dependencies"]["com.unity.ugui"], "existing packages kept");
            Assert.AreEqual(once, Install(once), "running again changes nothing");
        }

        [Test]
        public void AdMobInstallsIntoAnEmptyDependencyList()
        {
            AssertInstalled(Install("{\n  \"dependencies\": {}\n}\n"));
        }

        [Test]
        public void AdMobJoinsAnExistingRegistry()
        {
            var other = "{\n  \"dependencies\": {\n    \"a.b\": \"1.0.0\"\n  },\n  \"scopedRegistries\": [\n    {\n      \"name\": \"Other\",\n      \"url\": \"https://example.com\",\n      \"scopes\": [ \"com.example\" ]\n    }\n  ]\n}\n";
            var openUpmWithoutScope = "{\n  \"dependencies\": {\n    \"a.b\": \"1.0.0\"\n  },\n  \"scopedRegistries\": [\n    {\n      \"name\": \"package.openupm.com\",\n      \"url\": \"https://package.openupm.com\",\n      \"scopes\": [\n        \"com.cysharp\"\n      ]\n    }\n  ]\n}\n";
            var a = Install(other);
            AssertInstalled(a);
            Assert.AreEqual(2, ((JArray)JObject.Parse(a)["scopedRegistries"]).Count, "other registry kept");
            var b = Install(openUpmWithoutScope);
            AssertInstalled(b);
            Assert.AreEqual(1, ((JArray)JObject.Parse(b)["scopedRegistries"]).Count, "no duplicate registry");
            Assert.AreEqual(b, Install(b));
        }

        [Test]
        public void AdsUsePlaceholderOutsidePhones()
        {
            Assert.IsFalse(HyperSpace.Ads.Ads.IsRealNetwork);
            var watched = false;
            HyperSpace.Ads.Ads.ShowRewarded(w => watched = w); // batch mode: finishes at once
            Assert.IsTrue(watched);
            Assert.AreEqual(0f, HyperSpace.Ads.Ads.BannerHeightPx);
        }

        // ---------- HyperSpace IAP: simulated purchases ----------

        Action<PurchaseInfo, Action<bool, string>> savedValidator;
        readonly List<PurchaseInfo> purchased = new List<PurchaseInfo>();

        [SetUp]
        public void SetUp()
        {
            savedValidator = Store.Validator;
            Store.Validator = null;
            purchased.Clear();
            Store.Purchased += OnPurchased;
        }

        [TearDown]
        public void TearDown()
        {
            Store.Purchased -= OnPurchased;
            Store.Validator = savedValidator;
            PlayerPrefs.DeleteKey("hyperspace.iap.owned");
            PlayerPrefs.DeleteKey("hyperspace.iap.granted");
        }

        void OnPurchased(PurchaseInfo info) => purchased.Add(info);

        static string NewId(string what) => "test." + what + "." + Guid.NewGuid().ToString("N").Substring(0, 8);

        [Test]
        public void ConsumableIsGrantedEveryTime()
        {
            Assert.IsTrue(Store.Simulated, "tests run in batch mode");
            var id = NewId("coins");
            Store.Initialize(new StoreProduct(id, ProductKind.Consumable, "₹19"));
            PurchaseResult result = null;
            Store.Buy(id, r => result = r);
            Store.Buy(id, r => result = r);
            Assert.IsTrue(result.success, result.message);
            Assert.AreEqual(2, purchased.Count);
            Assert.AreNotEqual(purchased[0].orderId, purchased[1].orderId);
            Assert.IsFalse(Store.Owns(id), "consumables are never owned");
            Assert.AreEqual("₹19", Store.PriceOf(id), "fallback price until the store answers");
        }

        [Test]
        public void NonConsumableIsOwnedOnce()
        {
            var id = NewId("noads");
            Store.Initialize(new StoreProduct(id, ProductKind.NonConsumable));
            Store.Buy(id);
            Assert.IsTrue(Store.Owns(id));
            PurchaseResult again = null;
            Store.Buy(id, r => again = r);
            Assert.IsTrue(again.success);
            Assert.AreEqual(1, purchased.Count, "not granted twice");
        }

        [Test]
        public void RefusedPurchaseIsNotGranted()
        {
            var id = NewId("coins");
            Store.Initialize(new StoreProduct(id, ProductKind.Consumable));
            PurchaseInfo checkedInfo = null;
            Store.Validator = (info, finish) =>
            {
                checkedInfo = info;
                finish(false, "Server says no.");
            };
            PurchaseResult result = null;
            Store.Buy(id, r => result = r);
            Assert.IsNotNull(checkedInfo);
            Assert.AreEqual(id, checkedInfo.productId);
            StringAssert.StartsWith("TEST-", checkedInfo.orderId);
            Assert.IsFalse(result.success);
            Assert.AreEqual("Server says no.", result.message);
            Assert.AreEqual(0, purchased.Count);
        }

        [Test]
        public void UnknownProductFails()
        {
            PurchaseResult result = null;
            Store.Buy(NewId("nothing"), r => result = r);
            Assert.IsFalse(result.success);
        }
    }
}
