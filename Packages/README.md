# HyperSpace Studio modules

These are reusable Unity packages. Each one is a self-contained folder that works in any project with no code setup. Tapzy uses them from here.

| Package | Namespace | What it does | Guide |
|---|---|---|---|
| `com.hyperspacestudio.ads` | `HyperSpace.Ads` | AdMob rewarded / interstitial / banner, plus an editor placeholder; installs the AdMob SDK itself | [README](com.hyperspacestudio.ads/README.md) |
| `com.hyperspacestudio.notifications` | `HyperSpace.Notifications` | Local reminders: plan when the game leaves, quiet hours, daily cap, player switch, tap-to-open data | [README](com.hyperspacestudio.notifications/README.md) |
| `com.hyperspacestudio.push` | `HyperSpace.Push` | Server pushes through Firebase Cloud Messaging: push id, topics, received/tapped messages; switches on when the Firebase SDK is imported | [README](com.hyperspacestudio.push/README.md) |
| `com.hyperspacestudio.iap` | `HyperSpace.IAP` | Unity IAP 5 purchases: products, prices, ownership, restore, optional server check | [README](com.hyperspacestudio.iap/README.md) |

## Using a module in another project

1. Copy the package folder (e.g. `com.hyperspacestudio.ads`) into that project's `Packages/` folder.
2. Open the project. The module makes its settings asset in `Assets/Resources/` and installs anything it needs.
3. Call its static API (`Ads.ShowRewarded(...)`, `Store.Buy(...)`). See each README for details.

To share one copy across several projects instead, use a `file:` path or a git URL in `Packages/manifest.json`, as each README shows.

## Rules for new modules

- Put each one in its own package folder: `Packages/com.hyperspacestudio.<name>/` with `package.json`, `README.md`, `Runtime/` and `Editor/`.
- The namespace is `HyperSpace.<Name>`. The runtime asmdef has `autoReferenced: true`, so plain scripts can use it without an asmdef.
- **No references to game code** (no `Tapzy.*`). The game adapts to the module, never the other way round.
- **No setup:** it should work with defaults (test ids, placeholders) the moment it is imported. Settings live in a ScriptableObject at `Assets/Resources/HyperSpace<Name>Settings.asset`, which the module's editor script makes. Offer a public static `Setup()` for CI.
- Tests: Tapzy covers the modules in `Assets/Tapzy/Tests/Editor/PackageTests.cs`.
