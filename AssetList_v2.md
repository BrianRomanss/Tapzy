# Tapzy asset list (GDD v2, 8 games)

Written 17 December 2026 from the code as it is today. It replaces `AssetList.md` (13 Nov), which still lists the old 20-game lineup.

## Rules for every file

- **Format:** PNG with a transparent background (backgrounds are opaque), one object, centred, **no text** in the image.
- **Folder:** `Assets/Tapzy/Resources/Art/`, named **exactly** as listed (lower case, underscores).
- **Style:** match what's already in the game: `tile_block_fit.png`, `tile_pool.png`, `ui_bg_hub.png`. That means soft, rounded, glossy and colourful, with no black outlines, on the app's dark purple (`#1D1838`).
- **Tintable** means draw it in white or light grey, because the game colours it (team colours, skins).
- **Backgrounds** are 1080 × 1920 and must stay dark and low-contrast in the middle, so the pieces on top stay readable.

**Status:**
- **Ready:** the game already loads this name. Drop the file in and it shows straight away, replacing the stand-in.
- **Needs wiring:** the game draws this in code today. Add the file and ask Claude to wire it; each group is a small task.

---

## 1. Ready: drop in and it works (8 files)

These replace the most visible placeholders.

| File | Size | Replaces | Notes |
|---|---|---|---|
| `tile_blade_spin.png` | 512 × 512 | The **"B"** tile | Also shows on the mode page, in Profile and on the "Try another game" card. Square, rounded corners, like the other tiles |
| `tile_ludo.png` | 512 × 512 | The **"L"** tile and the grey Ludo mode-page box | Same |
| `tile_snakes_ladders.png` | 512 × 512 | The **"S"** tile | Same |
| `bg_block_fit.png` | 1080 × 1920 | Plain purple behind Block Burst | Keep the centre calm: the 8 × 8 grid sits there |
| `bg_bubble_burst.png` | 1080 × 1920 | Plain purple behind Bubble Pop | Bubbles cover the top two-thirds |
| `bg_blade_spin.png` | 1080 × 1920 | Plain purple behind Blade Spin | Log in the upper middle, blade at the bottom |
| `bg_ludo.png` (done) | 1080 × 2400 | Plain purple around the Ludo board | Drawn by `ArtPrompts/draw_ludo.py` |
| `bg_snakes_ladders.png` | 1080 × 1920 | Plain purple around the Snakes board | Same |

Already done and working: the other 5 tiles, `dice_1` to `dice_6`, `dice_roll_00` to `dice_roll_11`, `ludo_token`, `snake_token`, `ui_bg_hub`, and the 4 `ui_button_*` files.

---

## 2. Needs wiring: Shop skin previews (54 files + 1 a month)

Today each skin is a **flat colour square**. One picture per skin: the object itself, as it looks in game.

- **Size:** 512 × 512, object centred, with a little space around it.
- **Name:** `skin_<game>_<skin>.png`, for example `skin_carrom_red_lacquer.png`.

| Game | Slot | Skins (file suffix) |
|---|---|---|
| Carrom | Board (show a board corner or top view) | classic_wood, red_lacquer, ice_rink, neon_night, galaxy_swirl |
| Carrom | Striker | classic_striker, gold_striker |
| Pool | Table (felt and rail corner) | classic_green, royal_blue, crimson_felt |
| Pool | Cue | classic_cue, blue_cue, carbon_cue, fire_trail_cue |
| Ludo | Board | classic_board, marble_board, night_garden |
| Ludo | Dice | white_dice, candy_dice, mint_dice, gold_dice |
| Snakes & Ladders | Board | jungle_board, desert_board, space_board |
| Snakes & Ladders | Snake | classic_snakes, coral_snakes, neon_snakes |
| Snakes & Ladders | Dice | white_dice, lava_dice |
| Block Burst | Blocks (a small cluster of 3–4 blocks) | candy_blocks, pastel_blocks, wooden_blocks, jelly_blocks, neon_blocks, galaxy_blocks |
| Bubble Pop | Bubbles (3 bubbles) | classic_bubbles, fruit_bubbles, glass_bubbles, planet_bubbles, candy_bubbles, rainbow_bubbles |
| Blade Spin | Blade | steel_blade, ruby_blade, jade_blade, galaxy_blade |
| Blade Spin | Log | oak_log, birch_log, stone_log |
| Juice Slash | Trail (a swoosh) | white_trail, lime_trail, ocean_trail, sunset_trail, gold_trail, fire_trail |
| Calendar | Monthly 28-day chest skin | `skin_monthly_<month>.png`, one per month (December is "December Gold") |

---

## 3. Needs wiring: in-game art (the code-drawn pieces)

### Blade Spin (the weakest-looking game, so do it first)

| File | Size | What |
|---|---|---|
| `blade_steel.png`, `blade_ruby.png`, `blade_jade.png`, `blade_galaxy.png` | 128 × 512 | The thrown blade, pointing **up**, one per skin |
| `log_oak.png`, `log_birch.png`, `log_stone.png` | 512 × 512 | The round spinning log, seen from the front, one per skin |
| `log_boss.png` | 512 × 512 | The red boss log |
| `blade_apple.png` | 128 × 128 | Apple on the log rim |
| `blade_apple_half.png` | 64 × 128 | Half an apple (flies off when hit) |
| `blade_chip.png` | 64 × 64 | Wood chip particle (tintable) |
| `blade_counter.png` | 48 × 128 | Small blade icon for the "blades left" column |

### Block Burst

| File | Size | What |
|---|---|---|
| `block_candy.png`, `block_pastel.png`, `block_wooden.png`, `block_jelly.png`, `block_neon.png`, `block_galaxy.png` | 128 × 128 | One block cell per skin (tintable where the skin uses several colours) |
| `block_slot.png` | 128 × 128 | An empty grid cell |
| `block_board.png` | 1024 × 1024 | The frame behind the 8 × 8 grid |

