# Metadata icons v1.3

Icons and a fix for the **Devices and Printers Metadata Authoring Wizard**, the Microsoft tool that makes
device-metadata packages (the pictures and names Devices and Printers shows for your devices).

<img src="docs/icon-maker.png" width="680" alt="Metadata icons, Icon maker page: a picture turned into an icon at 256, 48, 32, 24 and 16 pixels in full colour, 256 colours and 16 colours">

## Download

Get `Metadata.icons.exe` from [Releases](https://github.com/misal1337/metadata-icons/releases/latest), the only
official download. It's one portable exe, code-signed, and runs on the .NET Framework that comes with Windows 10
and 11.

## Icon maker

The wizard only accepts icons that follow its own rules. Drop a PNG, ICO or WebP picture on the window (or
choose **Open…**) and **Save icon…** writes an icon that passes them:

- 256 pixels in full colour with transparency, and 48, 32, 24 and 16 pixels each in full colour, 256 colours
  and 16 colours;
- a transparent top-left or bottom-right pixel on every full-colour image;
- a 512-pixel image as well when the picture is at least 512 pixels.

A picture that isn't square is centred on a transparent square. When the wizard is installed, the saved icon is
checked with the wizard's own icon check. WebP needs Microsoft's *Webp Image Extensions* and AVIF needs *AV1 Video Extension* (both in the Microsoft Store).

## .png maker

Turns a PNG, ICO, WebP, AVIF, JPG or BMP picture (or GIF, TIFF) into a PNG. From an ICO it takes the largest image.

- **Remove the background:** the most common colour along the picture's edge (white around a logo, for example)
  becomes transparent wherever it touches the edge. The anti-aliased pixels along the cut are un-mixed from the
  old background, so the edges stay smooth with no white or dark halo. How close a colour must be is set from
  the background's own noise, so JPG artefacts are removed too.
- **Also inside shapes:** removes that colour everywhere, such as the holes in letters. When there are enclosed areas of that colour, the page says so.
- **Trim to the picture:** cuts the PNG down to what's left.
- **Make it square:** for a picture that isn't square, adds transparent space to the shorter side so the PNG is
  square, with the picture centred at its own size.
- **Centre a round logo:** finds the logo's round outline (even when stripes or gaps break it up, or a ™ sits
  beside it) and crops to a square centred exactly on it, keeping every other visible part. Without a round
  outline it centres on the whole logo. Works with the background kept too; new space then gets that colour.
- **Space around:** makes the PNG bigger, in steps of 2% up to +200% (hold − or + to keep going), with the picture centred at its own pixel size
  and the new space transparent, so the logo takes up less of the picture.
- **Keep the original size:** the PNG stays at least as big as the original picture (square: its longer side
  both ways), with the logo centred, so a picture viewer shows it at the same size as the original.
- **AI upscale 2×:** for small pictures. Doubles the width and height with a neural network made for flat
  artwork ([Real-ESRGAN](https://github.com/xinntao/Real-ESRGAN)'s compact animevideov3 model, built in and run on
  the CPU, a few seconds), then removes the background at that size, so curved edges come out smooth instead of
  stair-stepped. Pictures over 2048 px aren't upscaled.

The preview shows the result on a checkerboard; **Save PNG…** writes it.

## Wizard fix

On current Windows the wizard's **Create metadata package** (right-click a device in Devices and Printers)
crashes, because Windows no longer has the *Device Display Objects* provider it reads the device from.

**Install** puts a small launcher (`DeviceMetadataWizardFix.exe`) in the wizard's folder and points the
right-click command at it. The launcher reads the same device details through Windows' current device API
and fills them into the unchanged wizard: manufacturer, model name and number, hardware IDs, model ID and
category. **Uninstall** removes it and puts the original command back. Windows asks for admin rights once.

## Window

- The buttons at the top right: **update** and **window background** (Mica or Acrylic, saved in
  `HKCU\Software\Metadata.icons`). The window has its own title bar, so the Acrylic tint covers all of it.
- **Updates:** a few seconds after it starts, the app asks GitHub once whether there's a newer release. If there
  is, the update button gets a dot; click it and the app downloads the new exe, checks it against the SHA-256
  GitHub publishes for it, swaps it in and restarts. Clicking the button with no dot checks again.

## Command line

| | |
|---|---|
| `Metadata.icons.exe picture.png` | open the window with the picture loaded |
| `--fix` | open the window on the Wizard fix page |
| `--png-maker [picture]` | open the window on the .png maker page (with the picture loaded) |
| `--icon in.png out.ico` | make an icon without the window (exit code 0: the wizard accepts it) |
| `--png in.jpg out.png [--inside] [--no-trim] [--keep-background] [--square] [--centre] [--space N] [--keep-size] [--upscale]` | make a PNG without the window, background removed and trimmed unless told otherwise; `--space 50` adds 50% transparent space; `--upscale` = AI upscale 2× |
| `--install` / `--uninstall` | install or remove the wizard fix (asks for admin rights) |

## Build

`Source\build.ps1`: Roslyn's `csc.exe`, the .NET Framework 4.8 reference assemblies and the wizard itself: the launcher
is built against `DeviceMetadataWizard.exe` (set `$env:WIZARD_EXE` if it isn't in its usual folder). It builds the
launcher first and embeds it in the app.

Not affiliated with Microsoft. The wizard itself isn't included; install it from Microsoft.

## Licence

[MIT](LICENSE).

The AI upscale uses the realesr-animevideov3 weights from Real-ESRGAN (`Source\upscale.bin`, converted to 16-bit
floats), under this licence:

> BSD 3-Clause License
>
> Copyright (c) 2021, Xintao Wang
> All rights reserved.
>
> Redistribution and use in source and binary forms, with or without modification, are permitted provided that the
> following conditions are met:
>
> 1. Redistributions of source code must retain the above copyright notice, this list of conditions and the
>    following disclaimer.
> 2. Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the
>    following disclaimer in the documentation and/or other materials provided with the distribution.
> 3. Neither the name of the copyright holder nor the names of its contributors may be used to endorse or promote
>    products derived from this software without specific prior written permission.
>
> THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES,
> INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
> DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
> SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
> SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY,
> WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
> OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
