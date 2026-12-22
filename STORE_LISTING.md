# Tapzy: Play Store listing (draft)

Draft for GDD milestone 10. Check every claim against the live app before submitting, and have the
gift card wording checked in the legal review.

## App details

- **App name** (30 characters max): Tapzy: 8 Games, Real Rewards
- **Category**: Games > Casual
- **Tags**: Board, Casual, Puzzle, Arcade
- **Contact email**: [contact email]
- **Privacy policy URL**: https://[project-id].web.app/privacy.html (from `admin/privacy.html`)

## Short description (80 characters max)

Carrom, Pool, Ludo & 5 more games. Win diamonds, redeem gift cards. Free to play.

## Full description (4,000 characters max)

Eight games in one free app, made for quick breaks.

**Board games: play a bot or a friend on the same phone**
- Tapzy Carrom: real 3D board, slide the striker, pull back, pocket the queen.
- Tapzy Pool: 8-ball on a 3D table with spin and a guideline.
- Tapzy Ludo: four tokens each, in Quick (about four minutes: one token starts on the board, first home wins, or first two with 2 players) or Classic (bring all four home).
- Snakes & Ladders: new boards every match.

**Quick solo games**
- Block Burst: fit the blocks, clear the lines.
- Bubble Pop: aim, match three, drop the clusters.
- Blade Spin: throw blades into the spinning log, beat the boss logs.
- Juice Slash: slice 3D fruit, dodge the bombs.

**Earn as you play**
- Coins for every finished round, win or lose.
- Diamonds for wins, missions and calendar chests.
- Save diamonds for Amazon Pay and Google Play gift cards (₹10, ₹25, ₹50).
- Daily check-in calendar, a free daily spin, daily and weekly missions.

**Fair by design**
- Diamonds can't be bought. Coins buy skins only.
- Nothing is ever staked: no entry fees, no bets.
- Skins change looks only, never results.

Gift cards are for players 18 and older with a signed-in account. Every request is reviewed; codes arrive
within 3 days. See the in-app Rules for details.

## Graphics checklist

- App icon 512 × 512 (from the art pipeline: `Assets/Tapzy/Resources/Art/ui_logo.png` as the start)
- Feature graphic 1024 × 500
- 4 to 8 phone screenshots, portrait (the dev capture tool makes them:
  `Builds/Windows/Tapzy.exe -tapzyShots <folder>`, or better, from a phone)

## Data safety form (from what the code collects)

| Data type | Collected | Shared | Purpose | Optional |
|---|---|---|---|---|
| Phone number | Yes, if the player signs in with it | No | Account management, fraud prevention | Yes |
| Email address | Yes, if the player signs in with Google | No | Account management, fraud prevention | Yes |
| User IDs (account ID) | Yes | No | App functionality, account management | No |
| Purchase history | Yes (coin packs) | No | App functionality | Yes |
| App interactions (game activity) | Yes | No | App functionality, fraud prevention | No |
| Device or other IDs (advertising ID) | Yes, by AdMob | Yes, with Google (ads) | Advertising | No |
| Device or other IDs (push ID, Firebase Installation ID) | Yes, when notifications are on | No | App functionality (notifications) | Yes |

- Data is encrypted in transit: yes.
- Players can request deletion: yes, in the app (Profile > Delete my data).

## Before submitting

- **Real-money rewards.** Gift cards for play may need Play's policy on real-money gambling, games and
  contests to be checked. Tapzy has no stakes and no purchase path to diamonds (GDD ground rules), which is
  the point to make in the review notes.
- **Ads declaration**: "Contains ads" = yes.
- **Content rating questionnaire**: no violence beyond cartoon fruit and blades; no gambling (no stakes);
  "users can redeem digital rewards": answer honestly.
- **Target audience**: 18+ for redemption; set the target age groups accordingly (not "children").
- Switch ads to live ids (HyperSpace Studio > Ads > Settings: paste the AdMob ids, untick Use Test Ads; see `Packages/com.hyperspacestudio.ads/README.md`) and set `ALLOW_TEST_PURCHASES=false` for release.
