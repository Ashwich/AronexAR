using UnityEngine;
using UnityEngine.UI;

namespace Aronex
{
    /// <summary>
    /// Coin shop, opened by tapping the coin counter or GET COINS.
    /// Test phase: tapping a pack just adds the coins. When real payments are added, only BuyPack changes: start the
    /// App Store / Google Play purchase there and call Economy.GrantCoins once the store confirms it.
    /// </summary>
    public partial class UIManager
    {
        static readonly (string name, int coins, string tag)[] Packs =
        {
            ("POCKET", 100, ""), ("POUCH", 300, ""), ("CRATE", 800, "POPULAR"), ("VAULT", 2500, "BEST VALUE"),
        };

        GameObject shopRoot;
        Text shopCoins;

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

            for (int i = 0; i < Packs.Length; i++)
            {
                var p = Packs[i];
                var c = Card(card.transform, "Pack_" + p.name, Palette.Gold, 0.5f + i * 0.25f, true);
                Place(c.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-525f + i * 350f, -20f), new Vector2(325f, 430f));
                c.gameObject.AddComponent<Button>().onClick.AddListener(() => BuyPack(p.coins));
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
                var strip = Img(c.transform, "Free", Palette.Lime);
                Place(strip.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 58f), new Vector2(270f, 72f));
                var st = Txt(strip.transform, "FREE", 32, Color.black);
                Stretch(st.rectTransform);
                if (p.tag != "") Pill(c.transform, p.tag, Palette.Magenta, Color.white, new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(200f, 38f), 20);
            }
            var note = Txt(card.transform, "Coins are free while the game is being tested.", 22, Dim60, TextAnchor.MiddleCenter, FontStyle.Normal);
            Place(note.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 48f), new Vector2(1200f, 34f));
            shopRoot.SetActive(false);
        }

        public void ShowShop()
        {
            shopRoot.SetActive(true);
            shopRoot.transform.SetAsLastSibling();
            shopCoins.text = "YOU HAVE  " + Economy.Coins;
        }

        public void CloseShop()
        {
            Sfx.Play("beep", 0.4f, 1.2f);
            shopRoot.SetActive(false);
        }

        void BuyPack(int coins)
        {
            Economy.GrantCoins(coins);
            Sfx.Play("coin", 0.8f);
            shopCoins.text = "YOU HAVE  " + Economy.Coins;
            RefreshMenu();
            if (armory.activeSelf) RefreshArmory();
        }
    }
}
