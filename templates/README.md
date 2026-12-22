# templates/

Local template data for the built-in **Leon Casual (`cha004_00`)** preset.
Game-derived files are **not** committed to this repository (see `.gitignore`).

To use the built-in preset, populate this folder from your own legally owned copy
of Resident Evil 4 Remake:

| File | Size | Description |
|---|---|---|
| `cha004_00_badge_tu1_albd.header` | 152 bytes | First `dataOff` bytes (0x98) of the original `cha004_00_badge_tu1_albd.tex.143221013` |
| `cha004_00_upperbody_tu1_albd.header` | 168 bytes | First 0xA8 bytes of the original `cha004_00_upperbody_tu1_albd.tex.143221013` |
| `alpha_upperbody_1024.png` | 1024×1024 8-bit grayscale (or RGBA with alpha) | Alpha channel of the original upperbody albedo (Dielectric mask) |
| `cha004_00_badge_tu1_nrmr.header` | 152 bytes | First 0x98 bytes of the original `cha004_00_badge_tu1_nrmr.tex.143221013` |
| `alpha_nrmr_512.png` | 512×512 8-bit grayscale (or RGBA with alpha) | Alpha channel of the original badge normal map (Roughness) |

The badge albedo is opaque (no alpha file needed).

## How to get them

1. Extract the original `.tex` files from your own game with RETool (or Noesis / similar).
   They live under `natives\stm\_chainsaw\character\ch\cha0\cha004\00\`.
2. The TEX header length is `0x28 + mipHeaderSize` (byte at offset `0x0F` = number of mips × 16).
   Copy the first `dataOff` bytes of each original `.tex` into the matching `.header` file.
3. Decode each original `.tex` (e.g. `.tex` → `.dds` with RETool, `.dds` → `.png` with `texconv`)
   and save its alpha channel as an 8-bit grayscale PNG with the expected name.

Alternatively, skip this folder entirely and use the **Other skins / characters** tab in the
app: add the original `.tex` files directly as custom slots — the app extracts header and
alpha automatically.

The 17 additional game presets use `presets\` instead; see `presets/README.md`.
