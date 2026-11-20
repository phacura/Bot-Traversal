# Bot Traversal Core v2：介面與資料結構

> 對應 `CoreV2-Architecture_zh-TW.md`。命名空間一律在 `BotTraversal.CoreV2.*`，檔案放在 `BotTraversal-1.0.1-SOURCE/src/CoreV2/` 對應的子資料夾。
> 這是設計層級的定義：成員名稱與職責是約定，實作時可以補私有成員，但公開形狀改動要回頭更新本文件。
> 約定：
> - 決策邏輯寫成不依賴 Unity 物件的純函式（`Decide(in Input) → Decision`），可以離線測試。和 RC160～RC163 的 `MovingLeaderFollowPolicy`、`TraversalRecoveryPolicy` 相同。
> - `Vec3` 代表 `UnityEngine.Vector3`。純函式的輸入只用數值型別，不放 `BotOwner`。
> - 時間一律用秒，來源是 `Time.time`；純函式由呼叫端傳入 `now`。
> - 專案是 net472，沒有 `Span<T>`：批次資料一律用「呼叫端提供的陣列＋筆數」，熱路徑不配置記憶體。

---

## 1. 資料夾與命名空間

| 資料夾 | 命名空間 | 內容 |
|---|---|---|
| `CoreV2/Knowledge` | `BotTraversal.CoreV2.Knowledge` | Edge、圖、匯入、驗證、信心、泛化 |
| `CoreV2/Topology` | `BotTraversal.CoreV2.Topology` | 私有 link、查詢閘門、外洩偵測 |
| `CoreV2/Routing` | `BotTraversal.CoreV2.Routing` | 轉接器、路徑掃描、後備路線 |
| `CoreV2/Agent` | `BotTraversal.CoreV2.Agent` | 狀態機、移動寫入、執行器 |
| `CoreV2/Crowd` | `BotTraversal.CoreV2.Crowd` | 入口許可、等待位置、碰撞讓位 |
| `CoreV2/Arbitration` | `BotTraversal.CoreV2.Arbitration` | 失敗仲裁、8 秒保證 |
| `CoreV2/Host` | `BotTraversal.CoreV2.Host` | 排程、LOD、核心歸屬、設定 |
| `CoreV2/Diagnostics` | 既有 | RC159 的觀測，擴充 v2 事件 |
| `CoreV2/Follow`、`CoreV2/Traversal` | 既有 | RC160～RC163 的元件，逐步併入上述資料夾 |
| `CoreV2/TestTools` | `BotTraversal.CoreV2.TestTools` | F12 產生 Bot、指定目標 |
| `Core/Follower*V2Bridge.cs` | `BotTraversal.Core` | 舊核心的橋接（見第 9 節） |

---

## 2. Knowledge

