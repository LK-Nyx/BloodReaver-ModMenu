# Blood Reaver Mod Menu

A standalone BepInEx 6 plugin for **Blood Reaver** — in-game mod menu with godmode, noclip, UFO flight, perks & blessings, wave skip, and more.

**Built entirely with MonoMod RuntimeDetour** (zero Harmony patches). All game modifications use the game's own API methods where possible.

## Features

| Category | Feature | Method |
|----------|---------|--------|
| **Immortality** | Godmode (take zero damage) | MonoMod hook on `PlayerHealth.TakeDamage` — returns `true` to skip damage |
| **HP Override** | Configurable max health (50K–5M) | MonoMod hook on `Health.get_MaxHealth` — player-only via `is PlayerHealth` |
| **Flight** | NoClip (walk through walls) | Disables CharacterController + Rigidbody gravity + PlayerMovement; WASD + controller stick movement |
| **Flight** | UFO (free fly + mouse look) | Same as NoClip + mouse rotation, camera-relative movement |
| **Perks** | Spawn blessings from `SceneConsole` (Fire Sale, Warding, Max Ammo, Smite, 2x, Insta-Kill, Dmg Barriers) | Uses `SceneConsole.instance` fields + `AgentDropManager.ForceSpawn()` |
| **Money** | Add blood bucks (5K–1M) | Calls `BloodBucksBank.GainBucksDebug()` |
| **Ammo** | Infinite ammo toggle / refill stash | Toggles `Gun.usingAmmo` / calls `Gun.RefillStash()` |
| **Doors** | Open all doors instantly | Calls `DoorInteractable.FinishOpen()` on all instances |
| **Rounds** | Force next wave (round skip) | Calls `WaveManager.NewWave()` |
| **Speed** | Custom movement speed multiplier | Calls `StatArray.ChangeStatValue("MovementSpeed", ...)` |
| **Damage** | Custom damage multiplier | Config file value, applied via the TakeDamage hook |
| **Time** | Time scale slider (0.1x–5x) | `Time.timeScale` |
| **Spawning** | Stop enemy spawning toggle | Uses `SceneConsole.StopSpawning` |
| **Config** | Hot-reloadable `game_config.json` | FileSystemWatcher, auto-applies on save |
| **Console** | In-game command line | Text field + Execute button |

## Installation

