# RE4R Skin Packer

A Windows GUI + CLI tool that converts ordinary images (JPG, PNG, TGA, BMP, TIFF, GIF) into RE Engine `.tex` textures and packages them into an installable **Resident Evil 4 Remake** skin mod (`.zip`).

![RE4R Skin Packer screenshot](docs/screenshot.png)

> **Language:** English is the default UI language. Spanish is still available from the **Language / Idioma** selector in the top-right corner (the app restarts to apply it). CLI logs follow the same setting (`--lang en|es`).

---

## Features

- **One click to a `.zip`**: only the `.zip` is created automatically. After the ZIP is created, the app asks whether you also want the uncompressed folder (answer *No* and the folder is not kept).
- **Image → TEX conversion** with the exact original size, DXGI format, mip count and alpha mask of the target game texture.
- **Templates / presets**: each slot knows the original game file name and relative path so the resulting mod works in-game without renaming anything.
- **Normal map handling**: automatic OpenGL (Y+) vs DirectX (Y-) detection (resolution-independent curl test, or correlation with the albedo when available); optionally flip G manually, renormalizes vectors, keeps the original Roughness alpha.
- **Input variations**: any square image from 16×16 to 8192×8192 is resized (downscale or upscale with warning); non-square images are rejected unless you allow stretching; PNG/TGA with alpha is detected (the original game alpha mask is always preserved); TGA 8/24/32-bit with or without RLE is supported.
- **Any character / outfit**: beyond the built-in presets, the **Other skins / characters** tab can create slots from any original game `.tex` you extracted (it reads header, size, format, mips and alpha from the original automatically).
- **Channel-packed / mip quirks**: formats such as BC1/BC2/BC3/BC4/BC5/BC6H/BC7 and RGBA8/RGBA16F/R8G8/R8/R32F are supported; originals with non-standard mip tables (small-mip padding) are normalized to a valid mip chain.
- **CLI** available for automation (see below).
- **English default, Spanish included**.

---

## Quick start

Requirements: Windows with .NET Framework 4.x (built into Windows 10/11). No installer.

### Build from source

```powershell
git clone https://github.com/IvanHurtado92/RE4R-SkinPacker.git
cd RE4R-SkinPacker
powershell -ExecutionPolicy Bypass -File .\build.ps1
.\RE4R_SkinPacker.exe
```

`build.ps1` compiles `src\Core.cs` and `src\Program.cs` with the C# compiler that ships with .NET Framework (`csc.exe`).

### Templates and presets included

The repository ships with:

- `templates\` — TEX headers and alpha masks for the built-in **Leon Casual (cha004_00)** preset (see [`templates/README.md`](templates/README.md)).
- `presets\` — **17 character/outfit presets, 90 slots** with their headers and alpha masks (see [`presets/README.md`](presets/README.md) and the list below).

The template files were generated from original game `.tex` files (headers and alpha-mask channels only; no full color textures are included). You can still use **Other skins / characters** to add any original `.tex` you extracted from your game as a custom slot.

---

## How it works

### Slots and presets

A *preset* is a character/outfit made of one or more *slots* (texture replacements). Each slot stores:

- the original file name and relative path inside `natives\` (for example `stm\_chainsaw\character\ch\cha0\cha002\01\cha002_01_jacket_albd.tex.143221013`);
- target width/height, DXGI format and mip count;
- an alpha mask (preserved from the original texture);
- the texture kind: **Albedo / color**, **Normal map (DirectX)** or **Linear copy**.

For every slot where you load an image, the app writes a `.tex` with the same header/mip layout as the original (normalizing only malformed mip tails) and copies it into the mod folder structure.

### Per-kind processing

| Kind | Resize | Alpha | Encoding |
|---|---|---|---|
| **Albedo / color** | sRGB CUBIC if target format is `*_SRGB`, otherwise Lanczos3 on raw values | Original template mask (image alpha ignored) | Same DXGI format as the original (BC1/BC7/etc.), 4:4:4/BCn with mips |
| **Normal map** | Lanczos3 on raw values | Original Roughness mask | Same linear DXGI format, `--ignore-srgb` |
| **Linear copy** | Lanczos3 on raw values | Original mask | Same linear DXGI format, no gamma conversion |

Normal maps:
- Convention detection: if an albedo reference is available (built-in preset), compares the normal map with albedo luminance gradients; otherwise uses a **curl test** on a block-averaged version (~512 px) so it works at any resolution. Positive curl = DirectX (Y-), negative = OpenGL (Y+ → flip G).
- Vectors are renormalized (`nz < 0.05` clamped), stored with `B = Z` normalized. The manual override always wins.

### Input validation

- Supported: `.png .jpg .jpeg .bmp .tif .tiff .gif .tga`.
- 16×16 … 8192×8192, square by default; non-square requires **Allow non-square images (stretch)**.
- Downscaling reduces; upscaling is allowed but reported as a warning.
- Errors (unreadable file, not a TEX, not RE4R, unsupported format, …) are shown clearly and abort before producing a partial mod.

### Output and ZIP behavior

By default the app creates **only**:

```
<output folder>\<ModName>.zip
```

Right after the ZIP is created, a dialog asks: *"The .zip has already been created. Do you also want to create the uncompressed folder?"*
- **Yes** → the uncompressed `<ModName>\` folder is also created (replacing an older one of the same name).
- **No** → only the `.zip` remains.

ZIP contents (top folder included):

```
<ModName>/
  modinfo.ini
  natives/<relative path of every replaced texture>