```csharp
namespace BotTraversal.CoreV2.Knowledge
{
    public enum EdgeKind { WalkThrough, PhysicalCorridor, DropDown, Vault, Climb, Jump }

    /// 執行器分類，也是 link area 的分類。
    public enum EdgeClass { Walk, Drop, VaultClimb, Jump }

    public enum EdgeTrust { Hypothesis, Candidate, Proven, Trusted, Quarantined, Disabled }

    public enum Gait { Walk, Run, Sprint }

    /// 一條有方向的 traversal edge。反方向是另一條 edge（各自累計成敗）。
    public sealed class TraversalEdge
    {
        public int Id;                      // 本局內穩定的編號
        public string Key;                  // 跨局穩定的鍵（沿用舊資料的 ExperienceKey，反向加 "#r"）
        public EdgeKind Kind;
        public EdgeClass Class;

        // 幾何（世界座標）
        public Vec3 Entry;                  // 障礙物入口（舊資料 SettledStart）
        public Vec3 Exit;                   // 障礙物出口（舊資料 SettledEnd）
        public Vec3 Axis;                   // 入口處的水平單位方向
        public Vec3 StagingIn;              // 助跑點＝link 起點
        public Vec3 SettleOut;              // 站穩點＝link 終點
        public Vec3[] Corridor;             // Walk 類的通道折線；其他種類為 null
        public float CorridorWidth;         // Walk 類；0 代表單線
        public bool Reversible;             // 幾何上允許雙向（只有 Walk 類）

        // 動作參數（來自學習資料）
        public float RequiredPose;          // 0..1
        public Gait ApproachGait;
        public float ApproachSpeed;
        public float LearnedDuration;
        public object NativeParameters;     // 種類專屬（Vault 參數、Jump 起跳速度等），由對應執行器解讀

        // 信心
        public EdgeTrust Trust;
        public EdgeStats Stats;
        public ObstacleSignature Signature;

        // 發布狀態（本局）
        public bool Publishable;            // 端點檢查通過
        public string NotPublishableReason; // 例如 "entryOffNavMesh"
        public int RaidFailures;
    }

    public struct EdgeStats
    {
        public int NativeSuccesses;
        public int NativeFailures;
        public int AssistedCompletions;     // 不計入成功
        public float DecayedSuccesses;      // 半衰期 20 次嘗試
        public float DecayedFailures;
        public int ConsecutiveFailures;
        public float SuccessEstimate => (DecayedSuccesses + 1f) / (DecayedSuccesses + DecayedFailures + 2f);
        public float RecentFailureRate;     // 最近 5 次
    }

    /// 量化後的障礙物特徵，用於泛化與自救。
    public struct ObstacleSignature : System.IEquatable<ObstacleSignature>
    {
        public EdgeClass Class;
        public byte HeightBin;              // 頂端相對腳底，0.1m 一格
        public byte DepthBin;               // 沿軸線厚度，0.1m 一格
        public sbyte LandingDeltaBin;       // 落地高差，0.25m 一格
        public byte ClearanceBin;           // 上方淨空，0.1m 一格
        public byte ApproachLengthBin;      // 接近側可用長度，0.5m 一格
        public byte SurfaceTag;             // 碰撞體層級與材質分類
        public float Similarity(in ObstacleSignature other);   // 0..1
    }

    public interface ITraversalGraph
    {
        string MapId { get; }
        string NavMeshFingerprint { get; }
        int Count { get; }
        TraversalEdge Get(int id);
        bool TryGetByKey(string key, out TraversalEdge edge);
        /// 以入口位置查詢（自救、替代樣板用）。結果寫入呼叫端提供的清單，不配置記憶體。
        void QueryNearEntry(Vec3 position, float radius, System.Collections.Generic.List<TraversalEdge> results);
        TraversalEdge AddCandidate(in EdgeDemonstration demo);
        void ReportOutcome(int edgeId, in CrossingOutcome outcome);   // 唯一能改變 Stats 與 Trust 的入口
        event System.Action<TraversalEdge, EdgeTrust> TrustChanged;   // 發布層訂閱
        void SaveIfDirty();                                           // 寫入 Data/LearningV2/{map}.graph.json
    }

    /// 玩家示範，或零樣本成功的紀錄。
    public struct EdgeDemonstration
    {
        public EdgeKind Kind;
        public Vec3 Entry, Exit, Axis;
        public Vec3[] Corridor;
        public float Pose, Speed, Duration;
        public Gait Gait;
        public object NativeParameters;
        public string DemonstratorProfileId;   // 候選 edge 只對這位玩家的隊友可見
        public bool FromZeroShot;
    }

    /// 唯讀匯入舊學習資料（{map}.nativeproven.json、skillevidence、global.traversalprofiles.json）。
    /// 不寫入、不改名、不刪除舊檔。只採用 HasSettledStart/End 為 true 的 edge。
    public interface ILegacyLearningImporter
    {
        ImportReport Import(string mapId, ITraversalGraph into);
    }

    public struct ImportReport { public int Read, Imported, SkippedNoSettledPoints, SkippedDisabled, MergedExisting; }

    /// 端點與幾何檢查，並計算 StagingIn／SettleOut。每幀有上限，結果以事件回報。
    public interface IEdgeValidator
    {
        ValidationResult Validate(TraversalEdge edge);
        /// NavMesh 指紋改變時排入全部重新驗證。
        void EnqueueRevalidateAll(ITraversalGraph graph);
        void Tick(float budgetMs);
    }

    public struct ValidationResult
    {
        public bool Publishable;
        public string Reason;               // "ok"、"entryOffNavMesh"、"stagingBlocked"、"exitOffNavMesh"、"corridorBlocked"...
        public Vec3 StagingIn, SettleOut;
        public bool Resnapped;              // 端點在 0.5m 內重新對齊 → 降為 Candidate
    }

    public interface IObstacleProbe
    {
        bool TryMeasure(Vec3 feet, Vec3 forward, float pose, out ObstacleSignature signature, out ObstacleGeometry geometry);
    }

    public struct ObstacleGeometry { public Vec3 Entry, Exit, Axis; public float Height, Depth, LandingDelta; }

    public interface IGeneralizer
    {
        /// 為 Bot 面前的障礙物提出候選動作，依分數由高到低，寫入呼叫端提供的陣列，回傳筆數。
        /// 只在仲裁者要求時呼叫。
        int Propose(in RescueQuery query, RescueCandidate[] results);
    }

    public struct RescueQuery
    {
        public Vec3 Feet, Forward, GoalDirection;
        public float Pose;
        public EdgeClass AllowedClasses;    // 位元旗標
        public int ExcludeEdgeId;
    }

    public struct RescueCandidate
    {
        public int ExistingEdgeId;          // > 0：附近已有的 edge（替代樣板）
        public EdgeDemonstration ZeroShot;  // ExistingEdgeId == 0：由樣板產生的新動作
        public float Score;                 // 成功率估計 × 相似度 × 幾何可行性
        public float SuccessEstimate;
    }
}
```

---

## 3. Topology

