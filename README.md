# Achievement Plate

<p align="center">
  <img src="images/icon.png" alt="Achievement Plate Icon" width="128" />
</p>

A Final Fantasy XIV [Dalamud](https://dalamud.dev) plugin that automatically looks up a character's total achievement points from the Lodestone and displays them natively on their Adventurer Plate.

## Features

- **Native FFXIV Styling:** Uses the game's built-in `MiedingerMid` and `Jupiter` fonts and automatically reads each Adventurer Plate's native text colors to match light, dark, and custom plate themes.
- **Layout & Scale Aware:** Anchors directly to the Adventurer Plate's job info node, automatically adapting to portrait-left/portrait-right layouts and HUD scaling.
- **Smart Caching & Privacy Handling:** Caches lookups for 1 hour to minimize Lodestone requests, shows a loading indicator while fetching, and displays `Private` when a character's Lodestone achievements are set to private.
- **Global Support:** Works for NA, EU, JP, and OCE characters.

## Building

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- XIVLauncher / XIVLauncher.Core with Dalamud installed (if installed in a non-default location, set the `DALAMUD_HOME` environment variable to your `Hooks/dev/` directory)

### Build Command

```bash
dotnet build AchievementPlatePlugin/AchievementPlatePlugin.csproj -c Release
```

## Installing as a Dev Plugin

1. Open `/xlsettings` in-game and go to the **Experimental** tab.
2. Add the path to `AchievementPlatePlugin/bin/Debug/AchievementPlatePlugin.dll` (or `Release`) under **Dev Plugin Locations**.
3. Open `/xlplugins` → **Dev Tools** → **Installed Dev Plugins** and enable **Achievement Plate**.
4. Open any Adventurer Plate to see their achievement score.

## License

See [LICENSE.md](LICENSE.md).
