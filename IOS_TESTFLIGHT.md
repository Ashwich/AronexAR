# Aronex AR on iPhone: TestFlight

The game itself is ready for iOS: it uses ARKit, has the camera and local-network permission texts, the app icon, landscape lock and the encryption flag that TestFlight asks about.
Apple only lets apps be signed and uploaded from a Mac. This project does it on a free cloud Mac (GitHub Actions), so **you don't need your own Mac**.

## What you need (one time)

1. **Apple Developer Program** membership: $99/year at <https://developer.apple.com/programs/enroll/>. This is required for TestFlight, and approval can take 1–2 days.
2. A **GitHub** account (free).
3. Your **Unity account** login (the free Personal licence works).

## Step 1: create the app in App Store Connect

1. Go to <https://appstoreconnect.apple.com> and open **Apps**, then **+**, then **New App**.
2. Fill in the form:
   - Platform: iOS
   - Name: Aronex AR
   - Bundle ID: register **com.aronex.ar** first at developer.apple.com, under Certificates, IDs & Profiles, then Identifiers
   - SKU: aronexar
3. Note your **Team ID**: developer.apple.com, then Account, then Membership details (10 characters).

## Step 2: create an App Store Connect API key

1. In App Store Connect, open **Users and Access**, then **Integrations**, then **App Store Connect API**, then **+**.
2. Use the name `github`, with access **App Manager**.
3. Download the `.p8` file (it can only be downloaded once). Note the **Key ID** and the **Issuer ID** shown on that page.

## Step 3: get the Unity licence file

Follow <https://game.ci/docs/github/activation> ("Personal licence"). You end up with the contents of a `.ulf` file.

## Step 4: put the project on GitHub (private repo)

1. Create a **private** repository, then upload the whole `E:\AronexAR` folder. `.gitignore` already skips `Library`, `Builds` and `Logs`.
2. In the repo, open **Settings**, then **Secrets and variables**, then **Actions**, and add these secrets:

| Secret | Value |
|---|---|
| `UNITY_LICENSE` | contents of the `.ulf` file |
| `UNITY_EMAIL` / `UNITY_PASSWORD` | your Unity login |
| `APPLE_TEAM_ID` | the 10-character team id |
| `ASC_KEY_ID` | Key ID from step 2 |
| `ASC_ISSUER_ID` | Issuer ID from step 2 |
| `ASC_KEY_P8` | open the `.p8` in Notepad and paste all of it |

## Step 5: build and upload

1. In the repo, open **Actions**, then **iOS TestFlight**, then **Run workflow**. It takes about 30–50 minutes:
   - Unity exports the Xcode project;
   - the Mac builds it, signs it and uploads it.
2. After Apple processes the build (10–30 min), open App Store Connect, then the app, then **TestFlight**:
   - add yourself and your friends as **testers**;
   - they install the **TestFlight** app on their iPhone and accept the invite.

Every later update: press **Run workflow** again. The build number goes up automatically.

## Notes

- Needs an iPhone with ARKit (iPhone XS / XR or newer) and iOS 15+.
- The first time you open **Multiplayer**, iOS asks for **Local Network** access. Tap **Allow**, or you won't see friends' games.
- iPhone and Android phones can play together on the same Wi-Fi or hotspot.
- On a Mac with Xcode, you can also do it by hand:
  1. In Unity, choose **Aronex > Build iOS (Xcode project)**.
  2. Open `Builds/iOS/Unity-iPhone.xcodeproj`, pick your team under Signing, then use **Product > Archive** and **Distribute App > TestFlight**.