```csharp
namespace BotTraversal.CoreV2.Topology
{
    /// BT 專用的 NavMesh area。位元值在開局確認沒有衝突後才決定。
    [System.Flags]
    public enum LinkAreas { None = 0, Walk = 1, Drop = 2, VaultClimb = 4, Jump = 8, Candidate = 16, All = 31 }

    public interface IPrivateLinkPublisher
    {
        bool Enabled { get; }               // F12 總開關與全域停用的結果
        int PublishedCount { get; }
        string DisabledReason { get; }

        /// 開局呼叫：確認 area 編號可用、取得 agentTypeID。回傳 false 代表 link 功能本局不可用。
        bool InitializeRaid(out string reason);

        /// 發布或更新一條 link。內部會做「起點到終點就是這條 link」的自我檢查。
        bool Publish(Knowledge.TraversalEdge edge, LinkAreas area, float costMetres);
        void Revoke(int edgeId, string reason);
        void RevokeAll(string reason);      // 全域停用
        void Tick(int maxOperations);       // 排隊中的發布與成本更新

        /// 以轉角對查 link。start 與 next 是路徑上相鄰的兩個轉角。
        bool TryMatch(Vec3 start, Vec3 next, out PublishedLink link);
        int ToUnityAreaMask(LinkAreas areas);
    }

    public struct PublishedLink
    {
        public int EdgeId;
        public LinkAreas Area;
        public Vec3 Start, End;
        public float CostMetres;
        public bool Reverse;                // 雙向 link 被反向走
    }

    /// NavMesh.CalculatePath 的閘門。Harmony prefix 呼叫 Filter。
    public static class NavQueryGate
    {
        /// 回傳改寫後的 areaMask。沒有已發布的 link 時直接回傳原值。
        public static int Filter(Vec3 sourcePosition, int areaMask);

        /// BT 自己的查詢用。using (NavQueryGate.Scope(mask)) { NavMesh.CalculatePath(...); }
        public static ScopeToken Scope(LinkAreas visible);
        public struct ScopeToken : System.IDisposable { public void Dispose(); }

        public static GateStats Stats { get; }
    }

    public struct GateStats { public long Queries, LinkVisibleQueries; public int PrefixInstalled; }

    /// 查詢起點 → 是哪一隻 Bot、它看得到哪些 area。由 AgentScheduler 每幀更新。
    public interface IQueryOriginResolver
    {
        void BeginFrame();                                          // 更新所有 Bot 的位置快取（含 0.25、0.5 秒前）
        LinkAreas VisibleAt(Vec3 sourcePosition);                   // 找不到 Bot 或 Bot 不合格 → None
    }

    /// 純函式：一隻 Bot 看得到哪些 area。
    public static class LinkVisibilityPolicy
    {
        public struct Input
        {
            public bool Eligible;               // 有轉接器、LOD 內、未暫停
            public BotCategory Category;
            public LinkAreas ExecutorsReady;    // 已啟用的執行器
            public LinkAreas CategoryAllowed;   // F12 對該類別的設定
            public LinkAreas CoolingDown;       // 該 Bot 冷卻中的類別
            public bool IsFollowerOfDemonstrator;
        }
        public static LinkAreas Decide(in Input input);
    }

    public enum BotCategory { PitFollower, TestBot, General, Infected, Unknown }

    public interface ILeakDetector
    {
        /// 轉接器在「路徑交給移動器」時呼叫。回傳 true 代表路徑已被換掉。
        bool OnPathAssigned(EFT.BotOwner bot, Routing.IMovementConsumerAdapter adapter, Vec3[] corners);
        int LeakCount { get; }
        int UnrecoveredLeakCount { get; }       // > 0 → 發布層全域停用
    }
}
```

---

## 4. Routing

```csharp
namespace BotTraversal.CoreV2.Routing
{
    /// 一種「實際驅動 Bot 走路」的方式。共三個實作：BotMover、SAIN、ORBIT。
    public interface IMovementConsumerAdapter
    {
        string Id { get; }                          // "botmover"、"sain"、"orbit"
        AdapterStatus Status { get; }               // 寫入 adapter.status

        /// 這隻 Bot 現在是不是由這個移動器驅動。
        bool Drives(EFT.BotOwner bot);

        /// 讀取目前的路徑。corners 是移動器持有的陣列，呼叫端不可修改。
        bool TryGetActivePath(EFT.BotOwner bot, out ActivePath path);

        /// 路徑變更通知（由各轉接器的 patch 或輪詢觸發）。
        event System.Action<EFT.BotOwner> PathChanged;

        /// 讓移動器暫停輸出，但不清除它的路徑、不呼叫 Stop。
        void Suspend(EFT.BotOwner bot);

        /// 接回。依序嘗試 hint.Preferred 之後的策略，回傳實際使用的策略。
        ResumeStrategy Resume(EFT.BotOwner bot, in ResumeHint hint);

        /// 用不含 BT area 的查詢重新計算目前的路徑（外洩偵測與繞路用）。
        bool Repath(EFT.BotOwner bot, Topology.LinkAreas visible);
    }

    public struct ActivePath
    {
        public Vec3[] Corners;
        public int CurrentIndex;                    // 正前往的轉角
        public Vec3 Destination;
        public int Revision;                        // 路徑物件改變就不同
        public bool Sprinting;
        public float Pose;
    }

    public enum ResumeStrategy { None, AdvanceCorner, ReissueDestination, ConsumerRepath }

    public struct ResumeHint
    {
        public ResumeStrategy Preferred;            // 通常是 AdvanceCorner
        public int PathRevision;                    // 接手時的路徑版本；不同就不能 AdvanceCorner
        public int CornerIndexAfterLink;
        public Vec3 Destination;
    }

    public struct AdapterStatus
    {
        public bool Installed, Active;
        public string Version;
        public string[] ResolvedMembers, MissingMembers;
        public string Mode;                         // "live"、"simulated"、"offline-verified"、"disabled"
    }

    /// Bot 的路徑上即將經過的一條 edge。Agent 只認這個結構，不在乎來源。
    public struct PlannedCrossing
    {
        public int EdgeId;
        public bool Reverse;
        public int CornerIndex;                     // link 起點在路徑中的索引；後備路線為 -1
        public int PathRevision;
        public Vec3 Staging, Settle;
        public CrossingSource Source;
    }

    public enum CrossingSource { PrivateLink, LeaderTrail, PrivatePlanner, Rescue }

    /// 預定經過點的來源。私有 link 與後備路線各一個實作；
    /// 如果私有 link 不可行，改用私有規劃器的實作，Agent 不需要修改。
    public interface IRouteSource
    {
        CrossingSource Kind { get; }
        /// 回傳下一個預定經過點。沒有就回傳 false。
        bool TryGetNext(EFT.BotOwner bot, out PlannedCrossing crossing);
        void Invalidate(EFT.BotOwner bot);
    }

    /// 路徑變更時掃描一次，把相鄰轉角對照已發布的 link。
    public interface IRouteWatcher : IRouteSource
    {
        void OnPathChanged(EFT.BotOwner bot, IMovementConsumerAdapter adapter);
        void Tick(int maxScans);
    }

    /// PIT 隊友的後備：領隊足跡。
    public interface ILeaderTrail
    {
        void Record(Vec3 position, float now);
        void RecordEpisode(int edgeId, Vec3 entry, Vec3 exit, float now);
        /// 找出隊友可以經 NavMesh 抵達的最早足跡點。
        bool TryFindJoinPoint(Vec3 followerPosition, out int trailIndex, out Vec3 point);
        void Prune(float now, float maxAgeSeconds, float maxDistanceMetres, Vec3 leaderPosition);
    }
}
```

