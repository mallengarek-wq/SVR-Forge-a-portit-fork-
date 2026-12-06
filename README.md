<h1 align="center">SvR Forge</h1>
<p align="center"><b>Wrestler modding and conversion for WWE SmackDown vs. Raw 2011 PC Port</b></p>
<p align="center">
  <a href="https://github.com/mallengarek-wq/SVR-Forge-a-portit-fork-/releases/download/v28.0/SvR-Forge-V28-Windows-x64.zip"><b>⬇ Download V28 — Windows x64</b></a> ·
  <a href="https://github.com/mallengarek-wq/SVR-Forge-a-portit-fork-/releases/latest">Latest release</a> ·
  <a href="https://github.com/mallengarek-wq/SVR-Forge-a-portit-fork-/issues">Report an issue</a>
</p>

## Download and run

**Windows 10/11 (64-bit) · Portable · No compilation required**

1. Download [SvR-Forge-V28-Windows-x64.zip](https://github.com/mallengarek-wq/SVR-Forge-a-portit-fork-/releases/download/v28.0/SvR-Forge-V28-Windows-x64.zip) (approximately 108 MB).
2. Extract the entire ZIP into a folder on your PC.
3. Double-click `ABRIR SVR FORGE.cmd`. Keep the `Programa` folder next to the launcher.
4. Select your own SvR 2011 PC Port installation folder and your source models.

The Windows package includes the runtime and video conversion dependencies. Do not download the automatically generated "Source code" ZIP if you only want to use the program. A SHA-256 checksum is available on the [release page](https://github.com/mallengarek-wq/SVR-Forge-a-portit-fork-/releases/tag/v28.0).

## Features

- Port wrestler models from supported WWE 2K and AEW Fight Forever sources.
- Open and edit existing SVRMOD packages.
- Edit multiple attires, entrance and ring looks, and selected mesh parts with 3D previews.
- Configure entrance animations using the searchable installed-motion catalog.
- Add entrance music, video and renders; convert MP4 to native Bink.
- Preserve the approved chest-weight and cloth-surface corrections.
- Export and install wrestler mods for the PC port.

V28 restores the entrance motion list. See the [release notes](https://github.com/mallengarek-wq/SVR-Forge-a-portit-fork-/releases/tag/v28.0) for details. Compatibility can vary by model and game version; back up your game and mods before installing. In-game video playback has not been independently verified for every configuration.

## Português — como instalar

1. [Baixe o programa completo V28](https://github.com/mallengarek-wq/SVR-Forge-a-portit-fork-/releases/download/v28.0/SvR-Forge-V28-Windows-x64.zip).
2. Extraia todos os arquivos do ZIP.
3. Abra **ABRIR SVR FORGE.cmd**, mantendo a pasta Programa ao lado dele.
4. Selecione a pasta do seu WWE SvR 2011 PC Port.

Não precisa instalar o .NET ou FFmpeg separadamente, nem compilar o código. O jogo e os modelos dos lutadores não estão incluídos.

## Development

SvR Forge is an independent fork of [PortIT by MrSUL](https://github.com/isMrSUL/PortIT). The [V28 development branch](https://github.com/mallengarek-wq/SVR-Forge-a-portit-fork-/tree/v28-entrance-list) contains the compatibility module and release packaging workflow. The portable release uses the approved custom editor binaries plus the updated module; building the upstream source in this default branch alone does not reproduce the V28 package. See the original [user guide](docs/USER_GUIDE.md) for background on the conversion engine.

## Credits and license

Original PortIT by **SUL (MrSUL)**, copyright 2026 MrSUL, under the [MIT License](LICENSE). SvR model building and format code derive from tools of the [WWE SmackDown vs. Raw 2011 PC port](https://github.com/KaikoClanworth1/wwe-svr2011-pc). The Bink encoder and entrance catalog also use code adapted from that project (MIT). Harmony and FFmpeg retain their respective licenses; notices and source references are included in the portable release. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

No game files are included. WWE and the other game names are trademarks of their owners. This is an independent fan-made tool, not an official WWE product.