```

Optional: **Include extra .tex copies** also writes `<name>.tex` next to `<name>.tex.143221013`.

### Language

- Default: **English**.
- Switch with **Language: English / Español** (top-right). The choice is saved to `%APPDATA%\RE4R_SkinPacker\settings.ini` and the app restarts automatically.
- CLI: `--lang en` or `--lang es` (default English; reading the setting file when present).

---

## GUI overview

1. **Presets (characters / skins)**: choose a preset, assign an image to each slot by **Choose…** or drag & drop, check the status line, then **Generate mod (.zip)**.
   - Each slot shows its target (`WxH | format | mips | alpha`) and original file name.
   - Built-in Leon Casual: the **nrmr** slot has an extra option, *If no nrmr loaded*: **Do not include (keep original)** (default), **Generate flat normal (safe)** or **Generate from albedo (approx.)**. When you load a normal map, that option is ignored.
2. **Other skins / characters**: add custom slots from your own original `.tex` files; choose slot type, relative path and image. Custom slots persist in `templates\custom\` and can be removed with **Remove slot**.
3. **Mod options**: name, author, version, description, output folder, extra `.tex` copies, allow non-square images.
4. **Generate mod (.zip)**: builds the ZIP, validates each `.tex`, then asks about the uncompressed folder.

---

## Presets included

The repository includes one built-in preset plus 17 presets stored in `presets\`:

| Preset id | Character / outfit | Slots |
|---|---|---|
| *(built-in)* | Leon Casual `cha004_00` | badge albedo, upperbody albedo, badge nrmr |
| `leon_cha000_camisa` | Leon – Default shirt `cha000` | torso, legs, accessories |
| `leon_cha001_chaleco` | Leon – Tactical vest `cha001` | vest |
| `leon_cha002_chaqueta` | Leon – Jacket `cha002` | torso, legs, jacket |
| `leon_cha003_mafia` | Leon – Mafia `cha003` | torso, legs, jacket |
| `leon_cha005_romantic` | Leon – Romantic `cha005` (DLC) | torso, legs, embroidery |
| `leon_cha006_villain` | Leon – Villain `cha006` (DLC) | torso, legs, feather |
| `leon_cha007_hero` | Leon – Hero `cha007` (DLC) | torso, legs, armor |
| `leon_cha008_rpd` | Leon – RPD `cha008` | body, items |
| `ashley_cha100_default` | Ashley – Default `cha100` | torso, legs, jacket |
| `ashley_cha102_casual` | Ashley – Casual `cha102` (DLC) | torso, legs, accessories |
| `ashley_cha103_romantic` | Ashley – Romantic `cha103` | legs, boots |
| `ashley_cha104_knight` | Ashley – Knight `cha104` | torso, legs, cape |
| `ada_cha200_default` | Ada – Default `cha200` | torso, legs, skin |
| `ada_separate_ways` | Ada – Separate Ways / Mercenaries `cha800` | torso |
| `luis_cha300_default` | Luis – Default `cha300` | torso, legs, hands |
| `hunk_chi300` | HUNK – Mercenaries `chi300` | body, equipment, jacket |
| `wesker_chj000` | Wesker – Mercenaries `chj000` | torso, legs, holster |

Each slot stores the original size/format/mips and alpha mask, extracted from the game's own `.tex` files (e.g. 2048×2048 BC7 sRGB, 4096×4096 BC7, BC1 256×256, etc.).

> **Not shipped:** the compiled `RE4R_SkinPacker.exe` is excluded from the source repository; build it with `build.ps1`. The preset/template data under `presets\` and `templates\` **is** included. See `presets/README.md` and `templates/README.md` for the data format and how it was generated.

### Reference: RE4R character / outfit IDs

| Group | Character | Outfits / folders |
|---|---|---|
| `cha0` | **Leon** | `cha000` no jacket · `cha001` tactical vest · `cha002` jacket (`00` body, `01` jacket) · `cha003` Mafia · `cha004` Casual · `cha005` Romantic · `cha006` Villain · `cha007` Hero · `cha008` RPD |
| `cha1` | **Ashley** | `cha100` default · `cha101` no jacket · `cha102` Casual · `cha103` Romantic · `cha104` Knight |
| `cha2` | **Ada** | `cha200` default (Separate Ways / Mercenaries use `_mercenaries\character\ch\cha8\cha800...`) |
| `cha3` | **Luis** | `cha300` default |
| Other | Wesker, Merchant, Krauser, HUNK… | `cha6\cha600`, `cha7\cha700`, `_mercenaries\chi2\chi200`, `chi3\chi300`, `chj0\chj000`… |

Texture naming: `<character>_<subfolder>_<part>_<type>.tex.143221013`.
- `.143221013` is RE4R's TEX version (`0x08896115`).
- `_albd` = AlbedoDielectric (RGB sRGB + dielectric alpha), `_albm` = AlbedoMetallic, `_nrmr` = NormalRoughness (DirectX normal + roughness alpha), `_atos/_atoc...` = packed masks.
- `.mesh`, `.mdf2.32` etc. are not textures.
- Some albedos only exist under `natives\stm\streaming\...`; the slot uses the real path of the original you provide.

---

## CLI

```
RE4R_SkinPacker.exe --pack
    [--badge "path" --upper "path" --nrmr "path"
     --nrmr-mode none|flat|fromalbedo --nrmr-conv auto|dx|gl]   (built-in preset)
    [--preset-slot "presetId|slotKey|image|auto|dx|gl"]         (repeatable)
    [--custom "orig.tex|image|kind|relative_path"]              (repeatable)
    [--folder]        keep the uncompressed folder too (default: only .zip)
    [--nozip]         folder only (no .zip)
    [--extratex]      also write extra .tex copies
    [--stretch]       allow non-square images
    [--lang en|es]    log language (default English; GUI default English)
    [--name "..." --author "..." --version "..." --desc "..."]
    --out "folder" --log "logfile.txt"
