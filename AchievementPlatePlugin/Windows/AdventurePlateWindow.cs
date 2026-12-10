using AchievementPlatePlugin.Extensions;
using AchievementPlatePlugin.Services;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using System;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace AchievementPlatePlugin.Windows;

public sealed class AdventurePlateWindow : Window, IDisposable
{
    private const uint TrophyIconId = 60404;
    private const float ExtraRightWidth = 100f;
    private const float TargetIconHeight = 38f;
    private const string HeaderLabelText = "ACHIEVEMENTS";

    private sealed record LookupState((string Name, string World) Key, AchievementLookupResult? Result, bool IsLoading);

    private readonly AchievementService achievementService;
    private readonly CharaCardReader charaCardReader;
    private readonly IPluginLog log;
    private readonly IFontHandle scoreFontHandle;
    private readonly IFontHandle labelFontHandle;
    private readonly ISharedImmediateTexture trophyTexture;

    private CancellationTokenSource? lookupCts;
    private volatile LookupState? lookupState;
    private CharaCardAnchor? currentAnchor;

    public AdventurePlateWindow(
        AchievementService achievementService,
        CharaCardReader charaCardReader,
        ITextureProvider textureProvider,
        IPluginLog log,
        IFontHandle scoreFontHandle,
        IFontHandle labelFontHandle)
        : base("Adventure Plate Window###AdventurePlateWindow")
    {
        this.achievementService = achievementService;
        this.charaCardReader = charaCardReader;
        this.log = log;
        this.scoreFontHandle = scoreFontHandle;
        this.labelFontHandle = labelFontHandle;
        this.trophyTexture = textureProvider.GetFromGameIcon(new GameIconLookup(TrophyIconId));

        IsClickthrough = true;
        DisableWindowSounds = true;

        Flags = ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.NoBackground
            | ImGuiWindowFlags.NoTitleBar
            | ImGuiWindowFlags.NoResize
            | ImGuiWindowFlags.NoScrollbar
            | ImGuiWindowFlags.NoScrollWithMouse
            | ImGuiWindowFlags.NoFocusOnAppearing
            | ImGuiWindowFlags.NoBringToFrontOnFocus;
        Size = new Vector2(320, 56);
        SizeCondition = ImGuiCond.Always;
        PositionCondition = ImGuiCond.Always;
    }

    public void Dispose()
    {
        ResetValues();
    }

    public override void PreDraw()
    {
        if (!charaCardReader.TryReadAnchor(out var anchor))
        {
            currentAnchor = null;
            return;
        }

        currentAnchor = anchor;
        Position = new Vector2(MathF.Round(anchor.Position.X), MathF.Round(anchor.Position.Y));
        Size = new Vector2(
            MathF.Ceiling(anchor.Size.X + (ExtraRightWidth * anchor.Scale.X)),
            MathF.Ceiling(anchor.Size.Y));
    }

