using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Purchasing;

namespace Aronex
{
    /// <summary>
    /// Real-money coin packs through Google Play Billing / the App Store (Unity IAP 5).
    /// Coins are given when the store reports the payment, then the purchase is confirmed (consumed) so the
    /// same pack can be bought again. A purchase that was paid but not yet given (the app closed) is given
    /// the next time the store connects; each transaction is given only once.
    /// In the editor there is no store: packs are given straight away so the shop can be tested.
    /// </summary>
    public static class Store
    {
        static StoreController store;
        static bool connecting;
        public static bool Ready { get; private set; }
        /// <summary>Called when prices arrive or a purchase finishes (message for the player, or null).</summary>
        public static event Action<string> Changed;

        public static void Init()
        {
#if UNITY_EDITOR
            Ready = true;
#else
            if (store != null || connecting) return;
            Connect();
#endif
        }

        static async void Connect()
        {
            connecting = true;
            try
            {
                store = UnityIAPServices.StoreController();
                store.OnPurchasePending += OnPending;
                store.OnPurchaseFailed += OnFailed;
                store.OnPurchaseConfirmed += _ => { };
                store.OnStoreDisconnected += d => { Ready = false; Debug.Log("[Store] disconnected: " + d.message); };
                store.OnProductsFetched += p => { Ready = true; Changed?.Invoke(null); store.FetchPurchases(); };
                store.OnProductsFetchFailed += f => Debug.Log("[Store] products failed: " + f.FailureReason);
                store.OnPurchasesFetched += _ => { };
                store.OnPurchasesFetchFailed += f => Debug.Log("[Store] purchases fetch failed: " + f.message);
                await store.Connect();
                store.FetchProducts(ServiceIds.CoinPacks.Select(p => new ProductDefinition(p.id, ProductType.Consumable)).ToList());
            }
            catch (Exception e)
            {
                Debug.Log("[Store] connect failed: " + e.Message);
                store = null;
            }
            connecting = false;
        }

        /// <summary>Local price ("₹89.00", "$0.99") once the store has answered, else null.</summary>
        public static string Price(string productId)
        {
#if UNITY_EDITOR
            return "FREE";
#else
            var p = store?.GetProductById(productId);
            return p != null && p.availableToPurchase ? p.metadata.localizedPriceString : null;
#endif
        }

        public static void Buy(string productId)
        {
#if UNITY_EDITOR
            Grant(productId, "editor-" + Guid.NewGuid());
            Changed?.Invoke("+" + CoinsFor(productId) + " COINS");
#else
            if (store == null) { Init(); Changed?.Invoke("STORE NOT AVAILABLE - TRY AGAIN"); return; }
            var p = store.GetProductById(productId);
            if (p == null || !p.availableToPurchase) { Changed?.Invoke("STORE NOT AVAILABLE - TRY AGAIN"); return; }
            store.PurchaseProduct(p);
#endif
        }

        static int CoinsFor(string productId)
        {
            foreach (var p in ServiceIds.CoinPacks) if (p.id == productId) return p.coins;
            return 0;
        }

        static void OnPending(PendingOrder order)
        {
            foreach (var item in order.CartOrdered.Items())
                Grant(item.Product.definition.id, order.Info.TransactionID);
            store.ConfirmPurchase(order);
        }

        static void OnFailed(FailedOrder order)
        {
            if (order.FailureReason == PurchaseFailureReason.UserCancelled) { Changed?.Invoke(null); return; }
            Debug.Log("[Store] purchase failed: " + order.FailureReason + " " + order.Details);
            Changed?.Invoke("PURCHASE FAILED");
        }

        static void Grant(string productId, string transaction)
        {
            int coins = CoinsFor(productId);
            if (coins <= 0) return;
            if (!string.IsNullOrEmpty(transaction))
            {
                var done = new List<string>(PlayerPrefs.GetString("aronex_iap_done", "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
                if (done.Contains(transaction)) return;
                done.Add(transaction);
                // Keep the list short: the most recent 50 are enough to stop a repeat.
                if (done.Count > 50) done.RemoveRange(0, done.Count - 50);
                PlayerPrefs.SetString("aronex_iap_done", string.Join("|", done));
            }
            Economy.GrantCoins(coins);
            PlayerPrefs.Save();
            Changed?.Invoke("+" + coins + " COINS");
        }
    }
}
