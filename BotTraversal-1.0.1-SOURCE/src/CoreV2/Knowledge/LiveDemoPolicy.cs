#nullable disable
using System;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC182 live demonstrations (the user, 2026-11-24: "can my demonstration be published the moment I make it?"). Up to
    /// RC181 a crossing the player demonstrated reached the general bots only at the next raid's import. Now each
    /// demonstration, once its learned record exists and the learning audit had its say, goes through the same importer,
    /// validator and publish gate as at the raid start and is published at once (a trial link: no bot has crossed it yet),
    /// and Core v2 keeps its own record of it in Data/CoreV2 (the candidate store, outcome "demonstrated"). Pure.
    /// </summary>
    internal static class LiveDemoPolicy
    {
        /// <summary>Link numbers of the raid's live demonstrations: after the leg chains (700000), before the trail (1000000).</summary>
        internal const int IdBase = 800000;
        internal const int MaxPerRaid = 60;

        /// <summary>A demonstration is read this long after it was registered (its record and the audit), and given up on
        /// after <see cref="RecordWaitSeconds"/> without a record; demonstrations older than <see cref="KeepSeconds"/> are not read.</summary>
        internal const float SettleSeconds = 3f, RecordWaitSeconds = 15f, KeepSeconds = 60f;

        internal const string Wait = "wait", Held = "held", NoRecord = "noRecord";

        internal static int Id(int n) => IdBase + Math.Max(1, n);

        internal static bool IsLive(int id) => id > IdBase && id < IdBase + 100000;

        /// <summary>Null: read it now; "wait": later; otherwise why it is not published (held by the audit, no record).</summary>
        internal static string Ready(float ageSeconds, bool held, bool hasRecord)
        {
            if (float.IsNaN(ageSeconds) || ageSeconds < SettleSeconds) return Wait;
            if (held) return Held;
            if (!hasRecord) return ageSeconds < RecordWaitSeconds ? Wait : NoRecord;
            return null;
        }

        /// <summary>RC183: refused demonstrations kept as legs of a leg chain (LegChainPolicy), at most this many a raid.</summary>
        internal const int MaxLegs = MaxPerRaid;

        internal static bool LegRoom(int kept) => kept < MaxLegs;

        /// <summary>RC184: why the legacy side holds a demonstration's record (FollowerLeaderTrailBridge.LeaderEpisodeHoldReason).</summary>
        internal const string HoldAudit = "audit", HoldDisproof = "disproof", HoldDisabled = "disabled";

        internal const string LegOnlyReason = "legOnly";

        /// <summary>
        /// RC184 (raid 20261124-130754: three Climb + drop demonstrations off a box top, 0 live chains - every drop was "held"):
        /// the legacy learner disables a drop whose top is off the NavMesh, which is just what makes it the second leg of a
        /// chain. A record the learner disabled is read as a leg only (never published on its own); the audit's and the raid's
        /// disproof holds still stop the demonstration.
        /// </summary>
        internal static bool LegOnly(string hold) => hold == HoldDisabled;

        /// <summary>RC184: the hold stops the demonstration ("held").</summary>
        internal static bool Blocks(string hold) => !string.IsNullOrEmpty(hold) && !LegOnly(hold);

        /// <summary>Room for one more this raid.</summary>
        internal static bool Room(int handled) => handled < MaxPerRaid;

        /// <summary>The key a live demonstration is kept and counted under: its record's, else a key of its place (CandidateBook.PlaceKey).</summary>
        internal static string KeyOf(string recordKey, string kind, V3 entry, V3 exit)
            => !string.IsNullOrEmpty(recordKey) ? recordKey : CandidateBook.PlaceKey(kind, entry, exit);
    }
}
