# Archived games

These 12 games were taken out of Tapzy when the design moved to GDD v2 (15 Dec 2026), which ships 8 games: Carrom, Pool, Block Burst, Bubble Pop, Blade Spin, Ludo, Snakes & Ladders and Juice Slash. They are kept here so they can be used again.

This folder is outside `Assets`, so Unity does not compile or ship anything in it.

| Folder | Game id | Notes |
|---|---|---|
| FourInARow | four_in_a_row | Was in the v1 launch set |
| DotsBoxes | dots_boxes | Was in the v1 launch set |
| GemRush | gem_rush | Was in the v1 launch set |
| QuizDuel | quiz_duel | Was in the v1 launch set |
| AirHockey | air_hockey | Already switched off in v1 |
| ColourSnap | colour_snap | Already switched off in v1 |
| CricketChase | cricket_chase | Already switched off in v1 |
| LaneRush | lane_rush | Already switched off in v1 |
| PenaltyShootout | penalty_shootout | Already switched off in v1 |
| RaceDash | race_dash | Already switched off in v1 |
| TapBattle | tap_battle | Already switched off in v1 |
| TicTacToe | tic_tac_toe | Already switched off in v1 |

## What is here

- `Games/<Name>/`: the game's script and asmdef, with `.meta` files, so GUIDs survive a move back.
- `Scenes/Game_<Name>.unity`: its scene.
- `Catalogue/<id>.asset`: its GameDefinition.
- `Art/tile_<id>.png`: its Games-page tile, where one was made.

## Bringing a game back

1. Close Unity.
2. Move `Games/<Name>` and `Games/<Name>.meta` back to `Assets/Tapzy/Games/`. Move the scene to `Assets/Tapzy/Scenes/`, the catalogue asset to `Assets/Tapzy/Catalogue/`, and the tile to `Assets/Tapzy/Resources/Art/`.
3. In its `[MiniGame]` attribute, set `Enabled = true` and give it `Kind` ("Arcade" or "Board"), `Order` and `DiamondLimit`.
4. Open Unity and run **Tapzy > Setup Project**, then **Tapzy > Online > Export Catalogue For Server**.

These games were written against the v1 game contract (`Round.Report(score, duration)`). If the contract has changed since (GDD v2, step 2 adds the mode and the win), update the game's report call.