### Bubble Pop

| File | Size | What |
|---|---|---|
| `bubble.png` | 128 × 128 | One bubble (tintable; the 6 colours come from the skin) |
| `bubble_bomb.png`, `bubble_rainbow.png`, `bubble_lightning.png` | 128 × 128 | The 3 special bubbles |
| `bubble_shooter.png` | 256 × 256 | Launcher base at the bottom |
| `bubble_jar.png` | 256 × 256 | The bonus jar that falling bubbles drop into |
| `level_star.png` | 256 × 256 | Star for the level-clear screen (also used empty and greyed) |

### Juice Slash
The ten plain fruit, the special ones, the giant pomegranate and the bomb are 3D models (`Tools/Blender/fruit.py`).

| File | Size | What |
|---|---|---|
| `bg_juice_slash.png` (done, `ArtPrompts/draw_juice.py`) | 1080 × 2400 | The night-purple wooden board behind the fruit; the game puts it on its own canvas behind the 3D scene |
| `heart.png`, `heart_empty.png` | 128 × 128 | Lives (top left) |
| `juice_splat_1..3.png` (done) | 256 × 256 | Juice splashes on the board (white, tinted) |
| `juice_ray.png`, `juice_ring.png` (done) | 128 × 512, 512 × 512 | A ray of light and a shock wave, for the bomb, the giant fruit and critical hits (white, tinted) |

### Ludo

| File | Size | What |
|---|---|---|
| `ludo_board_classic.png`, `ludo_board_marble.png`, `ludo_board_night_garden.png` | 1024 × 1024 | The full board with the 4 coloured bases, the track and the centre home, one per skin. The track must line up with the 15 × 15 grid the game uses, so ask Claude for a layout guide image first. No longer needed: the game draws the board itself, in every skin |
| `bg_ludo.png` (done, `ArtPrompts/draw_ludo.py`) | 1080 × 2400 | Night-purple stripes with faint dice and stars |
| `ludo_star.png`, `ludo_arrow.png` (done) | 96 × 96 | Safe squares, and where each colour turns off for home (white, tinted) |
| `ludo_wedge.png` (done) | 408 × 204 | One quarter of the home square (white, tinted) |
| `ludo_token_shine.png` (done) | 256 × 256 | The white glints on top of the tinted `ludo_token.png` |
| `emote_laugh`, `_love`, `_cool`, `_wow`, `_cry`, `_angry.png`, `emote_bubble.png` (done) | 256 × 256 | The six emotes and their speech bubble; Snakes uses them too |

### Snakes & Ladders

| File | Size | What |
|---|---|---|
| `snakes_board_jungle.png`, `snakes_board_desert.png`, `snakes_board_space.png`, `snakes_board_candy.png` | 1024 × 1024 | The 10 × 10 board without numbers. No longer needed: the game draws the board itself, in every skin |
| `snake_head_green.png`, `snake_head_coral.png`, `snake_head_neon.png` | 128 × 128 | Snake heads, one per skin. No longer needed: one set of snake parts is tinted for every skin |
| `ladder.png` | 128 × 512 | A ladder section. No longer needed, see `snakes_ladder.png` |
| `snake_body`, `snake_head`, `snake_face`, `snake_mouth`, `snake_tongue.png` (done, `ArtPrompts/draw_snake_parts.py`) | various | The parts every snake is put together from: a scaly body that bends along a curve, a head that turns, eyes, an open mouth and a tongue (body and head are tinted) |
| `snakes_ladder.png` (done) | various | One stretch of ladder, repeated along its length and tinted per board |
| `snake_token_shine.png` (done) | 256 × 256 | The white glints on top of the tinted `snake_token.png` |
| `power_shield.png`, `power_reroll.png` (done) | 192 × 192 | Power mode: the shield and the second roll |

### Carrom and Pool
Already 3D (Blender models and textures), so only small UI pieces are needed. Optional.

| File | Size | What |
|---|---|---|
| `power_knob.png` | 128 × 64 | Knob on the Pool power slider |
| `spin_ball.png` | 256 × 256 | The cue-ball icon used to set spin |

---

## 4. Needs wiring: hub icons (19 files)

Every hub icon is drawn in code today as a simple flat shape. Optional, but it would make the hub feel finished.

- **Size:** 256 × 256, transparent background.
- **Name:** `icon_<name>.png`.

| Name | Where |
|---|---|
| home, games, missions, shop, redeem | The 5 bottom tabs |
| coin, diamond, flame (Embers and streak) | Balance pills and rewards |
| gift, chest, lock, check | Rewards, calendar chests, locked skins, done items |
| wheel | Daily spin |
| globe, phone, trophy | Mode page: Quick Match, Pass and Play, Leaderboard |
| play, back, info | Buttons |

**Already in the folder but unused** since the GDD v2 hub redesign: `icon_home`, `icon_profile`, `icon_ranks`, `icon_redeem`, `ui_coin`, `ui_gift`, `ui_logo`. `icon_home` and `icon_redeem` could be reused if they still match the style. `ui_logo` could go on the boot screen once it's wired.

---

## Totals

| Group | Files | Status |
|---|---|---|
| 1. Tiles and backgrounds | 8 | Ready |
| 2. Shop skin previews | 54 + 1 a month | Needs wiring |
| 3. In-game art | about 50 | Needs wiring |
| 4. Hub icons | 19 | Needs wiring |

**Suggested order:** group 1 first, since it has the biggest visible effect and needs no code. Then Blade Spin's in-game art, then the skin previews, since those are what players pay for.
