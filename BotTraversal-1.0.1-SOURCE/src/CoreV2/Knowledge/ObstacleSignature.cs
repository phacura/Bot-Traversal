#nullable disable
using System;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC174 (architecture 8.1): what <c>ObstacleProbe</c> measured in front of a body, along the way it was going. Metres,
    /// heights relative to the feet. NaN: not measured.
    /// </summary>
    internal struct ObstacleMeasure
    {
        public bool Hit;                // an obstacle face within reach (false: open ground ahead)
        public float FaceDistance;      // planar body -> face
        public float Height;            // the obstacle's top above the feet (0 without a face)
        public float Thickness;         // the top along the way, until the surface falls away
        public float LandingDy;         // the ground past the obstacle (or ahead, without one) above the feet
        public float Headroom;          // free height above the top (above the ground ahead without a face)
        public float RoomBehind;        // free approach length behind the body
        public bool LandingOnNavMesh;   // the landing point stands on the plain NavMesh
        public bool TopOnNavMesh;       // the top stands on the plain NavMesh (a Climb lands there)
        public V3 Body, Axis, FacePoint, TopPoint, Landing;
        public string Detail;           // why the probe stopped early (null when it measured everything)
        public string Collider;         // the face's collider name (null without a face)
        public int ColliderId;          // RC175b: the face's collider instance (0 without a face) - one obstacle, not one name
        public V3 FaceNormal;           // RC175c: the nearest face hit's normal (zero without a face)
        public int LandingTry;          // RC175e: which of ObstacleTopPolicy.LandingPasts the landing was taken at (0: 0.6 m, as before)
    }

    /// <summary>
    /// RC174 (architecture 8.1): an obstacle quantized into bins - the top's height, its thickness along the way, the
    /// landing's height and the headroom. The same signature is made from a measured obstacle (a probe) and from a learned
    /// edge (its native Vault parameters, or its span), so a template groups edges of one shape across maps.
    /// </summary>
    internal struct ObstacleSignature
    {
        internal const float HeightStep = 0.2f, ThicknessStep = 0.3f, LandingStep = 0.3f, HeadroomStep = 0.3f;
        /// <summary>The differences at which a dimension no longer counts as similar (linear falloff to 0).</summary>
        internal const float HeightSpan = 0.6f, LandingSpan = 0.9f, ThicknessSpan = 1.2f;
        internal const float HeightWeight = 0.5f, LandingWeight = 0.35f, ThicknessWeight = 0.15f;

        public float Height, Thickness, LandingDy, Headroom;
        public int HeightBin, ThicknessBin, LandingBin, HeadroomBin;

        internal static ObstacleSignature Of(float height, float thickness, float landingDy, float headroom)
        {
            var s = new ObstacleSignature { Height = height, Thickness = thickness, LandingDy = landingDy, Headroom = headroom };
            s.HeightBin = Bin(height, HeightStep);
            s.ThicknessBin = Bin(thickness, ThicknessStep);
            s.LandingBin = Bin(landingDy, LandingStep);
            s.HeadroomBin = Bin(headroom, HeadroomStep);
            return s;
        }

        internal static ObstacleSignature Of(in ObstacleMeasure m) => Of(m.Hit ? m.Height : 0f, m.Thickness, m.LandingDy, m.Headroom);

        /// <summary>
        /// A learned edge's signature. Vault / Climb: the native action's own height (VaultingHeight, the top above the
        /// feet) and length, the landing from the raw ends. Walk / Drop / Jump: no obstacle top, the span's height change.
        /// </summary>
        internal static ObstacleSignature OfEdge(TraversalEdge e)
        {
            if (e == null) return Of(float.NaN, float.NaN, float.NaN, float.NaN);
            V3 a = e.Entry, b = e.Exit;
            if (e.Vault != null && !float.IsNaN(e.Vault.RawStart.X) && !float.IsNaN(e.Vault.RawEnd.X)) { a = e.Vault.RawStart; b = e.Vault.RawEnd; }
            float dy = b.Y - a.Y;
            if (e.Class == EdgeClass.VaultClimb && e.Vault != null)
                return Of(e.Vault.Height, e.Vault.Length, dy, float.NaN);
            return Of(0f, (b - a).PlanarLength, dy, float.NaN);
        }

        internal static int Bin(float v, float step) => float.IsNaN(v) || float.IsInfinity(v) ? int.MinValue : (int)Math.Floor(v / step + 1e-4f);

        /// <summary>0 - 1: how alike two obstacles are (height, landing, thickness; a dimension not measured is left out).</summary>
        internal static float Similarity(in ObstacleSignature a, in ObstacleSignature b)
        {
            float sum = 0f, weight = 0f;
            Part(a.Height, b.Height, HeightSpan, HeightWeight, ref sum, ref weight);
            Part(a.LandingDy, b.LandingDy, LandingSpan, LandingWeight, ref sum, ref weight);
            Part(a.Thickness, b.Thickness, ThicknessSpan, ThicknessWeight, ref sum, ref weight);
            return weight > 0f ? sum / weight : 0f;
        }

        private static void Part(float a, float b, float span, float w, ref float sum, ref float weight)
        {
            if (float.IsNaN(a) || float.IsNaN(b) || float.IsInfinity(a) || float.IsInfinity(b)) return;
            sum += w * Math.Max(0f, 1f - Math.Abs(a - b) / span);
            weight += w;
        }

        public override string ToString() =>
            "h" + Fmt(Height) + "/t" + Fmt(Thickness) + "/l" + Fmt(LandingDy) + "/r" + Fmt(Headroom);

        private static string Fmt(float v) => float.IsNaN(v) ? "-" : v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }
}
