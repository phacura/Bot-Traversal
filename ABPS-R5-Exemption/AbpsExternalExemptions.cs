using System;
using System.Collections.Generic;
using EFT;

namespace BotPlacementSystemClient;

/// <summary>
/// R5: external exemption list. Another mod (for example Bot Traversal's F12 test tools) registers the profile id of
/// a bot it spawned and manages itself; ABPS then never despawns that bot ("Enable Despawning", furthest-bot cleanup)
/// and never counts it as one of its own wave bots. Registration is by profile id, so it can be made before the bot
/// exists. Other mods reach it by reflection, with no build-time reference:
/// <c>BotPlacementSystemClient.AbpsExternalExemptions.Register(string profileId)</c>.
/// Thread-safe; ids stay registered until Unregister or Clear (raid end).
/// </summary>
public static class AbpsExternalExemptions
{
    private static readonly HashSet<string> Ids = new(StringComparer.Ordinal);
    private static readonly object Gate = new();

    /// <summary>Exempt the bot with this profile id from ABPS despawning.</summary>
    public static void Register(string profileId)
    {
        if (string.IsNullOrEmpty(profileId)) return;
        lock (Gate) Ids.Add(profileId);
    }

    public static void Unregister(string profileId)
    {
        if (string.IsNullOrEmpty(profileId)) return;
        lock (Gate) Ids.Remove(profileId);
    }

    public static void Clear()
    {
        lock (Gate) Ids.Clear();
    }

    public static bool IsExempt(string profileId)
    {
        if (string.IsNullOrEmpty(profileId)) return false;
        lock (Gate) return Ids.Count > 0 && Ids.Contains(profileId);
    }

    public static bool IsExempt(BotOwner bot) => bot != null && IsExempt(bot.ProfileId);

    public static bool IsExempt(Player player) => player != null && IsExempt(player.ProfileId);

    public static int Count
    {
        get { lock (Gate) return Ids.Count; }
    }
}
