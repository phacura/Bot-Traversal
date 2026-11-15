#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using BotTraversal.CoreV2.Knowledge;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC170g: the file of the link numbers, Data/CoreV2/{map}.linkids.json (never under Data/Learning, which stays read
    /// only). Read and applied right after the import, before the learning hygiene, and written at once (temporary file,
    /// then replace) when a new key got a number. If it cannot be read the numbers of this raid are the file order, as
    /// before, and nothing is written over it.
    /// </summary>
    internal static class LinkIdStore
    {
        internal const string Folder = "CoreV2";
        internal const string Suffix = ".linkids.json";

        internal static string PathFor(string map) => Path.Combine(BotTraversalPlugin.DataRoot ?? string.Empty, Folder, map + Suffix);

        internal static void Apply(string map, List<TraversalEdge> edges)
        {
            if (string.IsNullOrEmpty(map) || edges == null || BotTraversalPlugin.DataRoot == null) return;
            string path = PathFor(map);
            bool found = File.Exists(path);
            LinkIdRegistry reg;
            try { reg = found ? LinkIdRegistry.Parse(File.ReadAllText(path), map) : new LinkIdRegistry { Map = map }; }
            catch (Exception ex)
            {
                Runtime.WriteDiagnosticsV2Event("link.ids", null, new { map, action = "readFailed", error = ex.GetType().Name + ": " + ex.Message, numbering = "fileOrder" });
                return;
            }
            int known = reg.Ids.Count;
            LinkIdRegistry.AssignResult r = reg.Assign(edges);
            bool written = false;
            string error = null;
            if (reg.Dirty)
            {
                string tmp = path + ".tmp";
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(tmp, reg.ToJson());
                    if (File.Exists(path)) File.Replace(tmp, path, null);
                    else File.Move(tmp, path);
                    reg.Dirty = false;
                    written = true;
                }
                catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; }
            }
            Runtime.WriteDiagnosticsV2Event("link.ids", null, new
            {
                map, action = "assigned", found, known, kept = r.Kept, added = r.Added, unkeyed = r.Unkeyed, repeated = r.Repeated,
                moved = r.Moved, highest = reg.Highest, written, error
            });
        }
    }
}
