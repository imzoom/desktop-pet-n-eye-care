# 🤖 Desktop Pet Animation Controller & Character Studio

Integrated multi-character sprite system featuring **Hooded Blade (Sword Master)**, **Robot Pet**, **Cyberpunk Ninja**, **Moss Knight**, **Mech Bot**, and **Lantern Samurai** with per-frame extraction, 32-bit alpha transparency, autonomous screen roaming, 20-20-20 Eye Health Care, and seamless action transitions.

---

## 🎭 Characters & Abilities

### 1. 🥷 Hooded Blade (Sword Master) — *Default*
- **`idle`** (32 frames): Ready stance holding glowing emerald blade.
- **`run`** (24 frames): Agile ninja sprint across the desktop with drawn blade.
- **`attack`** (32 frames): Rapid double-slash sword combo.
- **`sword-power`** (32 frames): **Special Power Move!** Charges blade with glowing emerald aura, then unleashes a blazing crescent energy shockwave that sweeps across the screen before returning to idle.
- **`jump`** (7 frames): Acrobatic leap jump.
- **🤸 Stunts & Dance**:
  - `F`: Front Flip / `B`: Backflip
  - `U`: Sky Jump (launches off-screen and crashes back down)
  - `L`: Screen Leap (arcs across multi-monitor setup)
  - `D`: Dance (moonwalk, 3D spin, anti-gravity lean, toe stand)

### 2. 🤖 Robot Pet
- **`idle`** (35 frames): Combat robot stance.
- **`kick`** (31 frames): Martial arts kick action, smoothly returning to idle.
- **`punch`** (36 frames): Forward strike punch.
- **`run`** (16 frames): Bipedal sprint cycle.

### 3. 🧬 Cyberpunk Ninja
- **`idle`** (12 frames): Futuristic neon ninja ready stance.
- **`run`** (8 frames): High-speed cyber sprint.
- **`slash`** (10 frames): **Primary Attack!** Rapid neon blade strike.
- **`jump`** (8 frames): Acrobatic high leap.
- **`hurt`** (6 frames): Recoil upon taking a hit.
- **`death`** (10 frames): Dramatic defeat fall.

### 4. 🌿 Moss Knight
- **`idle`** (16 frames): Ancient moss-draped forest guardian breathing stance.
- **`walk`** (8 frames): Heavy armored patrol stroll.
- **`attack`** (8 frames): **Primary Attack!** Sweeping broadsword strike.
- **`jump`** (8 frames): Armored leap.
- **`roll`** (8 frames): **Secondary Action!** Acrobatic dodge roll.
- **`hurt`** (16 frames): Shield guard recoil.
- **`death`** (26 frames): Poetic collapse into the earth.

### 5. 🦾 Mech Bot
- **`idle`** (10 frames): Heavy walking mech ready stance.
- **`march`** (8 frames): Ponderous bipedal mechanical march.
- **`laser`** (10 frames): **Primary Attack!** Blaster cannon discharge.
- **`overheat`** (8 frames): **Secondary Action!** Steam vent cooldown cycle.
- **`shutdown`** (10 frames): Core power down and sleep mode.

### 6. 🏮 Lantern Samurai
- **`idle`** (12 frames): Calm ronin stance holding luminous spirit lantern.
- **`walk`** (8 frames): Disciplined samurai stride.
- **`iaijutsu`** (10 frames): **Primary Attack!** Lightning-fast quick-draw katana slash.
- **`parry`** (6 frames): **Secondary Action!** Deflection guard stance.
- **`death`** (10 frames): Honorable samurai fall.

---

## 📁 Project Structure

```
desktop-pets/
├── images/                           # Source sprite sheets & JSON metadata (all 6 characters)
├── extracted_frames/                 # Extracted 32-bit transparent PNG frames
│   ├── hooded-blade/                 # 512x512 ninja animations
│   ├── robot/                        # 512x384 robot animations
│   ├── cyberpunk-ninja/              # 256x256 cyber ninja animations
│   ├── moss-knight/                  # 256x256 moss knight animations
│   ├── mech-bot/                     # 256x256 mech walker animations
│   └── lantern-samurai/              # 256x256 samurai animations
├── animation-config.json             # Multi-character configuration system
├── src/
│   ├── extractor.js                  # Frame boundary inspector & PNG frame extractor
│   ├── sword-power-fx.js             # Procedural sword aura & crescent shockwave generator
│   └── animation-controller.js       # Reusable Sprite Animation Controller
├── desktop-pet-win/                  # Native Windows Desktop Pet (WPF, .NET 10)
│   ├── DesktopPet.csproj
│   ├── MainWindow.xaml               # Transparent floating pet with context menu & dance notes
│   ├── MainWindow.xaml.cs            # Autonomous roaming, character switching, hotkeys
│   └── MainWindow.Stunts.cs          # Stunt physics, flips, sky jump, dance choreographies
├── web/                              # Interactive Web Studio & Simulator
│   ├── index.html                    # Character dropdown (all 6 characters), action buttons, canvas stage
│   ├── style.css                     # Modern dark theme styles
│   └── app.js                        # Multi-character controller, autonomous roaming, eye health
├── publish.ps1                       # One-click standalone build & packaging script
├── Publish-Standalone.bat            # 1-click standalone executable builder
├── Run-DesktopPet.bat                # 1-click launcher for zero-dependency pet
└── tests/
    └── verify-all.js                 # Automated 6-character verification test suite
```