```

Examples:

```powershell
# Preset slot
RE4R_SkinPacker.exe --pack --preset-slot "leon_cha002_chaqueta|cha002_01_jacket_albd|C:\img\jacket.png" --name "My Jacket" --out C:\out --log C:\out\log.txt

# Built-in Leon preset
RE4R_SkinPacker.exe --pack --badge "C:\img\badge.png" --nrmr "C:\img\normal.png" --name "My Leon" --out C:\out --log C:\out\log.txt

# Custom slot from an extracted original .tex
RE4R_SkinPacker.exe --pack --custom "C:\extracted\natives\stm\_chainsaw\character\ch\cha2\cha200\00\cha200_00_upperbody_albd.tex.143221013|C:\img\new.png|auto" --out C:\out --log C:\out\log.txt --folder

# Folder-only (legacy behavior)
RE4R_SkinPacker.exe --pack --badge "C:\img\badge.png" --nozip --out C:\out --log C:\out\log.txt
```

The log ends with `RESULT=OK` or `RESULT=ERROR`; exit code is 0/1.

---

## Repository layout

```
RE4R-SkinPacker/
├─ src/Core.cs            image/TEX processing, presets, ZIP/mod builder, localization
├─ src/Program.cs         WinForms GUI, custom slot dialog, CLI
├─ tools/texconv.exe      DirectXTex texture converter (Microsoft, MIT)
├─ templates/             Leon Casual templates (headers + alpha masks) + README
├─ presets/               17 presets (index.tsv, slots.tsv, headers + alpha masks) + README
├─ docs/screenshot.png    GUI screenshot (English default)
├─ build.ps1              compiles RE4R_SkinPacker.exe with .NET Framework csc
├─ THIRD_PARTY_NOTICES.md
├─ LICENSE                MIT
└─ README.md
```

`tools\texconv.exe` is from [Microsoft DirectXTex](https://github.com/microsoft/DirectXTex) (MIT); see `THIRD_PARTY_NOTICES.md`.

---

## Tests performed (development)

- Built-in Leon preset: badge/nrmr outputs byte-identical to manual conversions; OpenGL normal map detected and G flipped.
- Game presets: 17 presets / 90 slots included; e.g. Leon cha002 jacket 4096×4096 albedo+normal encoded in ~12 s; non-standard mip tables (`skin_nrmr`, `hand_nrmr`, `holster_nrmr`, `embroidery_nrmr`, `feather_albd`) normalized and verified with RETool/texconv.
- Custom slots: BC1 albedo identical to reference; BC7 with original alpha; normal map via curl; grayscale alpha mask verified; invalid TEX rejected.
- Input variations: 1024/512/256 PNG (upscale warning), 1600×1200 non-square (rejected / accepted with stretch), TGA, DirectX normal map left unflipped.
- ZIP-only default, `--folder`, `--nozip`; GUI language switch (English default, Spanish optional).

## Limitations

- Special packed formats (NRRC/NRRA/NRRO etc.) are only handled as a linear copy; their channels are not unpacked.
- No WebP; TGA with palette not supported; maximum 8192 px.
- Generated normal map from albedo is an approximation; BC1 is lossy; upscaling does not invent detail.

## Legal

This is an unofficial fan-made modding tool, not affiliated with or endorsed by Capcom. Resident Evil 4 is a trademark of Capcom.

The `templates\` and `presets\` folders contain small pieces derived from the original game textures (TEX headers and alpha-mask channels) for modding interoperability; they contain no full color texture maps, models, or game executables. If you are a rights holder and want this data removed, please open an issue. Use the tool only with files from your own legally owned copy of the game.
