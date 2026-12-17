# Aronex AR

AR laser-combat game for Android (ARCore) and iOS (ARKit), built with Unity 6 + AR Foundation.

**Phase 1 (this build):** solo modes
- **Zombie Survival:** endless waves. Zombies climb out of glowing floor portals, shamble or sprint at you, and lunge. Walkers, Runners (wave 2+) and armoured Brutes (wave 3+). Headshots deal double damage.
- **Drone Assault:** 10 waves. Drones strafe around you, charge their eye and fire plasma orbs. You can shoot the orbs down for bonus points. Destroyed drones crash and explode.
- **Progression:** XP, levels 1–50, six gun skins (Standard, Neon Pulse, Plasma Core, Toxic, Gold Elite, Cyber Dragon), saved on the device.
- **Feel:** glowing beams, muzzle flash, sparks, explosions, damage numbers, hit markers, combo multiplier, screen shake, red damage vignette, vibration, synthesized sound effects.

Everything (models, effects, sounds, UI) is generated in code, so the project has no asset dependencies yet. Later phases can swap the primitive models for Mixamo characters.

## 1. Install Unity (one time)

1. Open **Unity Hub** (already installed), sign in with a free Unity account.
2. **Settings > Installs > Installs location:** set it to `E:\Unity\Editors`.
3. **Installs > Install Editor > Unity 6 (LTS)**, tick the modules:
   - Android Build Support, plus OpenJDK and Android SDK & NDK Tools
   - iOS Build Support (optional on Windows; iPhone builds need a Mac)

## 2. Open the project

1. Unity Hub > **Projects > Add > Add project from disk** > choose `E:\AronexAR`.
2. Open it with Unity 6. The first import takes 5–15 minutes on this laptop (packages and AR plugins download).
3. On first open, the **Aronex > Setup Project** script runs automatically. It:
   - creates the materials and textures,
   - sets Android (API 26+, ARM64, IL2CPP, OpenGL ES 3) and iOS (camera permission, iOS 15+) settings,
   - enables ARCore and ARKit in XR Plug-in Management,
   - builds `Assets/Scenes/Main.unity` with the AR rig and the game.
4. If Unity asks to **restart for the new Input System**, click Restart.
5. If anything looks missing, run **Aronex > Setup Project** again from the top menu.

If package versions fail to resolve, open **Window > Package Manager** and update *AR Foundation*, *Google ARCore XR Plugin*, *Apple ARKit XR Plugin* and *Input System* to the versions it recommends.

## 3. Test on the laptop (no phone needed)

Open `Assets/Scenes/Main.unity` and press **Play**. With no AR device, the game runs in **PC test mode**:

| Action | Key |
|---|---|
| Move | W A S D |
| Look | hold right mouse button and drag |
| Fire | left click |
| Aim down sights | E, Shift or middle mouse |
| Reload | R |
| Grenade (hold to aim, release to throw) | G |
| Swap to pistol and back | Q, 1, 2 |
| +1000 XP / +100 coins (editor only) | F9 / F10 |

Set the Game view to a landscape resolution such as 1920x1080.

**Automated check:** `Unity -batchmode -projectPath E:/AronexAR -executeMethod AronexEditor.AronexSmoke.Run -aronexSmoke`
plays through every screen, gun, grenade, lobby and drone wave, and saves screenshots plus `report.txt` to `Logs/smoke/`.

### On the phone
- Landscape only. All combat is on PUBG-style buttons: **FIRE** (right, plus an optional left one), **AIM**, **RELOAD**, **GRENADE** (hold to see the arc and landing ring, release to throw, drag off the button to cancel), **SWAP**.
- **Main menu > CONTROLS**: drag any button, resize it, change opacity, turn the left FIRE on or off, set AIM to tap or hold. Tap SAVE.
- The gun and hands follow your real body: lean, crouch, walk and turn and the view model sways and bobs with you (6-DoF AR tracking, not just the gyro).