---

## 5. Agent

```csharp
namespace BotTraversal.CoreV2.Agent
{
    public enum AgentState { Idle, Tracking, Queue, Approach, Align, Execute, Exit, Rejoin, Recover, Suspended }

    public enum SuspendReason { None, Combat, Medical, PlayerCommand, Hold, Dead, CoreDisabled }

    /// 每隻合格 Bot 一個。狀態轉移的決定在 AgentStateMachine（純函式），這個類別只負責接線。
    public sealed class TraversalAgent
    {
        public EFT.BotOwner Bot { get; }
        public AgentState State { get; }
        public float StateEnteredAt { get; }
        public Routing.PlannedCrossing Crossing { get; }
        public Topology.BotCategory Category { get; }
        public void Tick(float now, float dt);
        public void Suspend(SuspendReason reason);
        public void Reset(string reason);           // 放掉所有資源，回到 Idle
    }

    public static class AgentStateMachine
    {
        public struct Input
        {
            public AgentState State;
            public float Now, StateEnteredAt, LastProgressAt;
            public Knowledge.EdgeClass EdgeClass;
            public float LearnedDuration, CorridorLength;
            public float DistanceToStaging, Speed, TakeoverRadius;
            public float LateralError, HeadingErrorDeg;
            public bool HasCrossing, PathStillContainsCrossing;
            public bool PortalGranted, PortalBusy;
            public bool BodyBlockedByBot;
            public ExecutorStatus Executor;
            public bool Grounded; public float GroundedStableFor;
            public bool ConsumerWroteInput;
            public bool NextCrossingWithinChainDistance;
            public SuspendReason Suspend;
        }

        public struct Decision
        {
            public AgentState Next;
            public string Reason;                   // 例如 "enteredTakeoverRadius"、"alignTimeout"
            public Arbitration.FailureReport? Failure;   // 有值代表交給仲裁者
        }

        public static Decision Decide(in Input input);

        /// 各狀態的時間上限（秒）。離線測試直接驗證這張表。
        public static float Budget(AgentState state, Knowledge.EdgeClass edgeClass, float learnedDuration, float corridorLength, float distance);
    }

    public enum ExecutorStatus { NotStarted, Running, Completed, Failed }

    /// 一類 edge 的執行器。四個實作：Walk、Drop、VaultClimb、Jump。
    /// 執行器不處理失敗後的補救，只回報結果；也不直接寫移動，只透過 IMotionDriver。
    public interface IEdgeExecutor
    {
        Knowledge.EdgeClass Class { get; }
        /// 開始前的最後檢查（例如引擎的 Vault 偵測）。失敗視為「沒嘗試的失敗」。
        bool CanBegin(in ExecutionContext context, out string reason);
        void Begin(in ExecutionContext context);
        ExecutorStatus Tick(in ExecutionContext context, float dt, out ExecutionProgress progress);
        void Abort(in ExecutionContext context, string reason);
    }

    public struct ExecutionContext
    {
        public EFT.BotOwner Bot;
        public Knowledge.TraversalEdge Edge;
        public bool Reverse;
        public IMotionDriver Driver;
        public float Now, StartedAt;
    }

    public struct ExecutionProgress
    {
        public float Fraction;                      // 0..1，沿軸線或通道的進度
        public float LastAdvanceAt;                 // 用於「1 秒沒有進展」
        public BodySide Side;                       // 失敗時仲裁者用來判斷身體位置
        public string Phase;                        // 種類專屬，例如 "airborne"、"climbing"
        public string FailureReason;
    }

    public enum BodySide { EntrySide, Middle, ExitSide }

    // RC169c 加 DoorInteraction、RC170 加 NativeAction、RC171h 加 PostureChange（蹲姿閘門等身體蹲下）
    public enum StopIntent { None, ArrivedAtWaitSpot, PlayerCommand, Combat, Medical, Dead, DoorInteraction, NativeAction, PostureChange }

    /// 唯一的移動寫入者。所有寫入經過 FollowerControlBackend 的登記呼叫點。
    public interface IMotionDriver
    {
        bool TryAcquire(EFT.BotOwner bot, object owner, out MotionLease lease);
        void Release(in MotionLease lease, bool carryUntilConsumerWrites);

        /// 朝世界方向移動。內部做轉向速率限制與速度延續。direction 不可為零向量。
        void Move(in MotionLease lease, Vec3 worldDirection, Knowledge.Gait gait, float pose);
        void Face(in MotionLease lease, Vec3 worldDirection);

        /// 唯一能寫零輸入的方法。intent 為 None 時拒絕並記錄 v2.zeroInput.violation。
        void Stop(in MotionLease lease, StopIntent intent);

        bool IsLeased(EFT.BotOwner bot);

        // ---- RC171h 姿勢通道（實作：MotionDriver.Posture.cs）----
        /// 租約期間把 Bot 維持在 pose（0 最低～1 站立）。每幀呼叫，可重複。第一次呼叫記下持有前的姿勢，趴著的 Bot 先起身。
        /// 持有期間姿勢守衛擋下其他寫入者（BotOwner.SetPose、BotMover.SetPose／TargetPose、BotLay.TryLay），記下最後一次要求的值。
        bool HoldPose(in MotionLease lease, float pose);
        /// 結束持有，把延後的姿勢（沒有就用持有前的姿勢，再沒有就站立）寫回。回傳寫回的值，沒有持有回傳 NaN。
        /// Release、ReleaseAll、ReleaseAllExcept 與「租約已失效」的下一幀都會自動做這件事，所以任何離開路徑都會恢復姿勢。
        float ReleasePose(in MotionLease lease, string reason);
        /// 持有期間守衛擋下的次數（沒有持有回傳 -1）。
        int PoseRefusals(in MotionLease lease);
        /// 持有的姿勢在守衛沒擋任何寫入的情況下升高 = 有寫入者繞過守衛。本局隱藏 area 26（CrouchHidden），記 v2.pose.bypass。
        bool NotePoseLost(in MotionLease lease, float level);
    }

    public struct MotionLease { public int BotInstanceId; public long Generation; public bool Valid; }
}
```

