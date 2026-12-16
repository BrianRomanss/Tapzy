# Tapzy models (Blender, headless)

Models are built by Python scripts, never by hand, so they can be rebuilt and tweaked by editing numbers.

```
powershell -File Tools/Blender/build_all.ps1          # every model, then a round-trip preview of each FBX
powershell -File Tools/Blender/build_all.ps1 carrom   # one script
```

Needs Blender 5.3 (`C:\Program Files\Blender Foundation\Blender 5.3`). No add-ons.

| Script | Output (`Assets/Tapzy/Models/...`) |
|---|---|
| `carrom.py` | `Carrom/carrom_board.fbx`, `Carrom/carrom_pieces.fbx`, 5 board skins in `Carrom/Textures` |
| `pool.py` | `Pool/pool_table.fbx`, `Pool/pool_ball.fbx` + 16 ball textures, `Pool/pool_cue.fbx`, table and cue skins |
| `fruit.py` | `JuiceSlash/` fruit, each whole plus two pre-cut halves, and the bomb (plan step 13) |
| `dice_tokens.py` | Sprites, not models: `Resources/Art/dice_1..6.png`, `dice_roll_00..11.png`, `ludo_token.png`, `snake_token.png` (white, tinted in game) |

Conventions (see `common.py`):
- **Scale**: 1 unit = 1 Unity unit = 10 cm of the real object (carrom and pool are 10x real size so physics stays stable).
- **Axes**: modelled Z-up, exported Y-up / -Z forward with scale and modifiers applied: imports at scale 1, top facing +Y.
- **Pivots**: playing pieces are centred on their pivot (for rigidbodies); boards and tables have the playing surface at height 0.
- **Textures**: painted with numpy and saved as PNG in `Textures/` next to the FBX. Skins are texture swaps on the same mesh.
- **Previews**: `Tools/Blender/previews/*.png` (git-ignored). `import_*.png` are renders of the exported FBX read back in.
