using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>
    /// Coin shop, opened by tapping the coin counter or GET COINS. Packs are paid through Google Play / the App Store
    /// (Store), with the local price shown on each; a rewarded ad gives a few coins for free (Ads).
    /// </summary>
    public partial class UIManager
    {
        static readonly (string name, string tag)[] PackLooks =
        {
            ("POCKET", ""), ("POUCH", ""), ("CRATE", "POPULAR"), ("VAULT", "BEST VALUE"),
        };

        GameObject shopRoot;
        Text shopCoins, adBtnText;
        Text[] packPrices;
        bool storeHooked;

        void BuildShop()
        {
            shopRoot = NewRect("Shop", root).gameObject;
            Stretch((RectTransform)shopRoot.transform);
            var dim = Img(shopRoot.transform, "Dim", new Color(0.01f, 0.02f, 0.05f, 0.88f), true);
            Stretch(dim.rectTransform);
            dim.gameObject.AddComponent<Button>().onClick.AddListener(CloseShop);
            var card = Card(shopRoot.transform, "Card", Palette.Gold, 0.5f, true);
            Place(card.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500f, 720f));
            var t = Txt(card.transform, "GET COINS", 64, Color.white, TextAnchor.MiddleLeft);
            t.fontStyle = FontStyle.BoldAndItalic;
            Place(t.rectTransform, new Vector2(0f, 1f), new Vector2(50f, -76f), new Vector2(700f, 80f), new Vector2(0f, 0.5f));
            shopCoins = Txt(card.transform, "", 34, Palette.Gold, TextAnchor.MiddleRight);
            Place(shopCoins.rectTransform, new Vector2(1f, 1f), new Vector2(-170f, -76f), new Vector2(500f, 60f), new Vector2(1f, 0.5f));
            FlatBtn(card.transform, "X", new Color(1f, 1f, 1f, 0.1f), Color.white, new Vector2(1f, 1f), new Vector2(-85f, -76f), new Vector2(90f, 80f), 36, CloseShop);

            var packs = ServiceIds.CoinPacks;
            packPrices = new Text[packs.Length];
            for (int i = 0; i < packs.Length; i++)
            {
                var p = (name: PackLooks[i].name, tag: PackLooks[i].tag, coins: packs[i].coins, id: packs[i].id);
                var c = Card(card.transform, "Pack_" + p.name, Palette.Gold, 0.5f + i * 0.25f, true);
                Place(c.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-525f + i * 350f, -20f), new Vector2(325f, 430f));
                c.gameObject.AddComponent<Button>().onClick.AddListener(() => BuyPack(p.id));
                c.gameObject.AddComponent<UIPressScale>();
                var n = Txt(c.transform, p.name, 28, Dim60);
                Place(n.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(300f, 40f));
                // A growing pile of coins.
                for (int k = 0; k <= i + 1; k++)
                {
                    float x = (k - (i + 1) * 0.5f) * 46f;
                    var coin = Img(c.transform, "Coin", Palette.Gold);
                    coin.sprite = circle;
                    Place(coin.rectTransform, new Vector2(0.5f, 1f), new Vector2(x, -145f - (k % 2) * 16f), new Vector2(92f, 92f));
                    var inner = Img(coin.transform, "Inner", new Color(0.85f, 0.6f, 0.1f));
                    inner.sprite = circle;
                    Place(inner.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(62f, 62f));
                }
                var amt = Txt(c.transform, p.coins.ToString(), 60, Color.white);
                amt.fontStyle = FontStyle.BoldAndItalic;
                Place(amt.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 160f), new Vector2(300f, 70f));
                var strip = Img(c.transform, "Price", Palette.Lime);
                Place(strip.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 58f), new Vector2(270f, 72f));
                var st = Txt(strip.transform, "...", 32, Color.black);
                st.resizeTextForBestFit = true; st.resizeTextMaxSize = 32; st.resizeTextMinSize = 16;
                Stretch(st.rectTransform);
                packPrices[i] = st;
                if (p.tag != "") Pill(c.transform, p.tag, Palette.Magenta, Color.white, new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(200f, 38f), 20);
            }
            var adBtn = Img(card.transform, "WatchAd", Palette.Cyan);
            Place(adBtn.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 54f), new Vector2(640f, 62f));
            adBtn.gameObject.AddComponent<Button>().onClick.AddListener(WatchAdForCoins);
            adBtn.gameObject.AddComponent<UIPressScale>();
            adBtnText = Txt(adBtn.transform, "", 26, Color.black);
            Stretch(adBtnText.rectTransform);
            shopRoot.SetActive(false);
        }

        public void ShowShop()
        {
            shopRoot.SetActive(true);
            shopRoot.transform.SetAsLastSibling();
            if (!storeHooked)
            {
                storeHooked = true;
                Store.Changed += msg => { if (!string.IsNullOrEmpty(msg)) Toast(msg); if (msg != null && msg.StartsWith("+")) Sfx.Play("coin", 0.8f); RefreshShop(); };
            }
            Store.Init();
            RefreshShop();
        }

        void RefreshShop()
        {
            if (shopRoot == null) return;
            shopCoins.text = "YOU HAVE  " + Economy.Coins;
            for (int i = 0; i < packPrices.Length; i++) packPrices[i].text = Store.Price(ServiceIds.CoinPacks[i].id) ?? "...";
            int left = Ads.RewardsLeftToday;
            adBtnText.text = left <= 0 ? "FREE COINS: COME BACK TOMORROW"
                           : "WATCH AN AD   +" + Ads.RewardCoins + " COINS   (" + left + " LEFT TODAY)";
            RefreshMenu();
            if (armory.activeSelf) RefreshArmory();
        }

        void WatchAdForCoins()
        {
            if (Ads.RewardsLeftToday <= 0) { Toast("NO MORE FREE COINS TODAY"); return; }
            if (!Ads.RewardedReady) { Toast("NO AD READY - TRY AGAIN IN A MOMENT"); return; }
            Ads.ShowRewarded(ok =>
            {
                if (ok)
                {
                    Economy.GrantCoins(Ads.RewardCoins);
                    Sfx.Play("coin", 0.8f);
                    Toast("+" + Ads.RewardCoins + " COINS");
                }
                RefreshShop();
            });
        }

        public void CloseShop()
        {
            Sfx.Play("beep", 0.4f, 1.2f);
            shopRoot.SetActive(false);
        }

        void BuyPack(string productId)
        {
            Sfx.Play("beep", 0.4f, 1.2f);
            Store.Buy(productId);
        }
    }
}
