#nullable disable
using System;
using System.Text;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>How a test bot is sent to its target (F12 "Target Mode").</summary>
    // RC172a: FollowPlayer - the bot follows you along your trail (Core v2 trail-first following, docs/CoreV2-RC172-DesignReview_zh-TW.md)
    internal enum TestTargetMode { Native, QuestingBotsSim, LootingBotsSim, Orbit, FollowPlayer }

    /// <summary>Which test bots the target hotkey applies to (F12 "Apply To").</summary>
    internal enum TestApplyTo { NearestToCrosshair, LastSpawned, AllTestBots }

    /// <summary>
    /// RC167 test tools, pure rules (offline-testable, no game types).
    /// </summary>
    internal static class TestToolsPolicy
    {
        /// <summary>RC168: a signed view angle (degrees, right positive) as one of eight words.</summary>
        internal static string Bearing(float angle)
        {
            if (float.IsNaN(angle)) return "here";
            while (angle > 180f) angle -= 360f;
            while (angle < -180f) angle += 360f;
            string[] names = { "behind", "behind-left", "left", "ahead-left", "ahead", "ahead-right", "right", "behind-right", "behind" };
            int i = (int)Math.Floor((angle + 180f + 22.5f) / 45f);
            return names[Math.Max(0, Math.Min(8, i))];
        }

        // ---------------- hostility ----------------

        /// <summary>
        /// Is the relation between two parties forced to "not enemies"? Applies when at least one side is a
        /// test bot: test bots are friendly-neutral to the player, PIT followers, other test bots and ordinary
        /// bots in both directions. Infected (the game's seasonal-event roles) are excluded unless
        /// <paramref name="infectedFriendly"/> is on.
        /// </summary>
        internal static bool ForceFriendly(bool aIsTest, bool bIsTest, bool aIsInfected, bool bIsInfected, bool infectedFriendly)
        {
            if (!aIsTest && !bIsTest) return false;
            if (aIsTest && bIsTest) return true;
            bool otherInfected = aIsTest ? bIsInfected : aIsInfected;
            return !otherInfected || infectedFriendly;
        }

        /// <summary>Roles whose name starts with "infected" are the game's seasonal-event infected.</summary>
        internal static bool IsInfectedRole(string roleName)
            => !string.IsNullOrEmpty(roleName) && roleName.StartsWith("infected", StringComparison.OrdinalIgnoreCase);

        // ---------------- spawn point ----------------

        internal const float SpawnNavMeshRadius = 2.0f, SpawnMaxHeightDifference = 2.0f;

        /// <summary>
        /// The physical hit point under the cursor is moved to the NavMesh. Accepted when the NavMesh point is
        /// within 2 m of the hit (planar and vertical separately), so a click on a roof, a wall or the far side
        /// of a fence does not put a bot somewhere unreachable.
        /// </summary>
        internal static bool AcceptSpawnPoint(float hitY, float navY, float planarDistance)
            => planarDistance <= SpawnNavMeshRadius && Math.Abs(navY - hitY) <= SpawnMaxHeightDifference;

        // ---------------- body spacing (RC169b) ----------------

        // Raid 20261113-095714: bots spawned within 0.1 m of each other, four were sent to one point and the stuck
        // teleport moved several to the same spot; overlapping bodies make BotMover re-link every frame and freeze.
        internal const float SpawnClearanceMetres = 0.9f, TeleportClearanceMetres = 0.8f;

        /// <summary>
        /// RC198 (raid 20261125-225756, Climb #3, 679.2 s): a new target sent while a test bot's agent held its body (on the
        /// Climb's top, off the NavMesh) - EFT's GoToPoint moved the body 74 m away and the Climb ended as a failed landing,
        /// counted as an attempt failure. A target for a bot whose agent is on the link (Align / Execute / Exit) waits until it is off it, at most
        /// <see cref="DeferTargetMaxSeconds"/> (then it is sent anyway).
        /// </summary>
        internal const float DeferTargetMaxSeconds = 15f;

        internal static bool DeferTarget(bool agentOnLink, float waitedSeconds)
            => agentOnLink && !(waitedSeconds >= DeferTargetMaxSeconds);
        internal const float SpreadRingMetres = 1.2f, SpreadMinSpacingMetres = 1.0f;
        internal const int CandidateCount = 25;

        /// <summary>RC169b: the k-th point tried around a wanted point: 0 is the point, then 8 per ring at 1.0, 1.8, 2.6 m.</summary>
        internal static void Candidate(int k, out float dx, out float dz)
        {
            if (k <= 0) { dx = dz = 0f; return; }
            int ring = (k - 1) / 8, slot = (k - 1) % 8;
            float r = 1.0f + 0.8f * ring;
            double a = (slot + 0.5 * (ring % 2)) * Math.PI / 4.0;
            dx = (float)(r * Math.Cos(a)); dz = (float)(r * Math.Sin(a));
        }

        /// <summary>
        /// RC169b: where the i-th of n bots sent to one target goes: the first to the target, the others around it on a
        /// ring at least <see cref="SpreadRingMetres"/> wide, neighbours at least <see cref="SpreadMinSpacingMetres"/> apart.
        /// </summary>
        internal static void SpreadOffset(int i, int n, out float dx, out float dz)
        {
            if (i <= 0 || n <= 1) { dx = dz = 0f; return; }
            int around = n - 1;
            // chord between neighbours = 2 r sin(pi / around) >= min spacing
            float r = SpreadRingMetres;
            if (around > 1)
            {
                float need = SpreadMinSpacingMetres / (2f * (float)Math.Sin(Math.PI / around));
                if (need > r) r = need * 1.02f;
            }
            double a = 2.0 * Math.PI * (i - 1) / around;
            dx = (float)(r * Math.Cos(a)); dz = (float)(r * Math.Sin(a));
        }

        // ---------------- crosshair selection ----------------

        internal const float PickMaxAlong = 200f, PickMaxPerpendicular = 8f;

        /// <summary>
        /// Perpendicular distance from a point to the camera ray. <paramref name="along"/> is the distance
        /// along the ray (negative: behind the camera).
        /// </summary>
        internal static float RayDistance(float ox, float oy, float oz, float dx, float dy, float dz, float px, float py, float pz, out float along)
        {
            float dm = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (dm < 1e-6f) { along = 0f; return float.MaxValue; }
            dx /= dm; dy /= dm; dz /= dm;
            float rx = px - ox, ry = py - oy, rz = pz - oz;
            along = rx * dx + ry * dy + rz * dz;
            float cx = rx - dx * along, cy = ry - dy * along, cz = rz - dz * along;
            return (float)Math.Sqrt(cx * cx + cy * cy + cz * cz);
        }

        /// <summary>
        /// Index of the point nearest to the camera ray (in front of the camera, within 200 m along the ray and
        /// 8 m off it), or -1. A closer perpendicular wins; ties go to the nearer one along the ray.
        /// </summary>
        internal static int PickNearestToRay(float[] xs, float[] ys, float[] zs, int count,
            float ox, float oy, float oz, float dx, float dy, float dz)
        {
            int best = -1;
            float bestPerp = float.MaxValue, bestAlong = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                float perp = RayDistance(ox, oy, oz, dx, dy, dz, xs[i], ys[i], zs[i], out float along);
                if (along <= 0f || along > PickMaxAlong || perp > PickMaxPerpendicular) continue;
                if (perp < bestPerp - 1e-3f || (Math.Abs(perp - bestPerp) <= 1e-3f && along < bestAlong))
                {
                    best = i; bestPerp = perp; bestAlong = along;
                }
            }
            return best;
        }

        // ---------------- door interaction ----------------

        /// <summary>
        /// RC262 (raid 20261213-135623, a large map): a test bot that stood still while it opened a door was taken for stuck
        /// after 3 s and re-anchored. While the body is in a door interaction the still clock waits, at most 10 s from the
        /// interaction's start; a door that holds the body longer (jammed, or the body pressed against it) counts as before.
        /// </summary>
        internal const float DoorHoldMaxSeconds = 10f;

        internal static bool DoorHolds(bool inDoorInteraction, float doorSeconds) => inDoorInteraction && doorSeconds < DoorHoldMaxSeconds;

        // ---------------- role names ----------------

        /// <summary>
        /// Friendly list label for a WildSpawnType name. Known roles get a readable name; anything else (the
        /// custom values of BlackDiv, RUAF, UNTAR and other mods are enum values added at run time) keeps its
        /// own name, split into words, and is marked as custom when its numeric value is above the vanilla range.
        /// </summary>
        internal static string RoleDisplayName(string enumName, long value, long lastVanillaValue)
        {
            if (string.IsNullOrEmpty(enumName)) return "?";
            string known = KnownRoleName(enumName);
            string text = known ?? Prettify(enumName);
            return value > lastVanillaValue ? text + " (" + enumName + ", custom)" : text + " (" + enumName + ")";
        }

        private static string KnownRoleName(string name)
        {
            switch (name)
            {
                case "assault": return "Scav";
                case "marksman": return "Scav Sniper";
                case "cursedAssault": return "Cursed Scav";
                case "assaultGroup": return "Scav Group";
                case "pmcBEAR": return "PMC BEAR";
                case "pmcUSEC": return "PMC USEC";
                case "pmcBot": return "Raider";
                case "exUsec": return "Rogue";
                case "bossBully": return "Reshala";
                case "bossGluhar": return "Gluhar";
                case "bossKilla": return "Killa";
                case "bossKojaniy": return "Shturman";
                case "bossSanitar": return "Sanitar";
                case "bossTagilla": return "Tagilla";
                case "bossKnight": return "Goon Knight";
                case "bossZryachiy": return "Zryachiy";
                case "bossBoar": return "Kaban";
                case "bossKolontay": return "Kolontay";
                case "followerBully": return "Reshala Guard";
                case "sectantWarrior": return "Cultist";
                case "sectantPriest": return "Cultist Priest";
                case "infectedAssault": return "Infected";
                case "infectedPmc": return "Infected PMC";
                case "infectedCivil": return "Infected Civilian";
                case "infectedLaborant": return "Infected Laborant";
                case "infectedTagilla": return "Infected Tagilla";
                case "shooterBTR": return "BTR Gunner";
                default: return null;
            }
        }

        private static string Prettify(string name)
        {
            var sb = new StringBuilder(name.Length + 4);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (i == 0) sb.Append(char.ToUpperInvariant(c));
                else
                {
                    if (char.IsUpper(c) && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1])))) sb.Append(' ');
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        // ---------------- run tracking ----------------

        /// <summary>One send-to-target run of a test bot (arrival, time and stalls).</summary>
        internal sealed class RunTracker
        {
            internal const float ArriveRadius = 2.0f, ArriveHeight = 2.5f;
            internal const float StallWindowSeconds = 8f, StallProgressMetres = 1.0f;
            internal const float MinTimeoutSeconds = 45f, TimeoutPerMetre = 4f, MaxTimeoutSeconds = 600f;

            internal readonly float StartedAt;
            internal readonly float TargetX, TargetY, TargetZ;
            internal readonly float InitialDistance, TimeoutSeconds;
            internal float Walked, LastX, LastZ, LongestStall;
            internal int Stalls;
            internal bool Stalled;
            private float windowStart, windowX, windowZ, stallStart;

            internal RunTracker(float now, float x, float y, float z, float tx, float ty, float tz)
            {
                StartedAt = now; LastX = x; LastZ = z; TargetX = tx; TargetY = ty; TargetZ = tz;
                windowStart = now; windowX = x; windowZ = z;
                InitialDistance = Planar(x, z, tx, tz);
                TimeoutSeconds = Math.Min(MaxTimeoutSeconds, Math.Max(MinTimeoutSeconds, TimeoutPerMetre * InitialDistance));
            }

            /// <summary>Feed the bot's position; returns "arrived", "timeout" or null while the run continues.</summary>
            internal string Update(float now, float x, float y, float z)
            {
                Walked += Planar(LastX, LastZ, x, z);
                LastX = x; LastZ = z;
                if (Planar(x, z, TargetX, TargetZ) <= ArriveRadius && Math.Abs(y - TargetY) <= ArriveHeight)
                    return "arrived";
                if (now - StartedAt > TimeoutSeconds) return "timeout";
                if (Planar(x, z, windowX, windowZ) >= StallProgressMetres)
                {
                    if (Stalled)
                    {
                        Stalled = false;
                        LongestStall = Math.Max(LongestStall, now - stallStart);
                    }
                    windowStart = now; windowX = x; windowZ = z;
                }
                else if (!Stalled && now - windowStart >= StallWindowSeconds)
                {
                    Stalled = true;
                    stallStart = windowStart;
                    Stalls++;
                }
                return null;
            }

            /// <summary>Longest stall including one still in progress.</summary>
            internal float LongestStallAt(float now) => Stalled ? Math.Max(LongestStall, now - stallStart) : LongestStall;

            private static float Planar(float ax, float az, float bx, float bz)
            {
                float dx = ax - bx, dz = az - bz;
                return (float)Math.Sqrt(dx * dx + dz * dz);
            }
        }
    }
}
