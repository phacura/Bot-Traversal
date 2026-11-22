#nullable disable
using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace BotTraversal.CoreV2.Diagnostics
{
    /// <summary>
    /// RC159 on-screen debug overlay (F12 "05 Debug Overlay"). Draws, for each registered
    /// follower: movement owner/generation, probe stage or route step, speed, leader distance,
    /// an active BT zero-input writer, the mover destination and the current step entry/exit.
    /// Read-only; it consumes the MotionTelemetry snapshot and writes nothing to the game.
    /// </summary>
    internal sealed class DebugOverlay : MonoBehaviour
    {
        private static readonly List<BotOwner> Followers = new List<BotOwner>();
        private GUIStyle labelStyle;
        private GUIStyle markerStyle;

        internal static bool Enabled => BotTraversalPlugin.DebugOverlayEnabled?.Value == true;

        internal static void SetFollowers(List<BotOwner> followers)
        {
            Followers.Clear();
            if (followers != null) Followers.AddRange(followers);
        }

        private void OnGUI()
        {
            // RC175: the discovery hypotheses are drawn without followers too
            bool hypotheses = global::BotTraversal.CoreV2.TestTools.DiscoveryScanner.On &&
                (global::BotTraversal.CoreV2.TestTools.DiscoveryScanner.Hypotheses.Count > 0 || global::BotTraversal.CoreV2.TestTools.DiscoveryScanner.KnownShown.Count > 0);   // RC175e
            if (!Enabled || (Followers.Count == 0 && !hypotheses)) return;
            Camera camera = Camera.main;
            if (camera == null) return;
            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(GUI.skin.box) { fontSize = 12, alignment = TextAnchor.UpperLeft, wordWrap = false };
                labelStyle.normal.textColor = Color.white;
                markerStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
            }
            float scale = Screen.height / (float)camera.pixelHeight;
            foreach (BotOwner bot in Followers)
            {
                if (bot == null || !MotionTelemetry.TryGetOverlay(bot, out var view)) continue;
                string zero = view.ZeroSite != null ? $"\nZERO {view.ZeroSite} {view.ZeroAge:0.0}s" : string.Empty;
                string text = $"{view.Name}  {view.Owner}#{view.Generation}\n" +
                              $"{view.Stage}  edge {view.EdgeId}  m{view.MissionId}:{view.StepIndex}{(view.PortalWaiting ? "  QUEUE" : string.Empty)}\n" +
                              $"v {view.Speed:0.0} m/s  lead {view.LeaderDistance:0.0} m  {view.State}{zero}";
                DrawLabel(camera, scale, view.Position + Vector3.up * 2.1f, text, labelStyle, 300f, view.ZeroSite != null ? new Color(1f, 0.45f, 0.35f) : Color.white);
                if (view.MoverHasPath)
                    DrawLabel(camera, scale, view.MoverDestination, "o dest", markerStyle, 70f, Color.cyan);
                if (view.HasStep)
                {
                    DrawLabel(camera, scale, view.StepEntry, "> entry " + view.EdgeId, markerStyle, 110f, Color.yellow);
                    DrawLabel(camera, scale, view.StepExit, "< exit " + view.EdgeId, markerStyle, 110f, Color.green);
                }
            }
            if (!hypotheses) return;
            Vector3 eye = camera.transform.position;
            foreach (var h in global::BotTraversal.CoreV2.TestTools.DiscoveryScanner.Hypotheses)
            {
                if ((h.Face - eye).sqrMagnitude > 40f * 40f) continue;
                // RC175b: at the side it is crossed from, so the two ways over one obstacle are two labels
                DrawLabel(camera, scale, h.Entry + Vector3.up * (h.Height + 0.3f), "? " + h.Strategy + " " + h.Height.ToString("0.00") + " m" + (h.SavesWay ? " (shortcut)" : "") + " ->",
                    markerStyle, 170f, new Color(1f, 0.4f, 1f));
            }
            // RC175e: the known links that held a probe back, at the side they are crossed from
            foreach (var k in global::BotTraversal.CoreV2.TestTools.DiscoveryScanner.KnownShown)
            {
                Vector3 entry = new Vector3(k.Entry.X, k.Entry.Y, k.Entry.Z);
                if ((entry - eye).sqrMagnitude > 40f * 40f) continue;
                float height = global::BotTraversal.CoreV2.TestTools.DiscoveryScanner.KnownHeight(k);
                DrawLabel(camera, scale, entry + Vector3.up * ((float.IsNaN(height) ? 1f : height) + 0.3f),
                    global::BotTraversal.CoreV2.Knowledge.DiscoveryPolicy.KnownLabel(k.Kind.ToString(), height), markerStyle, 170f, new Color(0.45f, 1f, 0.55f));
            }
        }

        private static void DrawLabel(Camera camera, float scale, Vector3 world, string text, GUIStyle style, float width, Color color)
        {
            Vector3 screen = camera.WorldToScreenPoint(world);
            if (screen.z <= 0f) return;
            float x = screen.x * scale;
            float y = Screen.height - screen.y * scale;
            Vector2 size = style.CalcSize(new GUIContent(text));
            Color previous = GUI.contentColor;
            GUI.contentColor = color;
            GUI.Label(new Rect(x - Mathf.Max(width, size.x) * 0.5f, y - size.y, Mathf.Max(width, size.x), size.y), text, style);
            GUI.contentColor = previous;
        }
    }
}
