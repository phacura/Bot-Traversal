#nullable disable

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC234 (the learning gap on a map with nothing published): up to RC233 Core v2 turned itself off for the raid when the map
    /// had no learned record and no candidate, or when no link was published (none valid yet, all revoked). The player's and the
    /// Fika clients' demonstrations were then never read, so a map nobody had learned before could never start learning, and a
    /// map whose records were all refused could never add new ones. Now the raid start reads such a map like any (an empty
    /// list, the NavMesh fingerprint taken) and, without a published link, Core v2 stays in a learning phase: the
    /// demonstrations are read, stored and published as in the running phase; the first published link starts the running
    /// phase (agents scanned, leak scan, shadow queries). Off only when the links are disabled for the raid, or Core v2 is in
    /// observation mode with nothing published (no live demonstration is read there). Pure.
    /// </summary>
    internal static class LearningPhasePolicy
    {
        internal const string Running = "running", Learning = "learning", Off = "off";

        /// <summary>Why the learning phase began: the map had nothing learned, nothing was published, or the last link was revoked.</summary>
        internal const string NoRecords = "noRecords", NoLinks = "noLinks", LinksRevoked = "linksRevoked", Demonstrated = "demonstrated";

        /// <summary>The phase after publishing, and while running or learning.</summary>
        internal static string After(bool disabled, bool observationOnly, int published)
        {
            if (disabled) return Off;
            if (published > 0) return Running;
            return observationOnly ? Off : Learning;
        }

        /// <summary>Why a raid without a published link learns.</summary>
        internal static string Why(bool records, bool revoked) => revoked ? LinksRevoked : records ? NoLinks : NoRecords;
    }
}
