#nullable disable
using System;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Topology
{
    /// <summary>RC166 pure rules for private links (offline-tested).</summary>
    internal static class LinkRules
    {
        internal const int AreaWalk = 30, AreaDrop = 29, AreaVaultClimb = 28, AreaJump = 27;
        /// <summary>RC176: not published - its self-check path took another published link of the same way (not a failure).</summary>
        internal const string SameWayReason = "sameWayPublished";
        /// <summary>
        /// RC171h: crouch passages (a Walk edge a standing body does not fit) get an area of their own (architecture 2.3
        /// reserved 26 - 30): an area can only be hidden as a whole, and crouching must be switched off on its own - per
        /// mover that cannot hold a pose, per bot after a crouch failure - without hiding the standing Walk links.
        /// </summary>
        internal const int AreaCrouch = 26;
        /// <summary>RC171h: class-mask bit of the crouch Walk links (EdgeClass bits are 0 - 3). A crouch link needs this and the Walk bit.</summary>
        internal const int CrouchClassBit = 1 << 4;
        /// <summary>RC171h: per-agent cooldown slots: one per EdgeClass, plus one for the crouch Walk links.</summary>
        internal const int CooldownSlots = 5, CrouchCooldownSlot = 4;
        internal static int CooldownSlot(EdgeClass c, bool crouch) => crouch && c == EdgeClass.Walk ? CrouchCooldownSlot : (int)c;
        internal const float MatchXZ = 0.35f, MatchY = 0.8f;
        internal const float ImpossibleSpeed = 7f;        // faster than any sprint along the NavMesh
        internal const float PhysicalNearMetres = 1.0f;

        internal static int AreaOf(EdgeClass c)
        {
            switch (c)
            {
                case EdgeClass.Drop: return AreaDrop;
                case EdgeClass.VaultClimb: return AreaVaultClimb;
                case EdgeClass.Jump: return AreaJump;
                default: return AreaWalk;
            }
        }

        /// <summary>RC171h: the area of one edge (a crouch Walk edge: AreaCrouch).</summary>
        internal static int AreaOf(EdgeClass c, bool crouch) => crouch && c == EdgeClass.Walk ? AreaCrouch : AreaOf(c);

        internal static int AllAreasMask => (1 << AreaWalk) | (1 << AreaDrop) | (1 << AreaVaultClimb) | (1 << AreaJump) | (1 << AreaCrouch);

        /// <summary>RC171h: a class mask of one class (the Walk class includes its crouch links).</summary>
        internal static int ClassMask(EdgeClass c) => (1 << (int)c) | (c == EdgeClass.Walk ? CrouchClassBit : 0);

        /// <summary>RC171h: may an edge of this class (crouch or not) be picked under the class mask?</summary>
        internal static bool Selectable(int classMask, EdgeClass c, bool crouch)
            => (classMask & (1 << (int)c)) != 0 && (!crouch || (classMask & CrouchClassBit) != 0);

        /// <summary>
        /// RC171h: the link areas of a class mask. The crouch area only with both the Walk and the crouch bit, the same
        /// rule as <see cref="Selectable"/>: a bot never sees a link its agent would not pick up (BotMover would walk it standing).
        /// </summary>
        internal static int AreasOfClassMask(int classMask)
        {
            int areas = 0;
            for (int c = 0; c <= (int)EdgeClass.Jump; c++)
                if ((classMask & (1 << c)) != 0) areas |= 1 << AreaOf((EdgeClass)c);
            if ((classMask & (1 << (int)EdgeClass.Walk)) != 0 && (classMask & CrouchClassBit) != 0) areas |= 1 << AreaCrouch;
            return areas;
        }

        internal static bool Near(float ax, float ay, float az, float bx, float by, float bz)
        {
            float dx = ax - bx, dz = az - bz;
            return dx * dx + dz * dz <= MatchXZ * MatchXZ && Math.Abs(ay - by) <= MatchY;
        }

        /// <summary>Does a path use the link start -> end (two consecutive corners at its endpoints)?</summary>
        internal static bool PathUsesLink(float[] xs, float[] ys, float[] zs, int count, V3 start, V3 end)
        {
            for (int i = 0; i + 1 < count; i++)
                if (Near(xs[i], ys[i], zs[i], start.X, start.Y, start.Z) && Near(xs[i + 1], ys[i + 1], zs[i + 1], end.X, end.Y, end.Z))
                    return true;
            return false;
        }

        /// <summary>
        /// Who may see BT areas. RC166 is observation mode: nobody (0). Later RCs pass the executor-ready
        /// classes for eligible bots.
        /// </summary>
        internal static int VisibleAreas(bool observationMode, bool eligible, int executorsReadyMask, int categoryAllowedMask, int coolingDownMask)
        {
            if (observationMode || !eligible) return 0;
            return executorsReadyMask & categoryAllowedMask & ~coolingDownMask & AllAreasMask;
        }

        /// <summary>
        /// Physical leak rule: a bot without a BT executor reached the link's settle point after passing its
        /// staging point faster than the plain NavMesh allows (baseline path / 7 m/s), or - when the plain
        /// NavMesh does not connect the two at all - faster than straight distance / 1.5 m/s + 1.5 s.
        /// </summary>
        internal static bool IsPhysicalLeak(float elapsedSeconds, float straight, float baselinePathLength)
        {
            if (float.IsNaN(elapsedSeconds) || elapsedSeconds < 0f) return false;
            if (float.IsInfinity(baselinePathLength) || float.IsNaN(baselinePathLength))
                return elapsedSeconds < Math.Max(2f, straight / 1.5f + 1.5f);
            if (baselinePathLength < straight + 3f) return false; // plain NavMesh is nearly as short: no evidence
            return elapsedSeconds < baselinePathLength / ImpossibleSpeed;
        }
    }
}
