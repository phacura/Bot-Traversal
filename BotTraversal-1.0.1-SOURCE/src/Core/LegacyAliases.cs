// RC178 (retirement plan, item 6): the PIT follower record and the PIT command are Core v2's
// (BotTraversal.CoreV2.Host.PitFollowerRecord / PitCommand). The legacy core keeps its old names for them through
// these two aliases, so its call sites stay as they are until the legacy core is removed; the aliases go with it.
global using BotFollowerPlayer = BotTraversal.CoreV2.Host.PitFollowerRecord;
global using FollowerCommandType = BotTraversal.CoreV2.Host.PitCommand;