---

## 6. Crowd

```csharp
namespace BotTraversal.CoreV2.Crowd
{
    public enum PortalZone { None, Entry, Crossing, Exit }

    public enum AdmissionResult { Granted, WaitForEntryZone, WaitForExitClear, WaitBodyBlocked }

    /// 以 edge 為單位的入口許可。放行只看身體位置，不用計時器。
    public interface IPortalAdmission
    {
        AdmissionResult RequestEntry(int edgeId, EFT.BotOwner bot, out int queueIndex);     // 進入口區
        AdmissionResult RequestCrossing(int edgeId, EFT.BotOwner bot);                      // 開始 Execute
        void ReportZone(int edgeId, EFT.BotOwner bot, PortalZone zone, float pastSettleMetres);
        void Leave(int edgeId, EFT.BotOwner bot, string reason);
        void Tick(float now);                                                                // 清除失效的佔用（Bot 死亡、離開）
    }

    /// 純函式，供離線模擬 N 隻 Bot。
    public static class PortalAdmissionPolicy
    {
        public struct Occupant { public int BotId; public PortalZone Zone; public float PastSettleMetres; public float AlongCorridor; }
        public struct Input
        {
            public Knowledge.EdgeClass Class;
            public float CorridorWidth;
            public Occupant[] Occupants; public int OccupantCount;
            public int RequesterId;
            public bool RequestCrossing;
        }
        public const float ExitClearanceMetres = 1.0f;      // RC163 驗證過的值
        public const float CorridorFollowSpacing = 1.5f;
        public static AdmissionResult Decide(in Input input);
    }

    public interface IWaitSpotPlanner
    {
        /// 第 queueIndex 個等待位置。找不到合格位置回傳 false（Bot 就留在原路徑上慢行）。
        bool TryGetWaitSpot(Knowledge.TraversalEdge edge, bool reverse, int queueIndex, out Vec3 spot);
        /// 位置是否在任何 edge 的入口區或出口區內。碰撞讓位也用它。
        bool IsInsideAnyPortalLane(Vec3 position);
    }

    public enum YieldPriority { Player = 0, Executing = 1, PortalHolder = 2, Moving = 3, Stationary = 4 }

    public static class YieldPolicy
    {
        public struct Body { public int Id; public Vec3 Position, Velocity; public float Radius; public YieldPriority Priority; public bool CanYield; }
        public struct Input { public Body Self, Other; public float Now, LastYieldAt; public int LastYieldSide; public bool HoldCommand; }
        public struct Decision { public bool Yield; public int Side; /* -1 左、+1 右、0 後退 */ public float Distance; public string Reason; }
        public static Decision Decide(in Input input);
    }

    public interface IYieldController
    {
        void Tick(float now);                           // 10Hz
        bool IsYielding(EFT.BotOwner bot);
    }
}
```

---

## 7. Arbitration

