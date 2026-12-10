using AchievementPlatePlugin.Extensions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace AchievementPlatePlugin.Services;

public readonly record struct CharaCardAnchor(
    Vector2 Position,
    Vector2 Size,
    Vector2 Scale,
    Vector4 LabelTextColor,
    Vector4? LabelShadowColor,
    Vector4 ScoreTextColor,
    Vector4? ScoreShadowColor);

public sealed class CharaCardReader(IGameGui gameGui)
{
    public const string AddonName = "CharaCard";

    // Patch-sensitive CharaCard layout constants
    private const uint JobInfoNodeId = 7;
    private const uint JobLevelTextNodeId = 4;
    private const uint JobNameTextNodeId = 2;
    private const int NameAtkValueIndex = 29;
    private const int WorldAtkValueIndex = 32;

    private static readonly Vector4 DefaultShadowColor = new(0f, 0f, 0f, 0.55f);

    private readonly IGameGui gameGui = gameGui;

    public unsafe bool IsVisible()
    {
        var addon = GetAddon();
        return addon != null && addon->IsVisible;
    }

    public unsafe bool TryReadCharacter(out string playerName, out string worldName)
    {
        playerName = string.Empty;
        worldName = string.Empty;

        var addon = GetAddon();
        if (addon == null) return false;
        if (addon->UldManager.LoadedState != AtkLoadState.Loaded) return false;
        if (addon->AtkValues == null || addon->AtkValuesCount == 0) return false;
        if (NameAtkValueIndex >= addon->AtkValuesCount || WorldAtkValueIndex >= addon->AtkValuesCount) return false;

        playerName = ReadStringFromAtkValue(&addon->AtkValues[NameAtkValueIndex]).Trim();
        worldName = ReadStringFromAtkValue(&addon->AtkValues[WorldAtkValueIndex]).RemoveAfterFirstSpace().Trim();

        return !string.IsNullOrEmpty(playerName) && !string.IsNullOrEmpty(worldName);
    }

    public unsafe bool TryReadAnchor(out CharaCardAnchor anchor)
    {
        anchor = default;

        var addon = GetAddon();
        if (addon == null || !addon->IsVisible) return false;

        var jobNode = addon->GetNodeById(JobInfoNodeId);
        if (jobNode == null || !jobNode->IsVisible()) return false;

        var (pos, size, scale) = GetNodeRect(jobNode);

        var labelTextColor = Vector4.One;
        Vector4? labelShadowColor = DefaultShadowColor;
        var scoreTextColor = Vector4.One;
        Vector4? scoreShadowColor = DefaultShadowColor;

        var componentNode = jobNode->GetAsAtkComponentNode();
        if (componentNode != null && componentNode->Component != null)
        {
            if (TryReadTextNodeColors(componentNode->Component->UldManager.SearchNodeById(JobLevelTextNodeId), out var lvlColor, out var lvlShadow))
            {
                labelTextColor = lvlColor;
                labelShadowColor = lvlShadow;
            }

            if (TryReadTextNodeColors(componentNode->Component->UldManager.SearchNodeById(JobNameTextNodeId), out var jobColor, out var jobShadow))
            {
                scoreTextColor = jobColor;
                scoreShadowColor = jobShadow;
            }
        }

        anchor = new CharaCardAnchor(
            pos,
            size,
            scale,
            labelTextColor,
            labelShadowColor,
            scoreTextColor,
            scoreShadowColor);
        return true;
    }

    private unsafe AtkUnitBase* GetAddon()
    {
        var addonWrapper = gameGui.GetAddonByName(AddonName, 1);
        return addonWrapper.Address == nint.Zero ? null : (AtkUnitBase*)addonWrapper.Address;
    }

    private static unsafe string ReadStringFromAtkValue(AtkValue* value)
    {
        if (value == null || value->Type != AtkValueType.String || value->String.Value == null)
            return string.Empty;

        return Marshal.PtrToStringUTF8((nint)value->String.Value) ?? string.Empty;
    }

    private static unsafe (Vector2 Position, Vector2 Size, Vector2 Scale) GetNodeRect(AtkResNode* node)
    {
        var pos = new Vector2(node->X, node->Y);
        var scale = new Vector2(node->ScaleX, node->ScaleY);
        var current = node->ParentNode;

        while (current != null)
        {
            pos.X = (pos.X * current->ScaleX) + current->X;
            pos.Y = (pos.Y * current->ScaleY) + current->Y;
            scale.X *= current->ScaleX;
            scale.Y *= current->ScaleY;
            current = current->ParentNode;
        }

        var size = new Vector2(node->Width * scale.X, node->Height * scale.Y);
        return (pos, size, scale);
    }

    private static unsafe bool TryReadTextNodeColors(AtkResNode* node, out Vector4 textColor, out Vector4? shadowColor)
    {
        textColor = Vector4.One;
        shadowColor = DefaultShadowColor;

        if (node == null) return false;
        var textNode = node->GetAsAtkTextNode();
        if (textNode == null) return false;

        var c = textNode->TextColor;
        textColor = new Vector4(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);

        // Light text gets a subtle dark shadow; dark text (e.g. parchment plates) stays clean
        var luminance = (0.299f * textColor.X) + (0.587f * textColor.Y) + (0.114f * textColor.Z);
        if (luminance < 0.5f)
        {
            shadowColor = null;
        }
        else
        {
            var e = textNode->EdgeColor;
            shadowColor = e.A > 0
                ? new Vector4(e.R / 255f, e.G / 255f, e.B / 255f, MathF.Min(0.55f, e.A / 255f))
                : DefaultShadowColor;
        }

        return true;
    }
}
