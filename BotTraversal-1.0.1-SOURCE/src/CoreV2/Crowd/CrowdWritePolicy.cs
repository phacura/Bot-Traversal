#nullable disable
namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC173w rule 3 (raid 20261121-115454: Knight circled 8 times in 60 s - stepped out of the standing player's way, then
    /// PIT's follow walked it straight back). Since RC172b2 a Core v2 follower is not a legacy "IsFollower", so the movement
    /// guard let every PIT / EFT destination write through and the yield / rest refusals of RC165e / RC170 never applied.
    /// The crowd rules do not depend on the legacy core: for any PIT follower an unscoped destination write is refused
    /// while it yields, and while it rests a write that brings it closer to the player or runs through him. Bot Traversal's
    /// own writes (Core v2's issuing guard, a legacy explicit scope) are never refused. Pure, offline-testable.
    /// </summary>
    internal static class CrowdWritePolicy
    {
        internal static bool Refuses(bool destinationWrite, bool ownWrite, bool yielding, bool restRefuses)
            => Refuses(destinationWrite, ownWrite, yielding, restRefuses, false);

        /// <summary>
        /// RC265: and a destination write of a follower that waits behind a teammate in a narrow way (it would end nearer the
        /// player), or a follow way that runs through a teammate standing within the gap (ColumnPolicy).
        /// </summary>
        internal static bool Refuses(bool destinationWrite, bool ownWrite, bool yielding, bool restRefuses, bool columnRefuses)
        {
            if (ownWrite) return false;
            if (destinationWrite && yielding) return true;
            return restRefuses || (destinationWrite && columnRefuses);
        }
    }
}