---

## 🎮 How to Run

### Zero-Dependency Standalone (Runs on ANY Windows PC without .NET)

Run the packaged standalone file directly:
```
publish\DesktopPet.exe
```
Or double-click `Run-DesktopPet.bat`.
This is a self-contained ~164 MB single-file executable that embeds the entire runtime and character frame images. **No .NET installation or external folders required.**

**To re-build the standalone package:**
```powershell
.\publish.ps1
```
This builds `publish\DesktopPet.exe` and packages `release\DesktopPet-Standalone-Win64.zip`.

---

## ⚡ 100% Dynamic Character Addition (Zero Code Updates)

You can add any new character in seconds **without changing a single line of C# or JavaScript code and without recompiling**:

1. **Create Character Folder:**
   Add a new folder in `extracted_frames/`:
   ```
   extracted_frames/<your-character-name>/
   ├── idle/
   │   ├── frame_000.png
   │   └── frame_001.png ...
   ├── run/ (or walk/march/fly)
   │   ├── frame_000.png ...
   ├── attack/ (or any action name like slash, spell, etc.)
   │   └── frame_000.png ...
   └── character.json (OPTIONAL)
   ```

2. **Optional `character.json` Configuration:**
   Place an optional `character.json` inside your character folder to customize behavior:
   ```json
   {
     "name": "Shadow Archer",
     "facing": "right",
     "themeColor": "#8b5cf6",
     "locomotionAnimation": "run",
     "primaryAction": "attack",
     "secondaryAction": "roll",
     "eyeHealthHeader": "🏹 Shadow Archer: Eye Rest Stance",
     "eyeHealthQuote": "Rest your eyes 20 feet into the horizon for 20 seconds! 🍃"
   }
   ```
   *Note: If `character.json` is omitted, intelligent defaults automatically deduce the name, locomotion, facing, actions, and eye break quotes!*

3. **Launch:**
   - **WPF App (`DesktopPet.exe`)**: Automatically scans `extracted_frames/` on launch, registers all frames, updates the right-click `🎭 Switch Character` menu, and configures actions dynamically.
   - **Web Studio**: Run `node src/extractor.js` to auto-discover and update `animation-config.json`. The web dropdown and controls immediately reflect the new character!

**Run from source (developers, requires the .NET 10 SDK):**
```powershell
cd desktop-pet-win
dotnet run
```

**Controls**:
- **Drag**: Click and drag pet anywhere across displays.
- **Double-Click**: Cycle through all available characters.
- **Click**: Trigger primary action (Sword Power / Kick / Slash / Iaijutsu / Laser / Attack).
- **Hotkeys**:
  - `C`: **Cycle Character** (Cycles dynamically through all registered companions)
  - `M`: **Send to Next Display** (Teleport between Laptop and Extended Screen)
  - `Space` or `S`: **Primary Power Action** (Dynamic per character)
  - `A`: **Secondary Action** (Dynamic per character)
  - `J`: **Leap Jump**
  - `F`: **Front Flip** / `B`: **Backflip**
  - `U`: **Sky Jump** – rockets out of the top of the screen and drops back in
  - `L`: **Leap to Other Screen** – huge arc jump from one monitor to the other
  - `D`: **Dance** – moonwalk, spin, anti-gravity lean, groove, "Hee-hee!"
  - `R`: **Locomotion** (Sprint / Walk / March)
  - `I`: **Idle Stance**
  - `Esc`: Exit
- **Right-Click Menu**:
  - 🎭 Switch Character (Dynamically lists all companions with icons)
  - Trigger Actions (Primary Power, Secondary Action, Jump, Stunts & Dance, Locomotion, Idle)
  - 👁️ Eye Health Care Settings (Toggle on/off, Test Alert, 20/30/45 min intervals)
  - Roaming Activity (🌱 Chill & Relaxed / ⚡ Active / 🛑 Sit Still)
  - Frame Rate Presets (12 / 24 / 30 / 48 FPS)
  - Pet Scale (Small 256px / Medium 384px / Original 512px)
  - Always on Top toggle
  - 📺 Send to Next Display (M)
  - Reset to Screen Center

---

### Interactive Web Simulator

1. Start local server:
   ```bash
   node server.js
   ```
2. Open in browser: `http://localhost:3000`
3. Switch between companions using the top dropdown (populated dynamically).
4. Try out actions, keyboard hotkeys (`C`, `Space`, `A`, `J`, `R`, `I`), and customize FPS.

---

### Verification Test Suite

Run the complete verification test suite:
```bash
node tests/verify-all.js
```
Validates:
- Multi-character architecture in `animation-config.json`
- Frame counts and sequences for all 6 companion characters
- 32-bit RGBA transparency and content bounds
- Controller playback and smooth transitions to `idle`
