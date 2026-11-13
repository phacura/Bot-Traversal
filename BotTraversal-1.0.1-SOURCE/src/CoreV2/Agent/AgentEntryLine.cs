#nullable disable
using UnityEngine;
using UnityEngine.AI;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC170c: the takeover radius counts only with a free line to the staging point. Every executor walks straight
    /// (or along the lane) from where it takes over; a body inside the radius but on the far side of a wall or fence
    /// walked into it head-on (raid 20261113-214038, #154: taken over 1.56 m from the entry behind
    /// Fence_concrete_01, 71 / 84 head-on hits, noProgress twice). Until the line is free BotMover keeps the body
    /// (its path goes around the wall to the link), and passing the staging point still takes over at once.
    /// The line is a NavMesh raycast on plain areas (walls carve the NavMesh); unknown counts as free.
    /// </summary>
    internal sealed partial class TraversalAgent
    {
        private float entryLineCheckedAt = -1f;
        private bool entryLineBlockedCached;
        private float entryLineBlockedSince = -1f;

        private bool EntryLineBlocked()
        {
            float now = Time.time;
            if (now - entryLineCheckedAt < 0.1f) return entryLineBlockedCached;
            entryLineCheckedAt = now;
            entryLineBlockedCached = false;
            if (!NavMesh.SamplePosition(Bot.Position, out NavMeshHit from, 0.6f, PlainAreas)) return false;
            if (!NavMesh.SamplePosition(staging, out NavMeshHit to, 0.6f, PlainAreas)) return false;
            entryLineBlockedCached = NavMesh.Raycast(from.position, to.position, out NavMeshHit _, PlainAreas);
            return entryLineBlockedCached;
        }

        private void NoteEntryLineBlocked(float now)
        {
            if (entryLineBlockedSince >= 0f && now - entryLineBlockedSince < 2f) return;
            entryLineBlockedSince = now;
            AgentHost.TakeoversDeferredBlocked++;
        }
    }
}
