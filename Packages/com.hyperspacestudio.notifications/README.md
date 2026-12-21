# HyperSpace Notifications

Local reminder notifications ("your reward is ready", "come back") behind one static API. Unity Mobile Notifications on Android and iOS, a log in the editor. Push notifications from a server are not part of this package.

## Install

Copy `com.hyperspacestudio.notifications` into the project's `Packages/` folder, or share one copy:

```json
"com.hyperspacestudio.notifications": "file:../../Shared/com.hyperspacestudio.notifications"
```

Unity Mobile Notifications (`com.unity.mobile.notifications` 2.5.0) comes in as a dependency. On first load the package makes `Assets/Resources/HyperSpaceNotificationsSettings.asset` (menu: **HyperSpace Studio > Notifications > Settings**). Nothing else to set up.

## Use

The usual pattern: plan reminders each time the game goes to the background. They are cancelled when it comes back, so nothing fires while the player is playing.

```csharp
using HyperSpace.Notifications;

Notifications.Planning += plan =>
{
    if (!claimedToday)
        plan.Add("daily", "Your reward is ready", "Tap to collect today's coins", plan.At(0, 19), data: "daily", priority: 2);
    plan.Add("comeback", "We miss you", "New levels are waiting", TimeSpan.FromDays(3));
};

// Ask at a good moment (after the first reward), not on first launch. Explain why in your own popup first.
if (Notifications.Permission == NotificationPermission.NotAsked && !Notifications.PermissionAsked)
    Notifications.RequestPermission(granted => { });

// The player tapped a notification to open the game
Notifications.Opened += data => { if (data == "daily") ShowDailyReward(); };
// (or read Notifications.OpenedWith once your first screen is up)
```

The plan is cleaned up before anything is scheduled:
- **Quiet hours** (default 22:00 to 09:00): a reminder inside them moves to the end.
- **Spacing** (default 2 hours) and **a daily cap** (default 2): higher `priority` wins, then the earlier time.
- Times in the past are dropped. Reusing a key replaces the earlier item.

### One-off notifications

Kept until they fire or are cancelled, even across launches:

```csharp
Notifications.Schedule("chest", "Your chest is open", "Come and collect it", TimeSpan.FromHours(4));
Notifications.Cancel("chest");
```

### Player switch

`Notifications.Enabled` is saved on the device (default on). Turning it off cancels everything. For a settings toggle:

```csharp
if (Notifications.Permission == NotificationPermission.Denied) Notifications.OpenSystemSettings();
```

## Settings

| Field | Default | What it does |
|---|---|---|
| Channel id / name / description | reminders / Reminders | The Android notification channel the player sees in app settings |
| Android small icon | none | White shape on transparent. Without one Android draws the app icon as a white silhouette, often a plain square. Set one before release. |
| Android large icon | none | Optional picture beside the text |
| Quiet from / to hour | 22 / 9 | No notification in these hours |
| Min minutes between | 120 | Planned reminders closer than this are dropped |
| Max per day | 2 | Planned reminders per calendar day |
| Clear when opened | on | Cancel planned reminders and clear the ones on screen when the game comes back |
| Ask permission on start | off | Ask at launch (Android 13+, iOS). Better: ask yourself at a good moment |

Before each Android/iOS build the package copies the icons into Unity Mobile Notifications' settings (**Project Settings > Mobile Notifications**) and turns off its iOS ask-on-launch unless "Ask permission on start" is on.

## Testing

- In the editor everything goes to `LogBackend`, which logs each notification. In Play mode, **HyperSpace Studio > Notifications > Plan Now (log)** shows what would be scheduled.
- `Notifications.UseBackend(new LogBackend())` and `Notifications.Clock = () => someTime` make planning testable; `Notifications.PlanNow()` returns the final list.
- On a phone: open the game, then leave it. The plan is scheduled at that moment.

## Notes

- Android 13+ needs the `POST_NOTIFICATIONS` permission. Unity Mobile Notifications adds it to the manifest, and `RequestPermission` shows the prompt. Below Android 13, permission is always granted.
- Android delivery is inexact (Doze can delay a reminder by some minutes). That is fine for reminders, and needs no exact-alarm permission.
- Keys map to stable ids (`Notifications.IdFor`), so a reminder can be replaced or cancelled after the app restarts.
