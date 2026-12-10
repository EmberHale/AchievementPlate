using AchievementPlatePlugin.Services;
using AchievementPlatePlugin.Windows;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace AchievementPlatePlugin;

public sealed class AchievementPlatePlugin : IDalamudPlugin
{
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    public readonly WindowSystem WindowSystem = new(nameof(AchievementPlatePlugin));

    private readonly AdventurePlateWindow adventurePlateWindow;
    private readonly AchievementService achievementService;
    private readonly CharaCardReader charaCardReader;
    private readonly IFontHandle scoreFontHandle;
    private readonly IFontHandle labelFontHandle;

    public AchievementPlatePlugin()
    {
        // Register native FFXIV fonts at their exact 1:1 native bitmap sizes (no resampling blur)
        scoreFontHandle = PluginInterface.UiBuilder.FontAtlas.NewGameFontHandle(new GameFontStyle(GameFontFamilyAndSize.Jupiter23));
        labelFontHandle = PluginInterface.UiBuilder.FontAtlas.NewGameFontHandle(new GameFontStyle(GameFontFamilyAndSize.MiedingerMid14));

        // Services
        charaCardReader = new CharaCardReader(GameGui);
        achievementService = new AchievementService(Log);

        // Windows
        adventurePlateWindow = new AdventurePlateWindow(
            achievementService,
            charaCardReader,
            TextureProvider,
            Log,
            scoreFontHandle,
            labelFontHandle);
        WindowSystem.AddWindow(adventurePlateWindow);

        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;

        // Register Addon Lifecycle Listeners
        AddonLifecycle.RegisterListener(AddonEvent.PostSetup, CharaCardReader.AddonName, OnCharaCardOpen);
        AddonLifecycle.RegisterListener(AddonEvent.PostRequestedUpdate, CharaCardReader.AddonName, OnCharaCardUpdate);
        AddonLifecycle.RegisterListener(AddonEvent.PostRefresh, CharaCardReader.AddonName, OnCharaCardUpdate);
        AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, CharaCardReader.AddonName, OnCharaCardClose);

        // If an Adventurer Plate is already open when the plugin loads, attach immediately
        if (charaCardReader.IsVisible())
        {
            adventurePlateWindow.IsOpen = true;
            adventurePlateWindow.OnCharaCardUpdated();
        }
    }

    private void OnCharaCardOpen(AddonEvent type, AddonArgs args)
    {
        adventurePlateWindow.IsOpen = true;
        adventurePlateWindow.OnCharaCardUpdated();
    }

    private void OnCharaCardUpdate(AddonEvent type, AddonArgs args)
    {
        adventurePlateWindow.OnCharaCardUpdated();
    }

    private void OnCharaCardClose(AddonEvent type, AddonArgs args)
    {
        adventurePlateWindow.IsOpen = false;
        adventurePlateWindow.ResetValues();
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;

        WindowSystem.RemoveAllWindows();

        adventurePlateWindow.Dispose();
        achievementService.Dispose();

        AddonLifecycle.UnregisterListener(OnCharaCardOpen, OnCharaCardUpdate, OnCharaCardClose);

        scoreFontHandle.Dispose();
        labelFontHandle.Dispose();
    }
}
