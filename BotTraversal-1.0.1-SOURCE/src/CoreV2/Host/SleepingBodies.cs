#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC223 pure rules. Raid 20261205-162505 (a mod that puts far bots to sleep was on): an idle bot 378 m from the
    /// player passed from one end of a Climb link to the other in 1.5 s (44 m around on the NavMesh); the physical leak scan
    /// called it a leak and cooled that bot's links. A body whose GameObject is off is moved by the mod that put it to sleep
    /// (it simulates the bot and puts the body back where the bot is now) - it did not walk over the link. RC219 already
    /// leaves such a body alone for crossings; the leak scan now does too: a body asleep now, or asleep at any scan since a
    /// little before its track began, explains the move.
    /// </summary>
    internal static class SleepLeakPolicy
    {
        /// <summary>A body woken this long before its track began may still be put back by the mod that woke it.</summary>
        internal const float WakeGraceSeconds = 3f;
        internal const int MaxEvents = 20;

        /// <summary>The body slept during the move (or just before it): not a leak.</summary>
        internal static bool Explains(bool asleepNow, float lastAsleepAt, float trackAt)
            => asleepNow || (lastAsleepAt >= 0f && lastAsleepAt >= trackAt - WakeGraceSeconds);

        /// <summary>A body is asleep when its GameObject is off (whichever mod turned it off).</summary>
        internal static bool Asleep(bool hasGameObject, bool activeInHierarchy) => hasGameObject && !activeInHierarchy;

        internal static bool WriteEvent(int written) => written < MaxEvents;
    }

    /// <summary>RC223: when each body was last seen asleep by the physical leak scan, and the leaks that sleep explained.</summary>
    internal static class SleepingBodies
    {
        private static readonly Dictionary<int, float> LastAsleep = new Dictionary<int, float>();
        internal static int AsleepSeen, Explained, Events;

        /// <summary>Notes the body's state at this scan; true while it is asleep.</summary>
        internal static bool Note(Player p, float now)
        {
            if (p == null) return false;
            bool asleep = SleepLeakPolicy.Asleep(p.gameObject != null, p.gameObject != null && p.gameObject.activeInHierarchy);
            if (asleep)
            {
                if (!LastAsleep.ContainsKey(p.Id)) AsleepSeen++;
                LastAsleep[p.Id] = now;
            }
            return asleep;
        }

        internal static float LastAsleepAt(int id) => LastAsleep.TryGetValue(id, out float t) ? t : -1f;

        internal static void NoteExplained(BotOwner bot, int edgeId, bool asleepNow, float sinceAsleep, float elapsed, float straight, float baseline)
        {
            Explained++;
            if (!SleepLeakPolicy.WriteEvent(Events)) return;
            Events++;
            V2Log.Event("v2.leak.asleep", bot, new
            {
                edgeId, asleepNow, sinceAsleep = Math.Round(sinceAsleep, 2), elapsed = Math.Round(elapsed, 2),
                straight = Math.Round(straight, 2), baseline = Math.Round(baseline, 2)
            });
        }

        internal static void ResetRaid()
        {
            LastAsleep.Clear();
            AsleepSeen = Explained = Events = 0;
        }

        internal static object Summary() => new { asleepSeen = AsleepSeen, explained = Explained, events = Events };
    }
}