```csharp
namespace BotTraversal.CoreV2.Arbitration
{
    public enum FailureClass { NoAttempt, Attempted }

    public enum FailureCause
    {
        // NoAttempt
        ApproachStalled, AlignTimeout, QueueTimeout, EntryInvalid, BodyBlocked, ExecutorRefusedBegin,
        // Attempted
        ExecuteStalled, EngineRejected, FellShort, OffCourse, LandingInvalid
    }

    public struct FailureReport
    {
        public FailureClass Class;
        public FailureCause Cause;
        public int EdgeId;
        public Agent.BodySide Side;
        public float At;
        public string Detail;
    }

    public enum RecoveryStep
    {
        None,
        // NoAttempt
        Restage, RetrySame, RouteAround, RescueSearch,
        // Attempted
        TreatAsPartial, UnstickToNearestEnd, RetryTransient, AlternateTemplate, ZeroShotRescue, ReturnAndRouteAround,
        // 最後一階
        Teleport, ReleaseUnreachable
    }

    /// 每隻 Bot 同時只有一張有效的票。新票發出時舊票作廢。
    public struct RecoveryTicket
    {
        public long Generation;
        public RecoveryStep Step;
        public float IssuedAt, StepDeadline, FinalDeadline;     // FinalDeadline = 失敗時刻 + 8 秒
        public Vec3 GoalAtIssue;                                 // 發票時的領隊位置或目的地；偏離 5m 即作廢
        public int TargetEdgeId;
    }

    public interface IFailureArbiter
    {
        RecoveryTicket Report(EFT.BotOwner bot, in FailureReport report);
        RecoveryTicket Advance(EFT.BotOwner bot, in RecoveryTicket current, bool stepSucceeded, float now);
        bool IsCurrent(EFT.BotOwner bot, in RecoveryTicket ticket);
        void Cancel(EFT.BotOwner bot, string reason);
    }

    /// 純函式：決定下一階。離線測試用模擬時鐘驗證「8 秒內一定到最後一階或成功」。
    public static class FailureLadder
    {
        public struct Input
        {
            public FailureReport Failure;
            public RecoveryStep Previous;
            public bool PreviousSucceeded;
            public float Now, FinalDeadline;
            public Topology.BotCategory Category;
            // 前置條件（由主機端先算好）
            public bool HasRoomToRestage, EntryStillValid, PathExistsWithoutEdge;
            public bool HasAlternateTemplate, HasRescueCandidate; public float RescueSuccessEstimate;
            public bool CauseIsTransient, AlreadyRetried, AlreadyRestaged;
            public bool SettleReachableOnNavMesh;
        }
        public struct Decision { public RecoveryStep Step; public float BudgetSeconds; public string SkippedBecause; }
        public static Decision Next(in Input input);
    }

    public enum WatchdogVerdict { Healthy, Stalled, WrongDirection, LegitimateWait }

    /// 8 秒保證。純函式；主機端每 0.5 秒取樣一次。
    public static class LivenessPolicy
    {
        public struct Sample { public float Time; public Vec3 BotPosition, GoalPosition; public float RemainingPath; public bool PathComplete; }
        public struct Input
        {
            public Sample[] Window; public int WindowCount;     // 最近 8 秒，由舊到新
            public bool HasGoal;                                // 領隊在移動或超出跟隨距離；或有測試目標
            public bool InQueueWithProgress, InCombat, InMedical, HoldCommand, Executing;
            public float FollowDistance;
        }
        public struct Decision { public WatchdogVerdict Verdict; public float UnhealthyFor; public int Stage; /* 0、1（4 秒）、2（8 秒） */ public string Reason; }
        public const float KickSeconds = 4f, FinalSeconds = 8f;
        public const float StallProgressMetres = 1.0f;
        public static Decision Decide(in Input input);
    }

    public interface ILivenessWatchdog
    {
        void Track(EFT.BotOwner bot);
        void Untrack(EFT.BotOwner bot);
        void Tick(float now);
        /// 第 4 秒：取消所有工作並強制重新評估。第 8 秒：傳送或標記失敗。
        event System.Action<EFT.BotOwner, int, WatchdogVerdict> Triggered;
    }

    /// 傳送只有一個入口，內部橋接舊核心已驗證的實作。
    public interface IRecoveryTeleport
    {
        bool TryTeleportToLeader(EFT.BotOwner bot, string reason);
        bool TryTeleportTo(EFT.BotOwner bot, Vec3 position, string reason);
    }
}
```

---

## 8. Host

```csharp
namespace BotTraversal.CoreV2.Host
{
    public enum CoreScope { Off, TestBotsOnly, AllNonPitBots, IncludingPitFollowers }

    public enum CoreOwner { None, Legacy, V2 }

    /// 一隻 Bot 只屬於一個核心。舊核心的入口用它跳過 v2 的 Bot。
    public static class CoreSelector
    {
        public static CoreOwner OwnerOf(EFT.BotOwner bot);
        public static bool IsV2(EFT.BotOwner bot);
    }

    public enum LodTier { T0Leased, T1Tracking, T2EligibleIdle, T3Ineligible }

    public interface IAgentScheduler
    {
        void OnBotSpawned(EFT.BotOwner bot);
        void OnBotRemoved(EFT.BotOwner bot);
        bool TryGetAgent(EFT.BotOwner bot, out Agent.TraversalAgent agent);
        LodTier TierOf(EFT.BotOwner bot);
        Topology.BotCategory Classify(EFT.BotOwner bot);
        void Tick(float now, float dt);             // 依等級分配更新
    }

    /// 每幀預算（毫秒）與計數上限。數值來自 F12 進階設定。
    public struct FrameBudget
    {
        public int MaxPathScans;                    // 預設 8
        public int MaxLinkOperations;               // 預設 20
        public float RescueAndScannerMs;            // 預設 0.2
        public float LodRadiusMetres;               // 預設 150
    }

    /// 接線與每幀順序。由 BotTraversalPlugin.Update 呼叫。
    public static class CoreV2Host
    {
        public static void RaidStarted(string mapId);
        public static void RaidEnded();
        /// 順序：OriginResolver.BeginFrame → Publisher.Tick → Scheduler.Tick（Agent）→
        /// PortalAdmission.Tick → YieldController.Tick → Watchdog.Tick → Perf 取樣。
        public static void Tick(float now, float dt);
    }

    public interface IPerfSampler
    {
        System.IDisposable Measure(string subsystem);   // using (perf.Measure("gate")) { ... }
        void Flush(float now);                          // 每 5 秒寫一筆 perf.frame
    }
}
```

### F12 設定（新增）

| 分類 | 鍵 | 型別 | 預設 |
|---|---|---|---|
| Bot Traversal | 07 Core v2 範圍 | `CoreScope` | `Off`（依 Roadmap 逐步調整） |
| Bot Traversal | 08 私有 NavMesh Link | bool | false（RC166 起為 true） |
| Bot Traversal | 09 碰撞讓位 | 關閉／只讓玩家／也讓隊友 | 也讓隊友 |
| Bot Traversal | 10 讓位距離 | float 0.8～1.5 | 1.0 |
| Bot Traversal 進階 | 一般 Bot 可用的種類 | `LinkAreas` | Walk、Drop、VaultClimb、Jump |
| Bot Traversal 進階 | 戰鬥中允許 Traversal | bool | false |
| Bot Traversal 進階 | 感染者使用 Traversal | bool | false |
| Bot Traversal 進階 | LOD 範圍 | float | 150 |
| Bot Traversal 進階 | 自動發現（實驗） | bool | false |
| Test Tools | Bot 種類、控制來源、產生快捷鍵、目標模式、套用對象、目標快捷鍵、清除快捷鍵 | — | 見 Roadmap RC167 |

