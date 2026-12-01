<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="logo-white.svg">
    <img src="logo.svg" width="96" height="96" alt="Good Dog Logo">
  </picture>
</p>

<h1 align="center">Good Dog (20-8-2)</h1>

<p align="center">
  <strong>Sit. Stand. Move. Good Dog.</strong><br>
  A lightweight, native macOS menu bar posture trainer built around the <strong>20-8-2 ergonomic rule</strong> so you can start using your sit/stand desk again. ૮₍ • ᴥ • ₎ა
</p>

---

## How It Works
Good Dog follows Dr. Alan Hedge's **20-8-2 rule** (20 minutes sitting, 8 minutes standing, 2 minutes moving/stretching).

Every 30 minutes, **Good Dog** trains your posture with three clear commands:
- **20 minutes — Sit!** (`fa-user`)
- **8 minutes — Stand!** (`fa-person`)
- **2 minutes — Move!** (`fa-person-walking`)

## Features
- **Menu Bar Paw & Live Countdown:** Displays the Good Dog paw logo alongside your current posture icon and remaining time.
- **Unmissable Floating HUD Alert:** Drops a translucent macOS HUD banner at the top-center of your screen on every transition.
- **Spoken Commands (TTS):** Speaks `"Sit"`, `"Stand"`, and `"Move"` using your default macOS system voice—no audio files required.
- **Smart Auto-Pause:** Automatically pauses when your Mac sleeps or locks its screen.
- **Zero Dependencies:** Pure Swift & AppKit (< 300 lines of code) compiled natively for Apple Silicon (with easy one-command Intel build via `./build.sh`).

## Installation
Requires **macOS 13 Ventura or later**.

### Option 1: Download Prebuilt App
1. Download `GoodDog.zip` from the [Releases](../../releases) page.
2. Unzip and drag `GoodDog.app` into your **Applications** folder.
3. Because this app is not notarized with an Apple Developer ID, clear the quarantine flag once in Terminal:
   ```bash
   xattr -cr /Applications/GoodDog.app
   ```
4. Launch **Good Dog** from Applications (optional: add it to **System Settings → General → Login Items**).

### Option 2: Build from Source
Requires Xcode Command Line Tools (`xcode-select --install`):
```bash
git clone https://github.com/joaoamaral/GoodDog.git
cd GoodDog
./build.sh
cp -r GoodDog.app /Applications/
```
`./build.sh` builds natively for your Mac. To target a specific architecture: `./build.sh intel`, `./build.sh arm`, or `./build.sh universal` (Apple Silicon + Intel).

> The prebuilt `GoodDog.zip` on the Releases page is Apple Silicon (`arm64`) only. Intel Mac users should use Option 2.

<p align="center"><em>In loving memory of Violeta and XV.</em> 🐾</p>

## License
MIT
