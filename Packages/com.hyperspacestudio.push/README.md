# HyperSpace Push

Push notifications from your server, through Firebase Cloud Messaging (FCM), behind one static API: the phone's push id, topics, messages that arrive while the game is open, and the tap that opened it. For reminders scheduled on the phone, use **HyperSpace Notifications** instead (the two work together).

## Install

1. Copy `com.hyperspacestudio.push` into `Packages/` (or point to a shared copy with a `file:` path).
2. Import **FirebaseMessaging.unitypackage** from the Firebase Unity SDK (13.16 or newer; it brings Firebase App) and put your `google-services.json` (Android) / `GoogleService-Info.plist` (iOS) in `Assets/`.

The package finds `Firebase.Messaging.dll` by itself and switches on (scripting define `HYPERSPACE_FIREBASE_MESSAGING` for Android and iOS). Until then, and always in the editor, a stand-in logs what would happen, so the game runs either way. Settings: `Assets/Resources/HyperSpacePushSettings.asset` (menu **HyperSpace Studio > Push > Settings**).

## Use

```csharp
using HyperSpace.Push;

Push.IdChanged += id => myServer.SavePushId(playerId, id);   // also send Push.Id after each sign-in
Push.Received  += m => ShowToast(m.Title);                    // arrived while the game is open
Push.Opened    += m => OpenPage(m.Get("open"));               // the player tapped it (also on a cold start)
Push.Enabled = false;                                         // the player's own switch: unregisters, leaves topics
```

- `Push.Id` is a **Firebase Installation ID**. FCM moved from registration tokens to these in 2026. The server sends to it with the Admin SDK: `fid: id` (firebase-admin 14.1+), or `token`/`tokens: [id]` while Google's move is under way.
- Every phone with push on joins the topics in the settings (default `all`), for messages to everyone: `getMessaging().send({ topic: "all", ... })`.
- Callbacks always run on the main thread.

### Messages

Send a **notification** (title, body) for Android/iOS to show while the game is closed, plus **data** for the game:

```js
{ notification: { title, body },
  data: { open: "redeem", title, body },              // repeat title/body: a tap delivers data only on Android
  android: { priority: "high", notification: { channelId: "general", icon: "hs_notify_small" } } }
```

`channelId` must be a channel the game made. HyperSpace Notifications makes the one named in its settings. `icon` is a drawable: HyperSpace Notifications registers its small icon as `hs_notify_small`. A missing icon falls back to the app icon.

## Settings

| Field | Default | What it does |
|---|---|---|
| Register on start | on | Get a push id when the game starts (if the player has not switched push off) |
| Topics | `all` | Topics every phone with push on joins |
| Android default channel | empty | The channel FCM uses when a message names none (written into the manifest at build time) |
| Android default icon | empty | Drawable used when a message names none. It must exist in the build, or the build fails |

## Android notes

- **Permission:** Android 13+ needs `POST_NOTIFICATIONS`, one permission for local and push notifications. Ask with `Notifications.RequestPermission` from HyperSpace Notifications. `Push.RequestPermission` shows a prompt on iOS only.
- **Entry point:** Firebase Messaging replaces Unity's activity with its own `MessagingUnityPlayerActivity`, generated at build time on top of Activity or GameActivity (whichever Player Settings uses), so either works.
- The manifest gets `firebase_messaging_installation_id_enabled` (Installation IDs) at build time.

## Testing

- In Play mode: **HyperSpace Studio > Push > Simulate a Tapped Message**, or `Push.Simulate(new PushMessage { ... })`.
- `Push.UseBackend(myFake)` and `Push.Pump()` make it testable without Firebase.
- On a phone: Firebase console > **Messaging > New campaign > Notifications > Send test message**, and paste the id from the log (`Push.Id`).
