#nullable disable

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>
    /// RC261: the rules of the client half of F12 "Suppress All Bot Spawns". Pure, so the tests drive it.
    ///
    /// The server half empties the game's bot generation requests. The game does not expect an empty answer: the first
    /// wave at the raid start awaited its profile, got none and threw, and the raid load stopped at 80 %. So the game's
    /// own spawn calls are skipped in the game before they ask for a profile.
    ///
    /// Which calls: found by shape, never by a version or a method name. A spawn entry is an instance method declared on
    /// the game's bot spawner that returns nothing or a plain task, and whose body - or its async state machine - calls
    /// the profile factory, directly or through one call into the same assembly. The profile factory is a static method
    /// of the bot creation data that returns a task of that data and takes the bot creator. Spawns that bring their own
    /// profile (the F12 test bots, a follower mod's followers) do not go through the factory and are not touched.
    /// </summary>
    internal static class SpawnEntryPolicy
    {
        /// <summary>How many calls deep a spawn entry may reach the factory (0 = its own body).</summary>
        internal const int MaxDepth = 1;

        internal static bool IsFactory(bool isStatic, bool returnsTaskOfData, bool takesCreator) =>
            isStatic && returnsTaskOfData && takesCreator;

        internal static bool IsEntry(bool isStatic, bool isAbstract, bool genericOpen, bool isConstructor, bool returnsVoid, bool returnsTask, bool reachesFactory) =>
            !isStatic && !isAbstract && !genericOpen && !isConstructor && (returnsVoid || returnsTask) && reachesFactory;

        /// <summary>A callee is followed only while the depth allows it and only inside the spawner's assembly.</summary>
        internal static bool Follow(int depth, bool sameAssembly) => depth < MaxDepth && sameAssembly;

        /// <summary>Is a spawn entry call skipped now?</summary>
        internal static bool Skip(bool settingOn, bool guardInstalled) => settingOn && guardInstalled;

        /// <summary>The line the player reads when the guard is installed.</summary>
        internal static string Describe(int hooked) =>
            hooked > 0
                ? "Suppress All Bot Spawns: " + hooked + " of the game's spawn call(s) are skipped while it is on"
                : "Suppress All Bot Spawns: the game's spawn calls were not found - only the server component can stop bots, and the game may not load a raid with it on";
    }
}
