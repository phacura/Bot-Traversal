# PIT Fireteam 相容契約（RC171b 起）

## 為什麼改

RC171 之前，BT 只認「完全相同」的 PIT 版本：

- 獨立版 PIT 只接受 `0.9.1` 與 `1.1.1` 兩個字串；
- Follow 步態接手只接受兩個審查過的 FollowAction 模組 MVID。

PIT Fireteam 1.1.2（raid 20261116-103339）一出來，BT 讀取的成員一個都沒變，但版本字串與 MVID 變了，結果：

- adapter.status 寫 `notAttached`，log 沒有 "Supported standalone PIT detected"；
- `[RC105 Follow gait] PIT build differs…`：Follow 交接、RC160 移動中跟隨、步態滯後全部關閉；
- 隊友不走 BT 的學習路線（Traversal 失效）。

RC171b 改成 **看契約，不看版本**：PIT 更新後只要 BT 讀取的成員還在、簽章相同，所有功能照常運作；
少了任何一個，BT 會在 log 寫出缺哪一個成員，並把隊友完整交還 PIT（不會半套接手）。

## 准入規則

| 層 | 規則 | 不符合時 |
|---|---|---|
| 身分 | 外掛 GUID `xyz.pit.fireteam`；版本是三段純數字且 ≥ 0.9.1（`PITCompatibilityPolicy.SupportedStandalone`） | `contractMissing:pluginIdentity:<版本>` |
| 內嵌版 | 四段版本（V475 內嵌 0.9.1.242）或含 `pitTeam.Modules.FollowerTraversalTestRuntime` | 走 V475 handoff，不走獨立版橋接 |
| 型別 | `pitTeam.Modules.BossPlayers`、`pitTeam.Components.BotFollowerPlayer` | `contractMissing:<型別>` |
| 指令讀取 | `BotFollowerPlayer.TryPeekActiveCommand(out FollowerCommandType, out Vector3, out float) : bool` | `contractMissing:commandReader` |
| 手動集合 | `pitFireTeam._BotTeleport()`、`teleportKey`（缺了只是不掛 F4 鉤子，橋接仍啟用） | log：manual regroup not hooked |
| Follow 步態 | `FollowAction : CustomLogic`；`GetEffectiveFollowDistance() : float`（實例）；`ApplyFollowChaseMovementState(bool) : void`；`Follow(bool, float) : void`（`FollowGaitContractHolds`） | `[RC171b Follow gait] PIT FollowAction contract incomplete…`，PIT 自己的 Follow 與步態保留 |
| 跟隨距離 | 讀到的值必須是有限數且 1–100 m（PIT 本身夾在 8–30 m） | 這一幀不改 PIT 的參數 |

審查過的 MVID（`ReviewedFollowBuild`）只寫進 log：`reviewed build` 或 `not a reviewed build: contract only`。

## PIT 1.1.2 的兩個行為變更與 BT 的對應

1. **Follow 路徑直接寫 `BotPathController.GoToByWay`**（`FollowAction.Route.cs` 的 `CommitPreparedFollowPath`），
   繞過 `BotOwner.GoToPoint`，也就繞過 BT 的寫入守門（路線租約 CF12、碰撞讓路與休息的拒絕、原始 Follow epoch 收據）。
   - RC171b 在 `BotPathController.GoToByWay(Vector3[], float)` 加上守門：只有「follower ＋ PIT 原始 Follow 呼叫」才判定，判定方式與 `BotOwner.GoToPoint` 完全相同（最後一個角點就是目的地）。
   - EFT 自己的 `BotOwner.GoToPoint` 內部也會走到 GoToByWay（`Mover.GoToPoint → PathFinder.GoToPosition`）。
     BT 用 GoToPoint 的深度計數（第一個 prefix 進、finalizer 出）讓這種已判定過的路徑直接通過，不會重複計數或重複準備。
   - 其他呼叫者（BT、EFT、其他 mod、PIT 的 `FollowerWireMoveAction` 避險移動）一律放行。
   - 統計：`link.gate.stats` 的 `pitFollowWays` / `pitFollowWaysRefused`。
2. **PIT 自己的衝刺滯後**（`followSprintRequested`，與 RC105 一樣 +1 / −2 m），並會衝刺到新的隊形位置（`FollowAction.Formation.cs`）。
   - 偵測到這個欄位時，BT 的步態 prefix 不再覆寫，避免取消 PIT 的隊形衝刺；adapter.status 的 `gait` 寫 `PIT's own hysteresis`。

## 驗證

- `QA/Compatibility416`：讀實際安裝的 `pitFireTeam.dll`，檢查上表的簽章、唯讀 getter、`CustomLogic` 基底；
  PIT 用 GoToByWay 時，BT DLL 必須有 `PatchBotPathControllerGoToByWay`。版本與 MVID 只回報。
- `QA/CorridorIntegrity/Replay`：版本准入、契約與距離合理性的純函式。
- `QA/CorridorIntegrity/Test-Ingress.ps1` ＋ `Test-FaultDetection.ps1`：IL 檢查契約在任何 Patch 之前、GoToByWay 守門順序，拿掉呼叫的突變體必須被抓到。
- `QA/RC169/Tests` 第 27 節：靜態 pin 與純規則。

## PIT 再更新時

1. 把新版 `pitFireTeam.dll` 放進遊戲，跑完整 `QA/Run-CorridorQA.ps1`。
2. Compatibility416 通過 → 不需要改 BT。
3. 失敗會寫出缺的成員 → 只在 BT 的轉接層（`LegacyPITCompatibility`、`FollowerCapabilityFollowGaitHost`、`FollowerMovementWriterAuthorityPatch`）對應，`FollowerTraversalTestRuntime` 不放功能邏輯。
