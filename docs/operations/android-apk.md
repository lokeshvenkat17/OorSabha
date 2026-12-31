# Building and verifying the Android APK

## Connected preview APK

The Android app has the same screens as the web app: real villages, sign-in, Daily Needs, and the seller and delivery portals. On Android the session refresh key is kept in Expo SecureStore and the access key only in memory (ADR 0008).

For the hosted preview, use `api_base_url=https://<service>.onrender.com` (see [hosted preview](hosted-preview.md)); the steps below are for testing against your own computer.

1. **Run the API where the phone can reach it.** On your computer, on the same Wi-Fi as the phone: `pnpm demo -- --lan`. Find the computer's address with `ipconfig getifaddr en0` (for example `192.168.1.6`). Do this only on a trusted home network.
2. **Build the APK in GitHub Actions** (free for this public repository): Actions → *Android preview APK (manual)* → *Run workflow*, with `api_base_url` = `http://<computer-ip>:5080`. Or from a terminal: `gh workflow run android-apk.yml -f api_base_url=http://192.168.1.6:5080`.
3. **Install it.** Download the `oorsabha-preview-apk` artifact (kept 3 days), copy the `.apk` to the phone and open it. Android asks you to allow installs from that source.
4. If the computer's address changes, build again with the new address. An `http://` address allows cleartext traffic in that build only; an `https://` API never does.

The earlier LAN preview was debug-signed; hosted builds require private signing. It is not an app-store build.


**Status (2026-12-15): the connected preview APK builds in GitHub Actions** (run 49488521480, 96 MB, debug-signed). Its bundle contains the configured API address, the SecureStore session code and the Daily Needs screens, and no fictional villages. **Installing and using it on a phone has not been verified yet.**

