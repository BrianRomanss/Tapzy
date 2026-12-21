# Look pass: make 4 games feel like the reference videos (similar, not copies)

Source: user's videos in `Downloads/Vids` (+ 4 "Mechanics & Feedback Specification" PDFs there).
Frames: this folder (`bp_*`, `bs_*`, `carrom_*`, `pool_*`, contact sheets `sheet_*.png`).
Note: some timestamps miss the named event (e.g. `pool_*` frames are mostly idle table; the
"You are Stripes!" banner is in `pool_foul_ball_in_hand.png`, carrom "YOU WIN" is in `carrom_foul.png`).
Rule: take layout, palette mood and feedback ideas; own colours, names, icons and art. No logos/brands.

## Gap per game (reference vs Tapzy today, 21 Dec 2026)

### Block Fit (Block Burst)
- Ref: mid-blue background, crown + best score top-left, big white score centred, dark-navy 8x8 board,
  glossy bevelled blocks in 7 saturated colours, small tray pieces.
- Feedback: ghost preview + glowing rows about to clear, clear blocks recolour to the placed piece,
  particles + floating score (+17/+85/+407), thumbs-up tiles on multi-clear, combo glow behind the score
  ("Combo 4", "Good!", "Fantastic!"), "Legendary Comeback" banner on a crowded-board save,
  Game Over overlay with countdown ring over a green Revive (rewarded ad) button.
- Tapzy: flat dark purple, flat pastel blocks, small score, no crown.

### Bubble Pop
- Ref: warm sand background with faint sun pattern, glossy bubbles in 5 colours, grey stone bubbles
  on the side edges (only fall), star-meter score bar on top, shots-left pill left of the shooter,
  next bubble + swap arrows, 3-slot booster tray (bomb / rainbow / fireball, count badge or FREE).
- Feedback: colour-matched dotted aim + orange arrow + white landing ring, wall bounce,
  floating 20/300 popups, "Great!" / "COMBO n", "PERFECT CLEAR!" ribbon + big star,
  leftover shots fire up for +300 each ("Tap to skip"), level card with 3 stars + score.
- Tapzy: dark purple, flat 3-colour bubbles, ceiling drop, one "Bonus" button.

### Carrom
- Ref: deep-blue spotlight background, board seen straight from above, orange corner brackets,
  both players on top (avatar, coin counter, queen icon), coin pot centre-top,
  striker slider bar at the bottom, round chat/menu buttons.
- Feedback: aim ring + power arrow yellow->orange->red + white dotted line, green glow on active
  avatar, golden ring on pocket, "COMBO SHOT!" banner, dark "Foul" banner (coin back to centre),
  "YOU WIN" banner + confetti.
- Tapzy: tilted 3D board, light plywood, player cards under the board, no slider.

### Pool
- Ref (landscape): dark navy, blue felt, red-mahogany rails, top bar with both avatars and
  7-ball trackers, ball-return rail at the side, power slider left, spin ball top-right.
- Feedback: white guideline + hollow target circle + deflection lines, "You are Stripes!" banner,
  "X potted the cue ball" foul + ball in hand, "You Win!" banner + award toast, "It's your turn" toast.
- Tapzy: portrait, green felt, slight tilt, sliders on both sides, players at the bottom.
  Keep portrait (whole app is portrait); borrow colours, top HUD, trackers, return rail, banners.

## Steps (one per task)
1. DONE 21 Dec: Shared feedback kit in GameKit (`GameKit/MiniGameFeedback.cs`: Banner(text, BannerKind
   Combo/Info/Foul/Win/Lose/Gold, sub, y, hold), Praise(level,pos), Confetti(), Toast(); Haptics Tick/Double/Buzz/
   Celebrate/Ramp; revive = countdown ring + green Revive; DevCapture saves fx_1..fx_6 shots). Was: sliding banner ribbon (combo / foul / win / info), floating score
   popup, combo callout, tiered haptics, countdown-ring revive overlay. Used by every step below.
2. DONE 21 Dec: Block Fit restyle + feedback (blue bg 3A5DB8, navy board, UI/Shapes.cs bevel/crown/star/ball sprites,
   CrownBest HUD option in MiniGameBase, rainbow line glow, recolour-on-clear, stars on multi-clear, Praise, combo diamond,
   Legendary Comeback (>=40 blocks + 2 lines, 15 s gap), Perfect Clear banner, revive clears 3 fullest rows; test added).
3. DONE 21 Dec: Bubble Pop restyle + mechanics: sand bg, glossy balls (untinted white highlight children: tint can only
   darken), stones on edges from level 3 (never row 0), shot limit ceil(1.5 par)+6 replaces ceiling in Levels (revive +5),
   boosters Bomb/Rainbow/FireBall (1 each; every 3rd combo step earns a FREE one; 2nd bomb = hazard Mega Bomb), star bar
   marks (plain clear / +100 per spare shot), PERFECT CLEAR -> bonus launch 100/shot (server cap 2500+200/s) -> level card.
   Endless keeps a new row every 6 shots. Lightning special removed. Tests: Tests/BubblePopTests.cs.
4. DONE 21 Dec: Carrom restyle: camera 89.5 deg at distance 30 (near-flat), lit spotlight floor quad (radial texture),
   players at top (green glow + timer ring, pocketed count, queen badge with crown), striker slider (ScreenSign follows
   camera yaw), power arrow yellow>orange>red, banners COMBO SHOT / Foul (+coin back) / Queen covered / YOU WIN.
   User 21 Dec: do NOT show the coin pot/stake ("coins part").
5. DONE 21 Dec: Pool restyle: navy room (ModelSet.Spotlight, shared with Carrom), players at top with green glow/timer
   ring + 7 ball slots (group balls, potted greyed, 8 when on it), potted-ball rail under the table, controls dim on the
   opponent's turn, deflection line always shown, banners (You are Stripes!, "X potted the cue ball" + Ball in hand,
   COMBO, Clean break, You Win + "Award earned" toast), "It's your turn" toast. Default felt stays GREEN: blue is the
   paid Royal Blue skin (1,500 coins / 50 diamonds), user said avoid coin-related changes; their call.
   User 21 Dec: "eliminate any changes regarding the coins" -> Carrom's coin counter/icon reverted to the original
   "n/9 coins · pts" line; no coin pot anywhere.
6. Rebuild, side-by-side screenshots vs refs, EditMode + PlayMode tests.

## Fixed while preparing
- Windows build drew no 3D (Carrom/Pool table invisible): PC_Renderer had SSAO on while its shaders are
  stripped; SSAO set inactive (Android uses Mobile_Renderer, no features).
