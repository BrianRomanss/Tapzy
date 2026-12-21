# Tapzy online setup (Firebase, Android)

Takes about an hour the first time. Until step 7, the game keeps running on the offline
backend, so nothing breaks while you work through this.

## What is where

| Path | What it is |
|---|---|
| `functions/` | The server: one Cloud Function (`api`) holding the coin rules, plus a weekly prize job |
| `functions/src/rules.ts` | The GDD v2 economy (coins, diamonds, Embers, per-game diamond limits, calendar, spin, missions, skins, score checks); a port of `LocalBackend.cs` |
| `functions/src/purchases.ts` | Coin packs: the Play purchase check and refunds |
| `functions/src/push.ts` | Push notifications: which phones, which messages, the "come back" nudge |
| `functions/src/catalogue.json`, `skins.json` | Games and skins, exported from Unity (Tapzy > Online > Export Catalogue For Server) |
| `functions/src/catalogue.json` | The server's copy of the games list. Re-export with **Tapzy > Online > Export Catalogue For Server** after changing games |
| `firestore.rules` | Locks the database so only the server can touch it |
| `admin/index.html` | Page for approving or rejecting gift card requests |
| `Assets/Tapzy/Online/` | The Unity side: `FirebaseBackend`, Google sign-in. Only compiled when `TAPZY_FIREBASE` is on |

## 1. Create the Firebase project

1. Go to https://console.firebase.google.com and click **Create project**.
2. Upgrade it to the **Blaze** plan (bottom-left, *Upgrade*). Cloud Functions and phone SMS require Blaze.
3. In Google Cloud Billing, set a **budget alert** (for example ₹1,000 a month). It sends you an email; it does not stop billing.

## 2. Database

**Build > Firestore Database > Create database**
- Location: **asia-south1 (Mumbai)**. This cannot be changed later.
- Start in **production mode**. The rules file you deploy in step 8 keeps it locked.

## 3. Sign-in methods

**Build > Authentication > Get started > Sign-in method**, then turn on:
- **Anonymous** (guests)
- **Google**: choose a support email
- **Phone**

Then go to **Authentication > Settings > SMS region policy**, choose **Allow**, and select only **India**.
This blocks bots from running up SMS bills to foreign numbers.

## 4. Add the Android app

