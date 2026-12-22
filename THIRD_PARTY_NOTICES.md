# Third-party notices

## DirectXTex / texconv

`tools/texconv.exe` is the DirectX Texture Converter from
[Microsoft DirectXTex](https://github.com/microsoft/DirectXTex).

```
MIT License

Copyright (c) Microsoft Corporation. All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Tools used during development (not included)

- [FluffyQuack's RETool](https://fluffyquack.com/tools/) — used only locally to extract original game textures when creating the preset/template data; not distributed here.
- [REE.PAK.Tool](https://github.com/Ekey/REE.PAK.Tool) by Ekey — filename list reference; not distributed here.

## Game-derived template data

The `templates/` and `presets/` folders contain TEX header bytes and alpha-mask channels
extracted from original Resident Evil 4 Remake textures (owned copy of the game) for
modding interoperability. They contain no full color texture maps, 3D models, audio or
game executables. Resident Evil 4 is a trademark of Capcom; this project is unofficial and
not affiliated with or endorsed by Capcom.
