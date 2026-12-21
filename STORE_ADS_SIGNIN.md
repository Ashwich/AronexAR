# Ads, coin purchases and sign-in: console setup

The code is in place. These ids come from the consoles; until they are filled in, the game uses safe defaults.

| Feature | Code | Default until set up |
|---|---|---|
| AdMob ads | `Scripts/Ads.cs`, ids in `Scripts/ServiceIds.cs` + `Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset` | Google's test ads ("Test Ad" label) |
| Coin packs | `Scripts/Store.cs` (Unity IAP 5), product ids in `ServiceIds.CoinPacks` | Packs show "..." and say the store is not available |
| Sign in with Google (Android) | `Scripts/Account.cs`, `Plugins/Android/GoogleSignIn.java` | Button says Google sign-in is not set up yet |
| Sign in with Apple (iPhone) | `Scripts/Account.cs`, `Plugins/iOS/AronexAppleSignIn.mm` | Works (capability is on, profile updated) |

## AdMob (Google account of the Play Console)
1. admob.google.com: add two apps, "Aronex AR" Android (com.aronex.ar) and iOS.
2. In each app create a **Rewarded** ad unit and an **Interstitial** ad unit.
3. Put the app ids (`ca-app-pub-...~...`) in `GoogleMobileAdsSettings.asset` (`adMobAndroidAppId`, `adMobIOSAppId`)
   and the four ad unit ids (`ca-app-pub-.../...`) in `ServiceIds.cs`.
4. In AdMob > Privacy & messaging, create a GDPR message (the game shows it through Google's consent form).
5. Add `app-ads.txt` to the developer website listed in the stores.

## Coin packs (consumable in-app products, same ids on both stores)
| Product id | Coins | Suggested price |
|---|---|---|
| com.aronex.ar.coins100 | 100 | USD 0.99 / INR 89 |
| com.aronex.ar.coins300 | 300 | USD 1.99 / INR 179 |
| com.aronex.ar.coins800 | 800 | USD 4.99 / INR 449 |
| com.aronex.ar.coins2500 | 2500 | USD 9.99 / INR 899 |

- Play Console: needs a payments profile, and an app bundle with the billing library uploaded to a testing track
  first. Then Monetize > In-app products > create the four. Purchases only work in a copy installed from Play
  (internal testing), not in a side-loaded APK. Add testers as licence testers to buy without being charged.
- App Store Connect: the Paid Applications agreement and banking/tax must be active. Then the app >
  Monetization > In-App Purchases > Consumable, the four ids above, each with a review screenshot.
  Sandbox testers (Users and Access > Sandbox) can buy in TestFlight builds without being charged.

## Sign in with Google (Android)
In Google Cloud Console (the project linked to the Play Console account):
1. OAuth consent screen (External), app name Aronex AR.
2. Credentials > OAuth client id > **Android**: package `com.aronex.ar`, SHA-1 of the signing key
   (the upload key and, for Play builds, the Play App Signing key from Play Console > App integrity).
3. Credentials > OAuth client id > **Web application** (no URLs needed). Put its client id in
   `ServiceIds.GoogleWebClientId`.

## Store listings
Both stores' privacy forms must now say the app shows ads (device advertising id) and has in-app purchases.
