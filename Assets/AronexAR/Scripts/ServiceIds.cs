namespace Aronex
{
    /// <summary>
    /// Ids from the store and ad consoles, in one place.
    /// Ads: Google's public TEST ad units until the real AdMob ones are filled in (test ads are labelled "Test Ad").
    /// The AdMob app ids live in Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset.
    /// </summary>
    public static class ServiceIds
    {
#if UNITY_IOS
        public const string AdRewarded = "ca-app-pub-3940256099942544/1712485313";
        public const string AdInterstitial = "ca-app-pub-3940256099942544/4411468910";
#else
        public const string AdRewarded = "ca-app-pub-3940256099942544/5224354917";
        public const string AdInterstitial = "ca-app-pub-3940256099942544/1033173712";
#endif

        /// <summary>Coin packs: the same product ids in Google Play Console and App Store Connect (consumables).</summary>
        public static readonly (string id, int coins)[] CoinPacks =
        {
            ("com.aronex.ar.coins100", 100),
            ("com.aronex.ar.coins300", 300),
            ("com.aronex.ar.coins800", 800),
            ("com.aronex.ar.coins2500", 2500),
        };

        /// <summary>
        /// Google sign-in (Android): the OAuth "Web application" client id from Google Cloud Console
        /// (the project also needs an "Android" client with package com.aronex.ar and the signing key's SHA-1).
        /// Empty = the button explains that sign-in is not set up yet.
        /// </summary>
        public const string GoogleWebClientId = "";
    }
}