    public override void Draw()
    {
        var anchor = currentAnchor;
        var state = lookupState;
        if (anchor == null || state == null)
            return;

        bool isHovered;
        using (ImRaii.PushColor(ImGuiCol.WindowBg, Vector4.Zero))
        using (ImRaii.PushStyle(ImGuiStyleVar.WindowBorderSize, 0f))
        using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero))
        {
            isHovered = RenderAchievementBadge(anchor.Value, state);
        }

        if (isHovered)
        {
            RenderTooltip(state);
        }
    }

    public void OnCharaCardUpdated()
    {
        if (!charaCardReader.TryReadCharacter(out var playerName, out var worldName))
            return;

        var key = (playerName, worldName);
        if (lookupState?.Key == key)
            return;

        log.Debug($"Adventurer Plate Found: {playerName} ({worldName})");

        lookupCts?.Cancel();
        lookupCts?.Dispose();
        lookupCts = new CancellationTokenSource();

        lookupState = new LookupState(key, Result: null, IsLoading: true);
        _ = LookupAndSetScoreAsync(key, lookupCts.Token);
    }

    public void ResetValues()
    {
        lookupCts?.Cancel();
        lookupCts?.Dispose();
        lookupCts = null;
        lookupState = null;
        currentAnchor = null;
    }

    private async Task LookupAndSetScoreAsync((string Name, string World) key, CancellationToken cancellationToken)
    {
        try
        {
            log.Debug($"Lookup start for {key.Name} ({key.World})");

            var result = await achievementService
                .GetTotalAchievementPointsAsync(key.Name, key.World, cancellationToken)
                .ConfigureAwait(false);

            if (!cancellationToken.IsCancellationRequested && lookupState?.Key == key)
            {
                lookupState = new LookupState(key, result, IsLoading: false);
            }
        }
        catch (OperationCanceledException)
        {
            // Plate was closed or switched to another character
        }
        catch (Exception ex)
        {
            log.Error($"Lookup failed for {key.Name} ({key.World}): {ex}");
            if (!cancellationToken.IsCancellationRequested && lookupState?.Key == key)
            {
                lookupState = new LookupState(
                    key,
                    new AchievementLookupResult(AchievementLookupStatus.Unavailable),
                    IsLoading: false);
            }
        }
    }

    private bool RenderAchievementBadge(CharaCardAnchor anchor, LookupState state)
    {
        var scale = anchor.Scale;
        var trophyWrap = trophyTexture.GetWrapOrEmpty();
        var aspect = trophyWrap.Height > 0 ? (float)trophyWrap.Width / trophyWrap.Height : 1f;
        var iconSize = new Vector2(TargetIconHeight * aspect, TargetIconHeight) * scale;

        var scoreText = state.IsLoading
            ? new string('.', ((int)(ImGui.GetTime() * 2.5) % 3) + 1)
            : state.Result switch
            {
                { Status: AchievementLookupStatus.Found, Points: not null } => state.Result.Value.Points.FormatWithCommas(),
                { Status: AchievementLookupStatus.Private } => "Private",
                _ => "—",
            };

        var windowPos = ImGui.GetWindowPos();
        var windowSize = ImGui.GetWindowSize();
        var rightPadding = 8f * scale.X;
        var iconTextGap = -2f * scale.X;
        var useFontScale = MathF.Abs(scale.Y - 1f) > 0.01f;

        var labelSize = MeasureText(labelFontHandle, HeaderLabelText, scale.Y, useFontScale);
        var scoreSize = MeasureText(scoreFontHandle, scoreText, scale.Y, useFontScale);

        var textColumnWidth = MathF.Max(labelSize.X, scoreSize.X);
        var totalWidth = iconSize.X + iconTextGap + textColumnWidth;
        var blockStartX = MathF.Round(MathF.Max(0f, windowSize.X - totalWidth - rightPadding));

        // Draw trophy icon on the left of the text stack, matching the Job icon size & vertical position
        var iconY = MathF.Round(MathF.Max(0f, ((windowSize.Y - iconSize.Y) * 0.5f) - (3f * scale.Y)));
        ImGui.SetCursorPos(new Vector2(blockStartX, iconY));
        ImGui.Image(trophyWrap.Handle, iconSize);

        // Stack "ACHIEVEMENTS" above the score (left-aligned with each other, matching the job level / job name baselines)
        var textStartX = MathF.Round(blockStartX + iconSize.X + iconTextGap);
        var lineGap = -6f * scale.Y;
        var textBlockHeight = labelSize.Y + lineGap + scoreSize.Y;
        var topY = MathF.Round(MathF.Max(0f, ((windowSize.Y - textBlockHeight) * 0.5f) - (3f * scale.Y)));

        DrawTextWithFont(labelFontHandle, new Vector2(textStartX, topY), HeaderLabelText, anchor.LabelTextColor, anchor.LabelShadowColor, scale.Y, useFontScale);
        DrawTextWithFont(scoreFontHandle, new Vector2(textStartX, MathF.Round(topY + labelSize.Y + lineGap)), scoreText, anchor.ScoreTextColor, anchor.ScoreShadowColor, scale.Y, useFontScale);

        // Check hover rect without breaking clickthrough
        var badgeMin = windowPos + new Vector2(blockStartX, MathF.Min(iconY, topY));
        var badgeMax = windowPos + new Vector2(blockStartX + totalWidth, MathF.Max(iconY + iconSize.Y, topY + textBlockHeight));
        return ImGui.IsMouseHoveringRect(badgeMin, badgeMax, false);
    }

    private static void RenderTooltip(LookupState state)
    {
        using var tooltip = ImRaii.Tooltip();

        if (state.IsLoading)
        {
            ImGui.TextUnformatted("Fetching achievements from Lodestone...");
            return;
        }

        switch (state.Result)
        {
            case { Status: AchievementLookupStatus.Found } result:
                ImGui.TextUnformatted($"Achievement Points: {result.Points.FormatWithCommas()}");
                if (result.TotalAchievements.HasValue)
                {
                    ImGui.TextUnformatted($"Achievements Earned: {result.TotalAchievements.FormatWithCommas()}");
                }

                if (!string.IsNullOrEmpty(result.LatestAchievementName))
                {
                    var dateSuffix = result.LatestAchievementDate.HasValue
                        ? $" ({result.LatestAchievementDate.Value:MMM d, yyyy})"
                        : string.Empty;
                    ImGui.Separator();
                    ImGui.TextUnformatted($"Latest: {result.LatestAchievementName}{dateSuffix}");
                }

                break;

            case { Status: AchievementLookupStatus.Private }:
                ImGui.TextUnformatted("This character's Lodestone achievements are set to private.");
                break;

            default:
                ImGui.TextUnformatted("Unable to load achievements from Lodestone.");
                break;
        }
    }

    private static Vector2 MeasureText(IFontHandle fontHandle, string text, float scaleY, bool useFontScale)
    {
        using var font = fontHandle.Available ? fontHandle.Push() : null;
        if (useFontScale) ImGui.SetWindowFontScale(scaleY);
        var size = ImGui.CalcTextSize(text);
        if (useFontScale) ImGui.SetWindowFontScale(1f);
        return size;
    }

    private static void DrawTextWithFont(
        IFontHandle fontHandle,
        Vector2 pos,
        string text,
        Vector4 textColor,
        Vector4? shadowColor,
        float scaleY,
        bool useFontScale)
    {
        using var font = fontHandle.Available ? fontHandle.Push() : null;
        if (useFontScale) ImGui.SetWindowFontScale(scaleY);

        var snapped = new Vector2(MathF.Round(pos.X), MathF.Round(pos.Y));
        if (shadowColor.HasValue)
        {
            ImGui.SetCursorPos(snapped + new Vector2(1f, 1f));
            ImGui.TextColored(shadowColor.Value, text);
        }

        ImGui.SetCursorPos(snapped);
        ImGui.TextColored(textColor, text);

        if (useFontScale) ImGui.SetWindowFontScale(1f);
    }
}