**Current Android ID (31 December 2026):** `io.github.lokeshvenkat17.oorsabha` is a fresh install, not an update to `.villora`. Offline prebuild verified the new applicationId and namespace; no new APK, install or device results. See the [identity decision and exact validation](rebranding-inventory.md#android-only-identity-decision--31-december-2026).

## Release signing

Every APK must be signed with the **same private key**, or Android refuses to install it over the previous one. OorSabha's key lives only on your Mac (and a backup) and in GitHub Actions secrets; it is never committed. The app config plugin `apps/mobile/plugins/withReleaseSigning.js` makes Gradle read it from environment variables, and the workflow fails if the secrets are missing (unless you tick `allow_debug_signing` for a throwaway build).

One-time setup on your Mac. `keytool` comes with a JDK: either Android Studio's bundled one (`"/Applications/Android Studio.app/Contents/jbr/bin/keytool"`) or `brew install --cask temurin@17`.

```sh
mkdir -p ~/oorsabha-keys && cd ~/oorsabha-keys
keytool -genkeypair -v -keystore oorsabha-release.jks -alias oorsabha -keyalg RSA -keysize 4096 -validity 10000 \
  -dname "CN=OorSabha preview, O=OorSabha, C=IN"          # you are asked for a keystore and key password
base64 -i oorsabha-release.jks -o oorsabha-release.jks.b64
gh secret set ANDROID_RELEASE_KEYSTORE_BASE64 -R lokeshvenkat17/OorSabha < oorsabha-release.jks.b64
gh secret set ANDROID_RELEASE_STORE_PASSWORD -R lokeshvenkat17/OorSabha   # prompts; type the keystore password
gh secret set ANDROID_RELEASE_KEY_PASSWORD   -R lokeshvenkat17/OorSabha   # prompts; type the key password
gh secret set ANDROID_RELEASE_KEY_ALIAS      -R lokeshvenkat17/OorSabha --body oorsabha
rm oorsabha-release.jks.b64
```

Back up `oorsabha-release.jks` and both passwords somewhere safe outside the repository (for example a password manager). If the key is lost, every phone must uninstall the previous app before installing a build signed with a new key.

Each workflow run sets `versionCode` to the run number, so a newer APK can update an install with the same applicationId and signer, and prints the signing certificate's SHA-256: it must be the same in every build.

## Install on your phone

1. Actions → *Android preview APK (manual)* → the successful run → download `oorsabha-preview-apk` (kept 3 days) and unzip it.
2. Copy `app-release.apk` to the phone (USB, Google Drive or email to yourself) and open it. Allow "Install unknown apps" for the app you opened it with when Android asks.
3. If the former Villora package is present, leave it installed. Launch OorSabha by its icon and sign in anew; its private storage is separate.
4. Open OorSabha, choose a mandal and village, then *More → Sign in* with your preview number and code.
5. Record the evidence separately, as the [cross-platform rules](../../.kiro/steering/cross-platform.md) require: built (run ID, versionCode, certificate SHA-256), installed (phone model, Android version), and tested on the device (which flows, against which URL).

## Historical verification (former Villora package only)

| Item | State |
|---|---|
| App identifier `io.github.lokeshvenkat17.villora`, name `Villora`, version `0.1.0`, versionCode 1 | **Verified** in the generated Android project |
| Adaptive launcher icon (cream "V" and orange sun on `#176B45`) and splash (`#F7FBF4` with the logo) | **Verified** present in the generated project; not yet seen on a device |
| Release manifest requests only `INTERNET` (overlay, storage, vibrate and biometric permissions are removed) | **Verified** in the built APK |
| Release build is signed with the debug keystore (installable by sideloading, not store-ready) | **Verified** in generated `build.gradle` |
| `expo prebuild --platform android` | **Verified** (no SDK needed) |
| `./gradlew assembleRelease`, producing an `.apk` | **Verified in GitHub Actions**; not run on this Mac (no JDK or Android SDK) |
| Install and launch on an emulator or phone | **Not run** |
| EAS cloud build | **Not run** (needs a free Expo account) |
| GitHub Actions workflow | **Verified**: builds and uploads the APK |

## Two different things

| | Expo development build | Standalone (release) APK |
|---|---|---|
| Contains | App plus the development launcher (`expo-dev-client`) | App with the JavaScript bundle embedded |
| Needs Metro running | Yes. It loads JS from your machine | No. It runs by itself |
| Purpose | Day-to-day development, native-module testing | What named testers install |
| Built by | `pnpm --filter @villora/mobile android` or EAS `development` profile | `apk:prebuild` + `apk:build`, or EAS `preview` profile |

Testers need the **standalone** APK. A development build on a tester's phone shows a launcher and cannot
start without your Metro server.

The standalone APK contains the same app as the web build and talks to the API address it was built with.

## Path A (default, no account, ₹0): local Gradle build

Install the prerequisites with the Homebrew commands in [local-setup.md](local-setup.md) section 1:

```sh
brew install --cask zulu@17
brew install --cask android-studio
```

Open Android Studio once and finish the setup wizard. Then in Settings, Languages & Frameworks, Android SDK,
install: **Android SDK Platform 36**, **SDK Build-Tools** (any current), **Android SDK Platform-Tools**,
**Android SDK Command-line Tools**, and, for an emulator, **Android Emulator** plus an `arm64-v8a` system image.
Add the environment variables from local-setup.md to `~/.zshrc`, open a new terminal, and check:

```sh
java -version            # 17.x
echo $ANDROID_HOME       # ~/Library/Android/sdk
adb version
yes | $ANDROID_HOME/cmdline-tools/latest/bin/sdkmanager --licenses
```

Build (from the repository root; the first Gradle run downloads a lot and can take 10 to 20 minutes):

```sh
pnpm install --frozen-lockfile
pnpm --filter @villora/mobile run apk:prebuild   # generates apps/mobile/android (git-ignored, safe to delete)
pnpm --filter @villora/mobile run apk:build      # Gradle assembleRelease
```

Output: `apps/mobile/android/app/build/outputs/apk/release/app-release.apk`

`apk:prebuild` regenerates the native project from `app.config.ts` every time (`--clean`). Never hand-edit
`apps/mobile/android`; change `app.config.ts` instead.

### Signing for updates

Use the private key and incrementing versionCode described in [Release signing](#release-signing); do not distribute a debug-signed test build as a hosted release.

## Install on a physical Android phone

You need the `.apk` file on the phone. Pick one:

**A. USB cable (developer machine).**
1. On the phone: Settings, About phone, tap *Build number* seven times; then Settings, System, Developer
   options, enable *USB debugging*.
2. Connect the cable and accept the "Allow USB debugging" prompt on the phone.
3. On the Mac:
   ```sh
   adb devices                                   # the phone should be listed as "device"
   adb install -r apps/mobile/android/app/build/outputs/apk/release/app-release.apk
   ```

**B. Send the file (testers).** Share the APK over a private channel (for example a private cloud-drive link
or USB to a named tester). On the phone, open the file. Android asks you to allow *install unknown
apps* for the app you opened it from; allow it for that one app. Google Play Protect may warn about an app it
does not recognize; choose *Install anyway* for this build only if you trust the person who sent it.
Afterwards, turn *install unknown apps* back off.

Updating: installing a newer APK with the same identifier and the same signing key replaces the old one. A
higher `versionCode` in `app.config.ts` is required for the phone to accept it as an update.

## Emulator

```sh
$ANDROID_HOME/emulator/emulator -list-avds        # create one first in Android Studio, Device Manager
$ANDROID_HOME/emulator/emulator -avd <name> &
adb install -r apps/mobile/android/app/build/outputs/apk/release/app-release.apk
```

## Path B (needs a free Expo account): EAS Build

```sh
pnpm dlx eas-cli@27 login
pnpm --filter @villora/mobile exec eas build --platform android --profile preview
```

The `preview` profile in `apps/mobile/eas.json` builds an `.apk` (not an app bundle) for internal
distribution. Free-plan builds are low priority and quota-limited; Expo's plan documentation says builds
wait for the next quota window instead of billing (re-check at use time). Do not add a payment method.
EAS runs the build in the cloud, so you do not need a local JDK or Android SDK. The `development` profile builds
a development client, which is **not** what testers should install.

## Path C (no local Android SDK): GitHub Actions

Run the **Android preview APK (manual)** workflow from the Actions tab after the repository is pushed. It
uploads the APK as an artifact kept for 3 days and uses the standard public runner. The private-key hosted build still needs owner setup.

## Verify

The APK counts as verified only when **all** of these hold:

1. `adb install` prints `Success`.
2. The app launches with **no** Metro server running, shows the Welcome screen with the OorSabha text branding and the
   Preview label, and does not show a development launcher.
3. You can pick a village, see the Home screen, switch to Telugu, and follow a synthetic Daily Needs order.
4. `adb shell dumpsys package io.github.lokeshvenkat17.oorsabha | grep -E "versionName|versionCode"` shows
   the expected version name and workflow run number.
5. `adb shell dumpsys package io.github.lokeshvenkat17.oorsabha | grep "permission"` lists no
   `SYSTEM_ALERT_WINDOW`, storage or vibrate permission as granted.
6. The result is recorded below.

## Verification record

| Date | Path | Device / emulator | Android | Result | Notes |
|---|---|---|---|---|---|
| (none yet) | | | | | |

## Troubleshooting

- `Unable to locate a Java Runtime` or wrong Java: install `zulu@17` and export `JAVA_HOME` as in local-setup.
- `SDK location not found`: export `ANDROID_HOME`, or create `apps/mobile/android/local.properties` with `sdk.dir=...`.
- Gradle cannot resolve a JS package: run `pnpm why react-native` and confirm a single version.
- Version mismatch warnings: `pnpm --filter @villora/mobile exec expo install --check`.
- `INSTALL_FAILED_UPDATE_INCOMPATIBLE`: an app with this identifier but a different signing key is installed.
  Stop and verify the package and certificate. Do not remove an install or erase its data without the device owner’s approval.
- `INSTALL_FAILED_VERSION_DOWNGRADE`: raise `versionCode` in `app.config.ts`.

## Limits of the preview build

Android only. iOS is simulator-only (no device or App Store distribution at ₹0). No auto-update (EAS Update is
not configured), no Play Store, no push (no push credentials), no Telugu human review yet.