---

## 9. 與舊核心的橋接點

原則：橋接檔案放在 `src/Core/`，是 `FollowerTraversalTestRuntime` 的 partial 或獨立的靜態類別，**只包一層既有函式**，不新增決策邏輯。不修改 `FollowerTraversalTestRuntime.cs` 本體。

### 9.1 唯讀橋接（Core v2 讀舊核心）

| 橋接 | 檔案（新增） | 包裝的既有成員 | 用途 |
|---|---|---|---|
| 是否為 PIT 隊友、領隊是誰 | `FollowerCoreV2ReadBridge.cs` | `BossPlayers.IsFollower`、`bot.BotFollower.BossToFollow` | 分類、可見範圍 |
| 舊核心是否正在處理這隻 Bot | 同上 | `TryGetActiveProbe`、路線任務與恢復狀態的現有查詢 | 8 秒保證排除合理等待；`CoreSelector` |
| 玩家示範事件 | `FollowerCoreV2EpisodeBridge.cs` | 舊記錄器完成一筆示範時的既有事件寫入點 | 產生候選 edge（PIT 切換前） |
| 觀測 | 既有 `FollowerDiagnosticsV2Bridge.cs` | `WriteDiagnosticsV2Event` 等 | v2 事件寫入同一個檔案 |

### 9.2 動作橋接（Core v2 要求舊核心做既有的事）

| 橋接 | 檔案（新增） | 包裝的既有成員 | 用途 |
|---|---|---|---|
| 取消舊核心在這隻 Bot 上的所有工作 | `FollowerLivenessBridge.cs` | `ClearCapabilityRouteWorkForTeleport(bot, reason)`、`PrepareForManualRegroup(bot)` 的取消部分 | 8 秒保證第 4 秒 |
| Recovery 傳送 | 同上 | `PrepareForAutomaticRecoveryTeleport(bot, reason)`、`FollowerSafeTeleport` | 8 秒保證第 8 秒；v2 仲裁最後一階 |
| 強制 PIT 重新評估跟隨 | 既有 `FollowerMovingLeaderFollowBridge.cs` | `MovingLeaderFollow.Apply` 使用的 `nextFollowUpdateAt` 反射 | 8 秒保證第 4 秒 |

### 9.3 舊核心需要的小修改（判斷式擴充，不是新邏輯）

| 位置 | 修改 |
|---|---|
| `BotTraversalPlugin.Update` 的每隻 Bot 迴圈 | `if (CoreSelector.IsV2(bot)) continue;`；另外呼叫 `CoreV2Host.Tick` |
| `FollowerMovementWriterAuthorityPatch.cs` 的 4 處 `BossPlayers.IsFollower(bot)` 判斷 | 改成「是 PIT 隊友而且不歸 v2」；歸 v2 的 Bot 改由 `IMotionDriver.IsLeased` 決定 |
| `FollowerTraversalTestPatch.cs` 的 5 個防止拉回 NavMesh 的 patch | 生效條件加上「或 Core v2 在 Execute／Exit」 |
| `FollowerControlBackend`／`FollowerControlSiteCatalog` | 登記 `MotionDriver` 的新呼叫點 |
| `FollowerRuntimeNavMeshLinks.cs` | 保持為空殼；發布只經過 `PrivateLinkPublisher` |

每一項修改都要有對應的 QA 檢查遷移（catalog 數量、DLL 接線序列），不能刪除既有檢查。

---

## 10. 公開橋接 API（給其他模組，RC173）

> RC173k：v1 已交付（查詢、`TraversalStarted`／`TraversalEnded`、`Suppress`），給模組作者的說明見 `docs/Api-ForModAuthors.md`。下面的 `RegisterSimpleMover`／`RegisterMover` 排在 RC173l。

> RC173l：v2 已交付（`ApiVersion = 2`）：`RegisterSimpleMover`、`RegisterMover`、`ITraversalMover` 照下面的簽名；另外加了 `OpenPathScope(bot)`，完整登記的模組在這個範圍內的 `CalculatePath` 才看得到 link（BT 呼叫它的 `ResumeAt`／`ResumeToDestination`／`Repath` 時也看得到）。實作在 `src/CoreV2/Api/ExternalMovers.cs`，純規則在 `ApiPolicy`。「`suspend` 之後仍寫入移動就停用」的偵測排在 RC173m；目前 BT 持有身體時 `Player.Move` 守衛本來就只接受 BT 的寫入。

第 2～9 節的型別都是 `internal`。對外只公開這一節，命名空間 `BotTraversal.Api`，並維持向後相容（只加不改）。
其他模組以軟相依使用：用 `Chainloader.PluginInfos` 確認 BT 已載入後再呼叫，或以反射呼叫。