### Distance: running away works
Everything is measured in real metres as you walk.
- **Zombies** move at real walking speeds: walkers 0.5–1.0 m/s, brutes 0.45 m/s, runners sprint 1.8–2.3 m/s for about 4 s and then tire to a walk. You can out-walk walkers and out-jog runners.
- Each type can only track you up to a range: walkers 14 m, runners 20 m, brutes 11 m, drones 20 m. Past that they **lose you**. They search where they last saw you for about 6 s, then sink back into the ground (drones fly off).
  - Enemies that gave up come back later (6–10 s), so the wave still has to be cleared.
  - Shooting a lost enemy gives your position away.
- **Drones** patrol an 18 m zone around where they appeared. They hold position 3.5–5.5 m away on their own side (they no longer jump in front of you). They fly at most 2.8 m/s and only shoot within 9 m.
- **Radar** (bottom-left, heading-up, 20 m range):
  - red = zombies, orange = drones, grey = enemies that lost you, gold = ammo, small yellow = coins;
  - above it: `NEAREST 4.2 m · 2 TRACKING YOU` or `THEY LOST YOU`.

### Limited ammo
- The HUD shows **magazine / spare rounds**. Every gun starts with 3 spare magazines and can carry 6.
- Reloading uses up spares. At 0 / 0 you switch to your other gun automatically, then it's "NO AMMO".
- **Ammo crates** drop about every 40 s, 5–12 m away (4–7 m, and quicker, when you're nearly out). Each crate has a tall yellow light, a radar marker and an on-screen arrow with its distance. Walk within 1.2 m to grab 2 magazines per gun.
- Enemies sometimes drop a small ammo box: walkers 15%, runners 12%, drones 25%, brutes 50%.
- In multiplayer you respawn with full ammo.

### Coins and guns
Coins drop rarely: walkers 12%, runners 15%, brutes 60% (up to 2), drones 30%. Walk over a coin or shoot it.
Bonus coins: +1 every 3rd zombie wave, +3 for beating Drone Assault, multiplayer up to 5 + 2 for a win.

| Gun | Type | Price |
|---|---|---|
| P9 Viper | pistol (always your sidearm) | free |
| VX-9 Vector | SMG | 40 |
| AR-7 Ranger | rifle, red dot | 90 |
| Breaker-12 | pump shotgun | 150 |
| Longshot .308 | bolt sniper, scope | 250 |

**Armory > UPGRADES** (per gun, kept forever, 3 levels each, bought with coins):
- DAMAGE: +10% per level
- EXTENDED MAG: +15% per level
- FAST RELOAD: −10% per level
- STABILITY: −12% recoil and spread per level

**Armory > SKINS**: 12 skins, including Woodland / Arctic camo, Urban Digital, Tiger Stripe and Carbon Fiber patterns. Each one unlocks at its level, or earlier for coins. Each gun wears its own skin.

## Multiplayer (Wi-Fi or hotspot)

1. Everyone joins the same Wi-Fi, **or** one phone turns on its hotspot and the others connect to it. No internet needed.
   The lobby buttons **TURN ON MY HOTSPOT** / **JOIN A FRIEND'S HOTSPOT** open the phone's settings page for this (on iPhone: Settings > Personal Hotspot / Wi-Fi).
2. One player: **MULTIPLAYER > HOST A GAME**. The others see "*<host name>*'s game" under **Games nearby**, with the player count, and tap **JOIN**. No IP addresses.
   - Phones find games by broadcast, by asking the hotspot phone directly, and by quickly checking every address on the network. This also works on iPhone and on routers that block broadcast.
   - If it still doesn't appear, type the host's 4-letter **ROOM CODE** (shown on the host's screen) and tap **JOIN**.
3. Host picks Free for all / Teams and kills to win, then **START MATCH**.
4. Everyone scans the floor, then sets the **shared start point**: pick one spot on a wall, press the back of
   your phone flat against it at chest height, and tap **SET START POINT**. This lines up every phone's world.
5. Host taps **BEGIN MATCH**. Shoot the other players' glowing body outlines (headshots do 1.6x damage).

## 4. Build to an Android phone

1. Enable **Developer options > USB debugging** on the phone and connect it by USB.
2. **File > Build Profiles** (or Build Settings) > **Android > Switch Platform**.
3. **Build And Run**. The first Android build takes 10–20 minutes on this laptop; later builds are faster.
4. The phone needs ARCore support ("Google Play Services for AR"); most phones from 2019 onward have it.

Close Chrome and other heavy apps while building: this laptop has 8 GB RAM.

## 5. iPhone / TestFlight

See **[IOS_TESTFLIGHT.md](IOS_TESTFLIGHT.md)**: GitHub Actions (cloud Mac) builds the iPhone app and uploads it to TestFlight, so no Mac is needed.
It needs an Apple Developer account. **Aronex > Build iOS (Xcode project)** exports the Xcode project locally.

## App icon and intro
- `Tools/blender/make_icon.py` renders the icon (neon reticle "A"): `Assets/AronexAR/Icons`. The setup applies it to Android (including adaptive layers) and iOS.
- The game starts with its own ~3 s animated intro (tap to skip); the Unity splash is off.

## Zombies
`Tools/blender/make_zombie.py` builds the zombie body:
- one smooth mesh per joint (legs, torso, head, arms);
- sculpted face (sunken eyes, open jaw, broken teeth);
- torn clothes and exposed ribs;
- blood, rot and bruises painted as vertex colours, shown by the `Aronex/ZombieVC` shader.

Re-run it with the same command style as the guns, output to `Assets/AronexAR/Resources/Zombies`.

## Project layout

```
Assets/AronexAR/Scripts/
  GameBootstrap.cs   creates all systems
  ARRig.cs           AR camera, floor scanning, PC test mode, camera shake
  GameManager.cs     modes, waves, score, combo, XP, game over
  Weapons.cs         gun stats, prices, coin wallet (Economy)
  PlayerWeapon.cs    first-person gun + hands, sway/lean, ADS, recoil, reload/pump/bolt animations
  Grenade.cs         throw arc preview, bouncing grenade, explosion damage
  Coin.cs            coin drops and pickup
  NetTransport.cs    UDP socket, packet format, broadcast discovery
  NetGame.cs         multiplayer lobby, shared start point, match rules (host-authoritative)
  RemotePlayer.cs    other players' hitboxes, outline and name tag
  PlayerHealth.cs    damage, regeneration, vibration
  Enemy.cs           shared enemy logic (HP, hit flash, damage numbers)
  Zombie.cs          procedural zombie body, animation, AI, death physics
  Drone.cs           procedural drone, flight AI, charge-and-fire, crash
  Projectile.cs      drone plasma orbs
  Progression.cs     XP, levels, gun skins, best scores
  UIManager.cs       menu, scan screen, HUD, game over (landscape)
  UIControls.cs      on-screen combat buttons + layout editor
  UIArmory.cs        guns and skins shop with 3D preview
  UILobby.cs         multiplayer lobby, start-point setup, results
  VFX.cs, Sfx.cs     particle effects and synthesized sounds
  Core.cs            materials, primitives, small helpers
Assets/AronexAR/Editor/AronexSetup.cs   one-click project setup + Android build
Assets/AronexAR/Editor/AronexBuildHooks.cs  Wi-Fi/multicast permissions (Android), local-network text (iOS)
Assets/AronexAR/Resources/Guns/*.fbx     gun, hand and prop models
Tools/blender/make_guns.py              Blender script that generates those models
```

### Regenerating the gun models
Blender 4.5 is at `E:\Tools\blender-4.5.18-windows-x64`. Run:
`blender -b --factory-startup -P Tools/blender/make_guns.py -- "E:/AronexAR/Assets/AronexAR/Resources/Guns" "E:/AronexAR/Tools/blender/previews"`

## Roadmap

1. Phase 1: solo prototype (done)
2. **Phase 2: realistic guns, coins, grenades, landscape controls** (this build)
3. **Phase 3: multiplayer over Wi-Fi/hotspot** (this build: Free for all and Teams). Next: Zombie Infection mode, body detection
4. Phase 4: polish and launch on the Play Store and App Store
