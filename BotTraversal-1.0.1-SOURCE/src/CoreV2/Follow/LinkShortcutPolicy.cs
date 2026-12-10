#nullable disable
using System;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC246 (raid 20261209-230349, the player's request after RC245: teammates should use the links in normal following
    /// too, without breaking the learning and the demonstrations). A follower on the plain NavMesh took the long way: after a
    /// drop it walked 16 s and about 60 m away from the player, the plain way round, and the raid's shadow queries found the
    /// links 30 - 90 % shorter for followers left behind (mostly in and after fights).
    ///
    /// A link shortcut is the existing chase over the links (the BT route to the player that the agent takes over at the
    /// link), asked for one more reason: the plain way reaches the player but the way over the links is clearly shorter.
    /// It is decided after everything the trail owes - a step the player demonstrated is always crossed first, the shortcut
    /// is only asked when nothing is owed - and only on the follower's own following (no fight, no hold, no BT route, the
    /// own logic is the follow logic or none). Only links of the registry that have been proven may carry a shortcut: never a
    /// live demonstration, a trail step, a leg chain or lane, a trial link that still needs its proofs, or a link a bot failed
    /// in this raid - so the demonstrations, the learning store's counts and the trial proofs are what they were.
    /// Once under way the shortcut is kept with a looser bound (no flapping), ends after <see cref="HoldSeconds"/>, and a
    /// follower waits <see cref="CooldownSeconds"/> before the next one. Pure, offline-testable.
    /// </summary>
    internal static class LinkShortcutPolicy
    {
        internal const string Reason = "linksShorter";
        internal const float MinLeaderMetres = 8f;
        internal const float MinSavedMetres = 15f, MaxRatio = 0.7f;
        internal const float KeepSavedMetres = 8f, KeepRatio = 0.85f;
        internal const float MaxEntryMetres = 40f;
        internal const float CheckSeconds = 1f, CooldownSeconds = 5f, HoldSeconds = 12f;

        /// <summary>The follower's own logic lets BT route it: the follow logic, no logic, or none that can be read.</summary>
        internal static bool LogicAllows(string logic)
            => logic == null || string.Equals(logic, OwnLogicPolicy.Follow, StringComparison.Ordinal) ||
               string.Equals(logic, OwnLogicPolicy.Native, StringComparison.Ordinal) || string.Equals(logic, OwnLogicPolicy.Unknown, StringComparison.Ordinal);

        /// <summary>Why the follower's state does not allow a shortcut now (null: it does). The trail's owed step comes first.</summary>
        internal static string StateRefusal(bool enabled, bool owed, bool fighting, string hold, bool btRoute, bool agentBusy,
            string logic, float leaderPlanar, bool cooling)
        {
            if (!enabled) return "off";
            if (owed) return "owed";
            if (fighting) return "fight";
            if (hold != null) return "hold";
            if (btRoute) return "btRoute";
            if (agentBusy) return "agentBusy";
            if (!LogicAllows(logic)) return "ownLogic";
            if (float.IsNaN(leaderPlanar) || leaderPlanar < MinLeaderMetres) return "leaderNear";
            if (cooling) return "cooling";
            return null;
        }

        /// <summary>
        /// Why the two routes do not make a shortcut (null: they do). <paramref name="entryAlong"/> is the route's length to its
        /// first link (NaN: no link on it); <paramref name="keeping"/>: a shortcut under way is kept with the looser bound.
        /// </summary>
        internal static string RouteRefusal(bool plainComplete, float plain, bool linkComplete, float link, float entryAlong, bool keeping)
        {
            if (!plainComplete || !Finite(plain)) return "plainPartial";   // the existing chase's own reason
            if (!linkComplete || !Finite(link)) return "noLinkRoute";
            if (!Finite(entryAlong)) return "noLink";
            float saved = plain - link;
            float minSaved = keeping ? KeepSavedMetres : MinSavedMetres, ratio = keeping ? KeepRatio : MaxRatio;
            if (saved < minSaved || link > plain * ratio) return "notShorter";
            if (!keeping && entryAlong > MaxEntryMetres) return "linkFar";
            return null;
        }

        /// <summary>A link of the registry, kept from raid to raid (not a demonstration, trail step, lane, leg chain or gap of this raid).</summary>
        internal static bool RegistryLink(int id) => id > 0 && id < LegChainPolicy.IdBase;

        /// <summary>Why this link may not carry a shortcut (null: it may).</summary>
        internal static string LinkRefusal(int id, bool published, bool trial, bool failedThisRaid)
        {
            if (!RegistryLink(id)) return "notRegistry";
            if (!published) return "notPublished";
            if (trial) return "trial";
            if (failedThisRaid) return "failedThisRaid";
            return null;
        }

        /// <summary>A crossing result that takes a link off the shortcuts for the raid (anything but a full crossing).</summary>
        internal static bool FailsLink(string outcome) => !string.Equals(outcome, "crossed", StringComparison.Ordinal);

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