### Requirements
- Blood Reaver (Steam)
- BepInEx 6 (x86_64 variant) — [download](https://github.com/BepInEx/BepInEx/releases)

### Steps

1. **Install BepInEx 6**
   ```
   Extract BepInEx_x86_64.zip into BloodReaver game folder
   Verify: BloodReaver/BepInEx/core/BepInEx.Core.dll exists
   ```

2. **Add Steam launch option** (required for Proton/Linux)
   ```
   WINEDLLOVERRIDES="winhttp=n,b" %command%
   ```

3. **Install the mod**
   ```
   Copy bin/BRConfigBootstrap.dll → BloodReaver/BepInEx/plugins/
   ```

4. **Launch the game** — press **F1** to open the menu

### Configuration

Auto-creates `BloodReaver/BloodReaver_Data/StreamingAssets/game_config.json` on first launch:

```json
{
  "overrideHealth": 0,
  "startingMoney": 0,
  "speedMultiplier": 1.0,
  "damageMultiplier": 1.0
}
```

Edit while the game is running → hot-reloaded automatically (200ms debounce).

## Building from Source

### Prerequisites
- .NET SDK 8+ (`dotnet` CLI)
- Blood Reaver installed
- BepInEx 6 installed in game folder

### Build

1. **Update `BRConfigBootstrap.csproj`** — replace all `path/to/BloodReaver/` with your actual game path

2. **Build with dotnet**
   ```bash
   dotnet build -c Release
   ```

3. **Output**: `bin/Release/net48/BRConfigBootstrap.dll`

### Alternative: Mono + nostdlib (Linux)

If dotnet SDK is unavailable, use the Mono C# compiler directly:

```bash
mcs -target:library -nostdlib \
  -out:BRConfigBootstrap.dll \
  -r:path/to/BloodReaver_Data/Managed/mscorlib.dll \
  -r:path/to/BloodReaver_Data/Managed/System.dll \
  -r:path/to/BloodReaver_Data/Managed/System.Core.dll \
  -r:path/to/BloodReaver_Data/Managed/netstandard.dll \
  -r:path/to/BloodReaver_Data/Managed/UnityEngine.dll \
  -r:path/to/BloodReaver_Data/Managed/UnityEngine.CoreModule.dll \
  -r:path/to/BloodReaver_Data/Managed/UnityEngine.TextRenderingModule.dll \
  -r:path/to/BloodReaver_Data/Managed/UnityEngine.JSONSerializeModule.dll \
  -r:path/to/BloodReaver_Data/Managed/UnityEngine.IMGUIModule.dll \
  -r:path/to/BloodReaver_Data/Managed/UnityEngine.InputLegacyModule.dll \
  -r:path/to/BloodReaver_Data/Managed/UnityEngine.PhysicsModule.dll \
  -r:path/to/BloodReaver_Data/Managed/Assembly-CSharp.dll \
  -r:path/to/BloodReaver_Data/Managed/Mirror.dll \
  -r:path/to/BloodReaver/BepInEx/core/MonoMod.RuntimeDetour.dll \
  -r:path/to/BloodReaver/BepInEx/core/MonoMod.Utils.dll \
  src/BRConfigBootstrap.cs
```

This produces a library that still needs the `BaseUnityPlugin` base class patched in. Use the included `cecil-patcher/` (see below) or reference `BepInEx.Unity.Mono.dll` directly in the csproj.

### Cecil Patcher (for -nostdlib builds)

When compiling with `-nostdlib` and game assemblies, the compiler cannot resolve `BepInEx.Unity.Mono.BaseUnityPlugin` due to mscorlib version conflicts. A Mono.Cecil post-processing step adds the inheritance and `[BepInPlugin]` attribute:

```bash
dotnet run --project cecil-patcher/ -- input.dll output.dll
```

The patcher is in `cecil-patcher/Program.cs`. It:
1. Opens the compiled DLL with Mono.Cecil
2. Changes `BRConfigBootstrap` base class from `MonoBehaviour` to `BepInEx.Unity.Mono.BaseUnityPlugin`
3. Adds `[BepInPlugin("dev.kittens.bloodreaver.config", "...", "1.0.0")]`
4. Writes the patched DLL

## Technical Architecture

### Why MonoMod, not Harmony?

BepInEx 6 ships `0Harmony20.dll` (HarmonyX) which **silently fails** to apply patches in some Unity 6 games — patches log "loaded!" but never execute. `MonoMod.RuntimeDetour` is pre-bundled in BepInEx 6 and works reliably.

### Hook Structure

```
Health.get_MaxHealth ──→ OnMaxHP(Func<Health,float> orig, Health self)
                            ↓
                   if (overrideHealth > 0 && self is PlayerHealth)
                       return overrideHealth
                   else
                       return orig(self)

PlayerHealth.TakeDamage ──→ OnDamage(Func<PlayerHealth,DamageData,bool> orig, ...)
                               ↓
                      if (godmode) return true   // skip original = no damage
                      else return orig(self, d)
```

### GC Root Requirement

MonoMod `Hook` instances **must** be stored in **static fields**. Without a root reference, the GC collects them after 1–2 frames and the hook silently stops working.

```csharp
private static Hook _hookMaxHP;  // ✅ static = GC root
private static Hook _hookGod;    // ✅ static = GC root
```

### UI Rendering

Uses Unity's built-in `OnGUI()` with `IMGUI` (`GUI.Window`, `GUILayout`). No external UI libraries. The menu pauses the game (`Time.timeScale = 0`) while open.

### Input

- Keyboard: `Input.GetKeyDown(KeyCode.F1)` for toggle
- Controller: `Input.GetAxis("Horizontal/Vertical")` for flight movement
- `Input.GetButton("Jump")` / `Input.GetButton("Fire3")` for up/down in flight
- Mouse: `Input.GetAxis("Mouse X/Y")` for UFO camera look

## Menu Structure

| Tab | Contents |
|-----|----------|
| **Player** | Godmode toggle, NoClip/UFO toggles, Heal, HP override presets (50K/500K/Vanilla), Speed slider, Money buttons |
| **Combat** | Damage multiplier slider, Infinite ammo toggle, Refill ammo, Perks & Blessings spawn list (Fire Sale, Warding, Max Ammo, Smite, 2x, Insta-Kill, Dmg Barriers via SceneConsole) |
| **World** | Force Next Wave, Open All Doors, Stop Enemy Spawning toggle, Time scale slider |
| **Config** | Reload config, command line text field, command reference |

## Commands

All commands are available through the Config tab's text field:

| Command | Description |
|---------|-------------|
| `godmode` | Toggle invincibility |
| `ufo` | Toggle free flight mode |
| `noclip` | Toggle walk-through-walls |
| `money N` | Add N blood bucks |
| `ammo` | Refill ammo stash |
| `doors` | Open all doors |
| `heal` | Refill health |
| `round` | Force next wave |
| `speed N` | Set movement speed |
| `time N` | Set time scale (0.1–10) |
| `reload` | Reload config file |

## Key Bindings

| Key | Action |
|-----|--------|
| **F1** | Toggle menu (pauses game) |
| **W/A/S/D** | Flight movement (NoClip/UFO) |
| **Space / Shift** | Fly up / down |
| **Mouse** | UFO camera look |

Controller: left stick for movement, triggers/bumpers for up/down.

## Files

```
BloodReaver/
├── BepInEx/
│   └── plugins/
│       └── BRConfigBootstrap.dll       ← the mod
└── BloodReaver_Data/
    └── StreamingAssets/
        └── game_config.json            ← auto-created, hot-reloadable
```

## License

MIT — do whatever you want with it.
