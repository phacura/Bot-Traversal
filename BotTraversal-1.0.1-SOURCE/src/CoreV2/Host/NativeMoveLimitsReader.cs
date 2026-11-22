#nullable disable
using System;
using System.Reflection;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC175e: the game's own vault and climb limits (NativeMovePolicy), read at raid start from its global configuration -
    /// the singleton of the type that has a "VaultingSettings" member, then "MovesSettings", "VaultSettings" /
    /// "ClimbSettings", "MoveRestrictions", "MaxHeight" / "MaxLength". Every step is looked up by name (field or property,
    /// any visibility), never by a game version; a step not found leaves that value to the default the game ships, and the
    /// summary says which (rc175e.nativeLimits).
    /// </summary>
    internal static class NativeMoveLimitsReader
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static string detail = "notRead";
        private static int reads;
        private static volatile Type configType;   // found once (the type scan), its singleton read each raid
        private static bool configVerified;           // RC176: its singleton was read once (a type found ahead is not yet)
        internal static double AheadMs = -1;          // RC176: the type scan on the warm-up thread (-1: not run)
        internal static volatile bool AheadDone;
        internal static int ScansAtRaidStart;          // RC176: the type scan left to the raid start (0 when found ahead)

        internal static void Read()
        {
            reads++;
            try
            {
                object config = Config(out string where);
                if (config == null) { NativeMovePolicy.Current = NativeMovePolicy.Defaults; detail = where; return; }
                object moves = Get(Get(config, "VaultingSettings"), "MovesSettings");
                object vault = Get(Get(moves, "VaultSettings"), "MoveRestrictions");
                object climb = Get(Get(moves, "ClimbSettings"), "MoveRestrictions");
                NativeMovePolicy.Current = NativeMovePolicy.Accept(Num(Get(vault, "MaxHeight")), Num(Get(vault, "MaxLength")), Num(Get(climb, "MaxHeight")),
                    Num(Get(climb, "MaxLength")), "game");   // RC175f: the climb's length limit too
                detail = moves == null ? "noMovesSettings" : vault == null ? "noVaultRestrictions" : climb == null ? "noClimbRestrictions" : "read";
            }
            catch (Exception e)
            {
                NativeMovePolicy.Current = NativeMovePolicy.Defaults;
                detail = "exception:" + e.GetType().Name;
            }
        }

        internal static object Summary()
        {
            NativeMoveLimits l = NativeMovePolicy.Current;
            return new
            {
                vaultMaxHeight = Math.Round(l.VaultMaxHeight, 2), vaultMaxLength = Math.Round(l.VaultMaxLength, 2), climbMaxHeight = Math.Round(l.ClimbMaxHeight, 2),
                climbMaxLength = Math.Round(l.ClimbMaxLength, 2),   // RC175f
                source = l.Source, detail, reads,
                aheadMs = Math.Round(AheadMs, 1), aheadDone = AheadDone, scansAtRaidStart = ScansAtRaidStart   // RC176
            };
        }

        /// <summary>
        /// RC176 (raid 20261122-203015, the session's first raid: the raid start took 507 ms, 78 ms of it the template build -
        /// the scan of every loaded type for the one with "VaultingSettings"; the session's later raids 1.4 ms): the type is
        /// looked for on the JIT warm-up thread before any raid (reflection only: nothing of the game runs, no singleton is
        /// read there). The raid start reads the singleton of the type found; with none found ahead it scans as before.
        /// </summary>
        internal static void FindTypeAhead()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (configType == null)
                    foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        Type t = Holder(a);
                        if (t != null) { configType = t; break; }
                    }
            }
            catch { }
            AheadMs = sw.Elapsed.TotalMilliseconds;
            AheadDone = true;
        }

        /// <summary>The first concrete type of the assembly with a "VaultingSettings" member (null: none).</summary>
        private static Type Holder(Assembly a)
        {
            Type[] types;
            try { types = a.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types; }
            catch (Exception) { return null; }
            if (types == null) return null;
            foreach (Type t in types)
            {
                if (t == null || t.IsAbstract || t.IsInterface || t.ContainsGenericParameters) continue;
                if (t.GetField("VaultingSettings", Any) != null || t.GetProperty("VaultingSettings", Any) != null) return t;
            }
            return null;
        }

        /// <summary>The game's global configuration: Comfort.Common.Singleton&lt;T&gt;.Instance of the type with "VaultingSettings".</summary>
        private static object Config(out string where)
        {
            where = "noConfigType";
            Type singleton = typeof(Comfort.Common.Singleton<>);
            if (configType != null)
            {
                object cached = Instance(singleton, configType);
                where = cached != null ? configType.FullName : "notInstantiated";
                if (cached != null) { configVerified = true; return cached; }
                if (configVerified) return null;
                configType = null;   // RC176: found ahead but not the instantiated one - every type is looked at, as before
            }
            ScansAtRaidStart++;   // RC176: not found ahead (the warm-up thread had not run, or found no such type)
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = a.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                catch (Exception) { continue; }
                if (types == null) continue;
                foreach (Type t in types)
                {
                    if (t == null || t.IsAbstract || t.IsInterface || t.ContainsGenericParameters) continue;
                    if (t.GetField("VaultingSettings", Any) == null && t.GetProperty("VaultingSettings", Any) == null) continue;
                    where = "notInstantiated";
                    object instance = Instance(singleton, t);
                    if (instance != null) { configType = t; where = t.FullName; return instance; }
                }
            }
            return null;
        }

        private static object Instance(Type singleton, Type t)
        {
            try
            {
                Type s = singleton.MakeGenericType(t);
                PropertyInfo instantiated = s.GetProperty("Instantiated", BindingFlags.Static | BindingFlags.Public);
                if (instantiated != null && !(instantiated.GetValue(null, null) is bool b && b)) return null;
                return s.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null, null);
            }
            catch (Exception) { return null; }
        }

        private static object Get(object o, string name)
        {
            if (o == null) return null;
            Type t = o.GetType();
            FieldInfo f = t.GetField(name, Any);
            if (f != null) return f.GetValue(o);
            PropertyInfo p = t.GetProperty(name, Any);
            if (p != null && p.GetIndexParameters().Length == 0) return p.GetValue(o, null);
            return null;
        }

        private static float Num(object v)
        {
            if (v is float f) return f;
            if (v is double d) return (float)d;
            if (v is int i) return i;
            return float.NaN;
        }
    }
}