1. **Project settings > Your apps > Add app > Android**.
2. Package name: the one in Unity under **Player Settings > Android > Identification** (for example `com.hyperspacestudio.tapzy`).
3. Add the **SHA-1 and SHA-256** fingerprints. Without them, Google and phone sign-in fail on Android.
   - Debug builds (Unity's debug keystore):
     ```
     keytool -list -v -keystore "%USERPROFILE%\.android\debug.keystore" -alias androiddebugkey -storepass android
     ```
   - Your release keystore:
     ```
     keytool -list -v -keystore path\to\your.keystore -alias youralias
     ```
   - When you publish on Google Play, also add the **App signing key** SHA-1 and SHA-256 from
     Play Console > *Test and release > App integrity*.
4. Download **google-services.json** and put it in `Assets/` (as `Assets/google-services.json`).
   If you add fingerprints or sign-in methods later, download it again.

## 5. Install the Firebase Unity SDK

1. Download the Firebase Unity SDK from https://firebase.google.com/download/unity
2. Import `FirebaseAuth.unitypackage` and `FirebaseMessaging.unitypackage` (Assets > Import Package > Custom Package).
   They bring Firebase App with them. You don't need Firestore or Functions packages: the game talks to the server over HTTPS.
   Messaging is for push notifications (section 8d). The HyperSpace Push package notices it and switches itself on.
3. Run **Assets > External Dependency Manager > Android Resolver > Force Resolve**.
   This also adds the Google sign-in libraries listed in `Assets/Tapzy/Online/Editor/TapzyOnlineDependencies.xml`.

## 6. Android player settings

- **Minimum API Level**: 24 or higher (Firebase Unity SDK 14). **Target API Level**: the highest installed.
- If you turn on **Minify** (Publishing Settings), add `Assets/Plugins/Android/proguard-user.txt` with:
  ```
  -keep class androidx.credentials.** { *; }
  -keep class com.google.android.libraries.identity.googleid.** { *; }
  -keep class com.google.firebase.** { *; }
  ```

## 7. Turn the server on in Unity

**Tapzy > Online > Use Firebase Server**. To go back offline: **Tapzy > Online > Use Offline Backend**.

In the editor's Play mode the game also uses the server, signed in as a guest. Google and phone
sign-in work only on a real Android phone. The smoke tests need the offline backend: set
`OnlineConfig.UseServerInEditor = false` in `Assets/Tapzy/Online/OnlineConfig.cs` before running them.

## 8. Deploy the server

1. Install Node.js 22 LTS from https://nodejs.org
2. In a terminal, from the project folder:
   ```
   npm install -g firebase-tools
   firebase login
   firebase use --add          (pick your project, alias "default")
   cd functions
   npm install
   npm test                    (runs the economy tests)
   cd ..
   firebase deploy
   ```
3. The first deploy asks for **ADMIN_EMAILS**: enter the Google account(s) allowed to review
   redemptions, comma separated. To change them later, edit `functions/.env.<project-id>` and deploy again.
4. `firebase deploy` uploads the function, the database rules and indexes, and the admin page.
   The indexes take a few minutes to build after the first deploy.

## 8b. Coin packs (Google Play billing)

The app sells four consumable coin packs. The server checks every purchase with Google before paying
coins, and a scheduled function (`refundSweep`, every 6 hours) takes the coins of refunded packs back.

1. **Play Console > Monetize > Products > In-app products**: create four products, all managed
   (consumable), with exactly these ids, then activate them:

   | Product id | Coins | Starting price |
   |---|---|---|
   | `tapzy.coins.small` | 1,500 | ₹19 |
   | `tapzy.coins.medium` | 4,500 | ₹49 |
   | `tapzy.coins.large` | 10,000 | ₹99 |
   | `tapzy.coins.mega` | 22,000 | ₹199 |

   The ids are in `Economy.CoinPacks` (Unity) and `functions/src/purchases.ts`; keep all three in step.
   The shop shows Google's local price once the store answers.
2. **Play Console > Setup > API access**: link the Google Cloud project of your Firebase project.
   Then under **Users and permissions**, invite the functions' service account
   (`<project-id>@appspot.gserviceaccount.com`, or the compute default account shown in Google Cloud)
   with **View financial data** and **Manage orders and subscriptions**.
3. In Google Cloud, enable the **Google Play Android Developer API** for the project.
4. The next `firebase deploy` asks for two more values:
   - **ANDROID_PACKAGE**: the app's package name, as in the Play Console.
   - **ALLOW_TEST_PURCHASES**: `true` during the closed test, so license testers' purchases count;
     `false` for release.
5. Test with a license tester account (Play Console > Setup > License testing) on the closed-test track.

## 8c. Online matches (Quick Match, Private Room)

Nothing to switch on: the same `api` function serves online play once deployed. How it works:

- **Quick Match** puts the player in `queues/{gameId}` and pairs them with whoever is waiting there. After
  20 seconds without an opponent the app offers "Play a bot instead" (never a bot posing as a player).
- **Private Room** makes a 6-digit code (`rooms/{code}`, valid 15 minutes) that a friend types in.
- **The match** (`matches/{id}`) holds the seats, a shared seed and the move log. Each phone posts its moves
  and applies the log in order, so both play the same match. Dice are rolled by the server. In Carrom and
  Pool the shooter's phone uploads where every piece stopped, and the other phone snaps to it.
- **Disconnects**: a phone that has not checked in for 30 seconds gets a stand-in bot, played by the other
  phone under the absent player's seat. On return the hub offers "Rejoin", and the app replays the log.
- **Results** pay diamonds only when both players report the same winner (or the other player left);
  a win reported first is paid with a notice when the other result confirms it. `matchCleanup` deletes
  matches after a day.
- Online play needs a signed-in account (Google or phone), as the GDD asks.

**Cost**: during a match each phone calls the server about once a second (polling). That is fine for the
closed test; for launch, consider moving the move log to Realtime Database listeners (the GDD's
recommendation) so phones are pushed new moves instead of asking.

## 8d. Push notifications

What the server sends (`functions/src/push.ts`):

| When | To | Tapping opens |
|---|---|---|
| A friend types your Private Room code | the host, who may have gone to WhatsApp to send it | the match |
| Your opponent moves while you have been away 12+ seconds (once per match) | the player who left | the match |
| A gift card request is approved or rejected | the player | Redeem |
| Weekly leaderboard prize paid | each winner | Home |
| You send a message from the admin page (*Message all players*) | everyone with notifications on (topic `all`) | Home |

Local reminders (daily coins, streak, come back) are scheduled on the phone and need no server.

Setup:
1. Firebase console > **Project settings > Cloud Messaging**: check that the *Firebase Cloud Messaging API (V1)* is **Enabled**.
   The server sends with the functions' own service account, so there is no key to copy.
2. `FirebaseMessaging.unitypackage` imported (step 5). It works with Unity 6's GameActivity entry point (it builds its own activity on top of it).
3. Deploy (step 8). Phones send their push id (`setPushId`) after sign-in, and the server keeps up to 5 per player in `push/{uid}`.
4. Test: run on a phone, find `Push id` in logcat (or Firebase console > **Messaging > New campaign > Send test message**,
   then paste the id). Then create a Private Room, leave the app, and join it from a second phone.

Players switch everything off in **Profile > Notifications**. Android 13+ asks for permission the first time (Tapzy asks after
the first daily check-in). The admin broadcast reaches only phones that have opened the game since installing, with notifications on.
Keep broadcasts rare (a few a month): players who get too many turn them off or uninstall.

Before release, set an Android small icon (white shape on transparent) in `Assets/Resources/HyperSpaceNotificationsSettings.asset`,
or notifications show a plain white square.

## 9. Test on a phone

1. Build and run on an Android phone. Playing a round should show coins, and the player
   appears in Firestore under `players/`.
2. **Profile > Sign in with Google or phone**: try both.
   - For phone testing without paying for SMS, add a test number under **Authentication > Sign-in method > Phone > Phone numbers for testing** (for example +91 9999999999 with code 123456).
3. Redemption needs an account that is 14 days old. To test sooner, in the Firestore console
   change that player's `createdDay` to an older date (for example `2026-01-01`).

## 10. Reviewing gift card requests

Open `https://<your-project-id>.web.app` and sign in with an admin Google account.
- **Approve**: buy the gift card, paste its code, and click Approve. The player sees the code under Redeem.
- **Reject**: the coins go back to the player, along with the reason you give.

Coins are taken from the player's balance when they make the request, so they can't spend the
same coins twice.

## How the safety rules work

- The app never writes coins. Every change goes through the `api` function, and `firestore.rules` blocks all direct access.
- Coin packs pay only after the server has checked the purchase token with Google, once per purchase
  (keyed by the token). The app consumes the purchase only after the server says yes; if anything fails
  in between, Google hands the purchase back on the next launch. Refunds take the coins back.
- Each round needs a seed from the server, can be submitted only once, cannot claim to last
  longer than the time that really passed, and its score must fit the game's limits.
- Days roll over at midnight India time on the server's clock, so changing the phone's date does nothing.
- If someone signs in with a Google account or number that already has a Tapzy account (for
  example after reinstalling), the game switches to that account and the guest progress on the
  phone is dropped. Coins from different accounts are never merged.

## Later improvements

- **App Check (Play Integrity)**: makes the server reject requests that don't come from your real app. Add it before launch.
- **Gift card API**: replace pasting codes by hand with a provider's API (for example Xoxoday/Plum or Amazon Incentives).