```csharp
namespace BotTraversal.Api
{
    public static class TraversalApi
    {
        public const int ApiVersion = 1;

        /// Core v2 是否啟用、私有 link 是否可用。
        public static bool IsActive { get; }

        // ---- 簡易登記：模組只需要告訴 BT 誰由它驅動，以及如何暫停與接回 ----
        /// drives：這隻 Bot 現在是否由這個模組驅動。
        /// getDestination：這隻 Bot 目前要去哪裡（沒有就回傳 false）。
        /// suspend：BT 接手時呼叫；模組停止寫入移動，但不要清除自己的目標。
        /// resume：BT 完成時呼叫，參數是 Bot 目前的位置；模組從這裡重新走向原目的地。
        public static IDisposable RegisterSimpleMover(
            string moverId,
            Func<EFT.BotOwner, bool> drives,
            TryGetDestination getDestination,
            Action<EFT.BotOwner> suspend,
            Action<EFT.BotOwner, UnityEngine.Vector3> resume);

        public delegate bool TryGetDestination(EFT.BotOwner bot, out UnityEngine.Vector3 destination);

        // ---- 完整登記：和內建轉接器相同的能力 ----
        public static IDisposable RegisterMover(ITraversalMover mover);

        // ---- 唯讀查詢與事件：讓其他模組在 BT 接手期間不要搶控制 ----
        public static bool IsTraversing(EFT.BotOwner bot);
        public static event Action<EFT.BotOwner, TraversalInfo> TraversalStarted;
        public static event Action<EFT.BotOwner, TraversalInfo, bool /*success*/> TraversalEnded;

        // ---- 選用：模組可以要求暫時不要對某隻 Bot 使用 Traversal（例如劇情演出中） ----
        public static IDisposable Suppress(EFT.BotOwner bot, string reason);
    }

    /// 公開版的轉接器介面。BT 內部用一個包裝類別把它接到 IMovementConsumerAdapter。
    public interface ITraversalMover
    {
        string Id { get; }
        bool Drives(EFT.BotOwner bot);
        /// corners 為目前的路徑，currentIndex 為正前往的轉角，revision 在路徑物件改變時不同。
        bool TryGetActivePath(EFT.BotOwner bot, out UnityEngine.Vector3[] corners, out int currentIndex,
                              out UnityEngine.Vector3 destination, out int revision);
        event Action<EFT.BotOwner> PathChanged;
        void Suspend(EFT.BotOwner bot);
        /// 回傳 true 代表已從 cornerIndexAfter 繼續原路徑；false 代表 BT 應改用重新發出目的地。
        bool ResumeAt(EFT.BotOwner bot, int revision, int cornerIndexAfter);
        void ResumeToDestination(EFT.BotOwner bot, UnityEngine.Vector3 destination);
        /// 用指定的 areaMask 重新計算目前的路徑（外洩偵測與繞路用）。
        bool Repath(EFT.BotOwner bot, int areaMask);
    }

    public struct TraversalInfo
    {
        public string Kind;                 // "WalkThrough"、"DropDown"、"Vault"、"Climb"、"Jump"
        public UnityEngine.Vector3 Entry, Exit;
        public float ExpectedSeconds;
    }
}
```

規則：

- **簡易登記的運作方式：** BT 用模組回報的目的地，以該 Bot 看得到的 area 自己算一條路徑，找出預定經過點。Bot 接近助跑點時 BT 呼叫 `suspend` 接手，完成後呼叫 `resume`。模組自己的路徑不會含 link（它的查詢起點雖然是合格 Bot，但簡易登記的 Bot 在閘門上一律視為看不到 link），所以不會有外洩。
- **完整登記：** 該模組的查詢看得到 link，因此必須能讓 BT 讀到路徑並做外洩檢查；這是它比簡易登記多出來的責任。
- **保護：** 每個回呼都包在 try/catch 內。任何回呼丟出例外，或 `suspend` 之後模組仍持續寫入移動（由 `Player.Move` 守衛偵測），該登記立刻停用，對應的 Bot 回到「沒有轉接器」。
- **優先順序：** 同一隻 Bot 有多個轉接器回報 `Drives` 時，外部登記優先於內建的 BotMover 轉接器（因為外部移動器通常會先暫停 BotMover）。
- `adapter.status` 會列出每個外部登記的 `moverId`、等級與狀態。
- 附一份給模組作者的簡短說明與範例（`docs/Api-ForModAuthors.md`，RC173 交付）。

---

## 11. 新增的 Harmony patch 一覽

| 目標 | 類型 | 所屬 | 說明 |
|---|---|---|---|
| `UnityEngine.AI.NavMesh.CalculatePath(Vector3, Vector3, int, NavMeshPath)` | prefix | `NavQueryGate` | 改寫 `areaMask` |
| `UnityEngine.AI.NavMesh.CalculatePath(Vector3, Vector3, NavMeshQueryFilter, NavMeshPath)` | prefix | `NavQueryGate` | 同上（預防性） |
| `BotPathController.SetCurPath(VectorTargetBotPath)` | postfix | BotMover 轉接器 | 路徑變更通知、外洩偵測 |
| `BotMover.ManualFixedUpdate` | 既有 prefix 擴充 | BotMover 轉接器 | 租約期間跳過 |
| `EFT.Player.Move(Vector2)` | prefix | `MotionDriver` | 租約期間只接受 `MotionDriver` 的寫入 |
| SAIN `BotPathDataManual` 的路徑建立與轉角事件 | 反射訂閱或 postfix | SAIN 轉接器 | 找不到成員就停用轉接器 |
| ORBIT `MovementSystem.AssignPath`、`UpdateMovement(Agent)` | postfix、prefix | ORBIT 轉接器 | 找不到成員就停用轉接器 |
| ABPS `AbpsExternalExemptions`（不是 patch，是呼叫） | — | TestTools | 找不到就退回 Harmony 修補 despawn 與上限 |
| `BotsGroup.IsPlayerEnemy`、`AddEnemy`、`CheckAndAddEnemy` | prefix（`Priority.First`） | TestTools | 測試 Bot 的友好關係 |
| `BotOwner.SetPose(float)`、`BotMover.SetPose(float)`、`BotMover.TargetPose` setter、`BotLay.TryLay()` | prefix（`Priority.First`） | `PoseGuard`（RC171h） | 只在 Core v2 Agent 持有蹲姿時擋下其他寫入者，值留到恢復時寫回；沒有持有時只做一次字典計數 |

所有 patch 都在外掛 `Awake` 套用（早於任何 Bot 程式第一次執行），並把套用結果寫入 `session.header`。
