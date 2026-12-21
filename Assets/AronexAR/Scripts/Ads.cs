using System;
using UnityEngine;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
#endif

namespace Aronex
{
    /// <summary>
    /// AdMob. Two kinds of ad, never during a multiplayer match:
    ///  - rewarded: "watch an ad for coins" in the coin shop (the player chooses to watch);
    ///  - interstitial: a full-screen ad after every second zombie game, when the player leaves the results screen.
    /// Asks for consent first where the law needs it (EU/UK), using Google's consent form.
    /// The ad unit ids below are Google's public test ids until the real ones are filled in (ServiceIds).
    /// </summary>
    public static class Ads
    {
        public const int RewardCoins = 20, RewardsPerDay = 10;
        const int InterstitialEvery = 2;
        const float InterstitialGap = 120f;   // seconds between full-screen ads at least

        static bool started, ready;
        static float lastInterstitial = -999f;
        static int gamesSinceAd;

        public static bool RewardedReady
        {
            get
            {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
                return rewarded != null && rewarded.CanShowAd();
#else
                return true;
#endif
            }
        }

        public static int RewardsLeftToday
        {
            get
            {
                string today = DateTime.Now.ToString("yyyyMMdd");
                if (PlayerPrefs.GetString("aronex_ad_day", "") != today) return RewardsPerDay;
                return Mathf.Max(0, RewardsPerDay - PlayerPrefs.GetInt("aronex_ad_count", 0));
            }
        }

        static void CountReward()
        {
            string today = DateTime.Now.ToString("yyyyMMdd");
            if (PlayerPrefs.GetString("aronex_ad_day", "") != today) { PlayerPrefs.SetString("aronex_ad_day", today); PlayerPrefs.SetInt("aronex_ad_count", 0); }
            PlayerPrefs.SetInt("aronex_ad_count", PlayerPrefs.GetInt("aronex_ad_count", 0) + 1);
            PlayerPrefs.Save();
        }

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        static RewardedAd rewarded;
        static InterstitialAd interstitial;

        /// <summary>Called once at start-up.</summary>
        public static void Init()
        {
            if (started) return;
            started = true;
            MobileAds.RaiseAdEventsOnUnityMainThread = true;
            var p = new ConsentRequestParameters();
            ConsentInformation.Update(p, err =>
            {
                if (err != null) Debug.Log("[Ads] consent info: " + err.Message);
                ConsentForm.LoadAndShowConsentFormIfRequired(formErr =>
                {
                    if (formErr != null) Debug.Log("[Ads] consent form: " + formErr.Message);
                    if (ConsentInformation.CanRequestAds()) StartAds();
                });
            });
            // Consent from an earlier session: no need to wait for the update.
            if (ConsentInformation.CanRequestAds()) StartAds();
        }

        static void StartAds()
        {
            if (ready) return;
            ready = true;
            MobileAds.Initialize(_ => { LoadRewarded(); LoadInterstitial(); });
        }

        static void LoadRewarded()
        {
            if (rewarded != null) { rewarded.Destroy(); rewarded = null; }
            RewardedAd.Load(ServiceIds.AdRewarded, new AdRequest(), (ad, err) =>
            {
                if (err != null || ad == null) { Debug.Log("[Ads] rewarded failed: " + err); Retry(LoadRewarded); return; }
                rewarded = ad;
                ad.OnAdFullScreenContentClosed += LoadRewarded;
                ad.OnAdFullScreenContentFailed += _ => LoadRewarded();
            });
        }

        static void LoadInterstitial()
        {
            if (interstitial != null) { interstitial.Destroy(); interstitial = null; }
            InterstitialAd.Load(ServiceIds.AdInterstitial, new AdRequest(), (ad, err) =>
            {
                if (err != null || ad == null) { Debug.Log("[Ads] interstitial failed: " + err); Retry(LoadInterstitial); return; }
                interstitial = ad;
            });
        }

        static void Retry(Action a) => UIManager.I?.StartCoroutine(RetryLater(a));

        static System.Collections.IEnumerator RetryLater(Action a)
        {
            yield return new WaitForSecondsRealtime(30f);
            a();
        }

        /// <summary>Shows a rewarded ad; done(true) if the player watched it to the end.</summary>
        public static void ShowRewarded(Action<bool> done)
        {
            if (rewarded == null || !rewarded.CanShowAd() || RewardsLeftToday <= 0) { done(false); return; }
            bool earned = false;
            var ad = rewarded;
            ad.OnAdFullScreenContentClosed += () => { if (earned) CountReward(); done(earned); };
            ad.OnAdFullScreenContentFailed += _ => done(false);
            ad.Show(_ => earned = true);
        }

        /// <summary>A zombie game ended and the player is leaving the results: maybe a full-screen ad first.</summary>
        public static void AfterGame(Action then)
        {
            gamesSinceAd++;
            bool show = interstitial != null && interstitial.CanShowAd() && gamesSinceAd >= InterstitialEvery
                        && Time.realtimeSinceStartup - lastInterstitial > InterstitialGap && !NetGame.Active;
            if (!show) { then(); return; }
            gamesSinceAd = 0;
            lastInterstitial = Time.realtimeSinceStartup;
            var ad = interstitial;
            interstitial = null;
            bool called = false;
            void Finish() { if (called) return; called = true; ad.Destroy(); LoadInterstitial(); then(); }
            ad.OnAdFullScreenContentClosed += Finish;
            ad.OnAdFullScreenContentFailed += _ => Finish();
            ad.Show();
        }

        /// <summary>EU/UK players must be able to change their ad consent later (Settings).</summary>
        public static bool PrivacyOptionsNeeded =>
            ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;

        public static void ShowPrivacyOptions() =>
            ConsentForm.ShowPrivacyOptionsForm(err => { if (err != null) Debug.Log("[Ads] privacy form: " + err.Message); });
#else
        // Editor and desktop: no ad SDK; a rewarded "ad" pays straight away so the shop can be tested.
        public static void Init() { started = ready = true; }
        public static void ShowRewarded(Action<bool> done) { if (RewardsLeftToday <= 0) { done(false); return; } CountReward(); done(true); }
        public static void AfterGame(Action then) { gamesSinceAd++; then(); }
        public static bool PrivacyOptionsNeeded => false;
        public static void ShowPrivacyOptions() { }
#endif
    }
}
