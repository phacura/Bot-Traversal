using dnlib.DotNet;
using System.Security.Cryptography;
using System.Text.Json;
var dll=Path.GetFullPath(args[0]);var output=Path.GetFullPath(args[1]);
var game="D:/Games/SIT_DIR/SPT AKI 4.1.6/EscapeFromTarkov_Data/Managed";
var plugins="D:/Games/SIT_DIR/SPT AKI 4.1.6/BepInEx/plugins";
var core="D:/Games/SIT_DIR/SPT AKI 4.1.6/BepInEx/core";
var resolver=new AssemblyResolver {EnableTypeDefCache=true};var ctx=new ModuleContext(resolver);resolver.DefaultModuleContext=ctx;
foreach(var dir in new[]{Path.GetDirectoryName(dll)!,game,core,plugins+"/spt",plugins+"/SAIN",plugins+"/DrakiaXYZ-BigBrain",plugins+"/pitFireTeam"})resolver.PreSearchPaths.Add(dir);
using var module=ModuleDefMD.Load(dll,new ModuleCreationOptions(ctx));
using var g=ModuleDefMD.Load(game+"/Assembly-CSharp.dll",new ModuleCreationOptions(ctx));
using var pit=ModuleDefMD.Load(plugins+"/pitFireTeam/pitFireTeam.dll",new ModuleCreationOptions(ctx));
var checks=new List<string>();void Check(bool ok,string name){if(!ok)throw new Exception(name);checks.Add(name);}
TypeDef T(ModuleDef m,string name)=>m.Find(name,false)??throw new Exception("Missing type "+name);
MethodDef M(TypeDef t,string name,params string[] p)=>t.Methods.SingleOrDefault(m=>m.Name==name&&m.MethodSig.Params.Select(x=>x.FullName).SequenceEqual(p))??throw new Exception("Missing signature "+t.FullName+"::"+name+"("+string.Join(",",p)+")");
// RC171b migration: these were exact pins (assembly 1.1.1.0, MVID 084ae5d2..., plugin "1.1.1") and failed with PIT 1.1.2
// installed although every member BT reads was unchanged. BT admits a standalone PIT by its contract since RC171b, so
// the version / module identity are reported, and the contract below (signatures, read-only getter, lookups) decides.
var plugin=T(pit,"pitTeam.pitFireTeam");var attr=plugin.CustomAttributes.Single(a=>a.AttributeType.FullName=="BepInEx.BepInPlugin");
var pitVersion=attr.ConstructorArguments[2].Value.ToString()!;
Check(attr.ConstructorArguments[0].Value.ToString()=="xyz.pit.fireteam","PIT GUID");
Check(pitVersion.Split('.').Length==3&&Version.TryParse(pitVersion,out var pv)&&pv>=new Version(0,9,1),"PIT plugin version "+pitVersion+" is a plain standalone release >= 0.9.1 (contract-admitted)");
bool reviewedMvid=pit.Mvid==new Guid("084ae5d2-4ba7-4f08-ad73-d22b300816e8")||pit.Mvid==new Guid("e77f8971-589a-4c6d-bee9-07a778a2b081");
checks.Add("PIT module "+pit.Mvid+(reviewedMvid?" (reviewed build)":" (not a reviewed build: contract only)"));
Check(pit.Find("pitTeam.Modules.FollowerTraversalTestRuntime",false)==null,"PIT has no competing embedded traversal runtime");
var follow=T(pit,"pitTeam.BigBrain.Actions.FollowAction");
var distance=M(follow,"GetEffectiveFollowDistance");Check(distance.ReturnType.FullName=="System.Single","follow distance getter float");
Check(!distance.Body.Instructions.Any(i=>i.OpCode.Name is "stfld" or "stsfld"),"follow distance getter remains read-only");
Check(distance.Body.Instructions.Where(i=>i.Operand is IMethod).Select(i=>((IMethod)i.Operand).Name.ToString()).All(n=>n is "get_Value" or "Clamp" or ".ctor" or "get_HasValue" or "GetValueOrDefault"),"follow distance getter has only configuration and clamp calls");
M(follow,"Follow","System.Boolean","System.Single");checks.Add("PIT ordinary Follow signature");
M(follow,"ApplyFollowChaseMovementState","System.Boolean");checks.Add("PIT gait signature");
Check(follow.BaseType!=null&&follow.BaseType.FullName=="DrakiaXYZ.BigBrain.Brains.CustomLogic","PIT FollowAction stays a BigBrain CustomLogic");
// RC171b: PIT 1.1.2 commits its Follow path through BotPathController.GoToByWay, past BotOwner.GoToPoint (BT's writer
// guard); BT must then guard GoToByWay too
var followWrites=follow.Methods.Concat(follow.NestedTypes.SelectMany(n=>n.Methods)).Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Where(i=>i.Operand is IMethod).Select(i=>(IMethod)i.Operand).ToList();
bool pitGoToByWay=followWrites.Any(m=>m.Name=="GoToByWay"&&m.DeclaringType.FullName=="BotPathController");
M(T(g,"BotPathController"),"GoToByWay","UnityEngine.Vector3[]","System.Single");checks.Add("game BotPathController::GoToByWay(Vector3[], float)");
// RC191 migration: Core v2's own CrowdWriteGuard.GoToByWay guards it (the legacy authority is no longer installed)
// (was: t.Name=="FollowerMovementWriterAuthorityPatch"&&t.Methods.Any(m=>m.Name=="PatchBotPathControllerGoToByWay"))
Check(!pitGoToByWay||module.GetTypes().Any(t=>t.Name=="CrowdWriteGuard"&&t.Methods.Any(m=>m.Name=="GoToByWay")),"PIT FollowAction GoToByWay path writes are guarded by BT ("+(pitGoToByWay?"PIT uses GoToByWay":"PIT uses GoToPoint only")+")");
bool nativeHysteresis=follow.Fields.Any(f=>f.Name=="followSprintRequested"&&f.FieldType.FullName=="System.Boolean");
checks.Add("PIT gait hysteresis: "+(nativeHysteresis?"PIT's own (followSprintRequested)":"none (BT keeps RC105 hysteresis)"));
var follower=T(pit,"pitTeam.Components.BotFollowerPlayer");var peek=M(follower,"TryPeekActiveCommand","pitTeam.Components.FollowerCommandType&","UnityEngine.Vector3&","System.Single&");Check(peek.ReturnType.FullName=="System.Boolean","command reader signature and return type");
var lookup=M(T(pit,"pitTeam.Modules.BossPlayers"),"GetFollowerByProfileId","System.String");Check(lookup.IsStatic&&lookup.ReturnType.FullName==follower.FullName,"follower lookup stays authoritative");
var teleport=M(plugin,"_BotTeleport");Check(!teleport.IsStatic&&teleport.ReturnType.FullName=="System.Void","manual regroup instance void boundary");
Check(teleport.Body.Instructions.Any(i=>i.Operand is IMethod m&&m.Name=="Teleport"&&m.DeclaringType.FullName=="EFT.Player"),"PIT F4 still consumes Player.Teleport boundary");
Check(plugin.Fields.Any(f=>f.Name=="teleportKey"&&f.IsStatic),"PIT manual shortcut metadata");
foreach(var x in new[]{("BotMover","ManualFixedUpdate",Array.Empty<string>()),("BotMover","method_12",Array.Empty<string>()),("BotMover","SetPlayerToNavMesh",new[]{"UnityEngine.Vector3"}),("BotMover","CastFromPos",new[]{"UnityEngine.Vector3","System.Boolean"}),("BotMoverImpostor","OnMotionApplied",new[]{"UnityEngine.CollisionFlags","UnityEngine.Vector3"}),("BotLocalAvoidance","ManualUpdate",Array.Empty<string>()),("EFT.MovementContext","ApplyMotion",new[]{"UnityEngine.Vector3","System.Single"}),("EFT.ClientPlayerMovementContext","ApplyMotion",new[]{"UnityEngine.Vector3","System.Single"}),("EFT.MovementState","OnStateMove",new[]{"System.Single"}),("EFT.MovementContext","set_SprintSpeed",new[]{"System.Single"})}){M(T(g,x.Item1),x.Item2,x.Item3);checks.Add("game hook "+x.Item1+"::"+x.Item2);}
foreach(var x in new[]{("BotData","_owner"),("BotMover","_allowTeleport"),("BotMover","_linkedToNavmeshInitially"),("BotMover","_prevPosLinkedTime"),("BotMover","_prevSuccessLinkedFrom"),("PlayerOverlapManager","_headColliderExtrusion"),("PlayerOverlapManager","_cameraColliderExtrusion"),("EFT.MovementContext","_player"),("EFT.Vaulting.VaultingComponent","_isAutoVaultingSettingEnable")})Check(T(g,x.Item1).Fields.Any(f=>f.Name==x.Item2),"game field "+x.Item1+"::"+x.Item2);
Check(T(g,"BotMoverImpostor").BaseType.FullName=="BotMover","motion integrator retains BotMover ownership");
Check(M(T(g,"BotMoverImpostor"),"OnMotionApplied","UnityEngine.CollisionFlags","UnityEngine.Vector3").Body.Instructions.Any(i=>i.Operand is IMethod m&&m.Name=="SetPlayerToNavMesh"),"motion integrator still contains guarded NavMesh projection");
M(T(g,"EFT.MovementContext"),"CalculatePoseLevelValues","System.Single","UnityEngine.Vector3","System.Single","System.Boolean","System.Single&","UnityEngine.Vector3&");checks.Add("read-only native posture capsule formula signature");
// RC169: installed ORBIT 3.1.1 - every member BT reaches by reflection (RC167 ORBIT target mode, RC168 test-bot exclusion).
resolver.PreSearchPaths.Add(plugins+"/ORBIT");
using var orbit=ModuleDefMD.Load(plugins+"/ORBIT/ORBIT.dll",new ModuleCreationOptions(ctx));
var orbitPlugin=orbit.GetTypes().Single(t=>t.CustomAttributes.Any(a=>a.AttributeType.FullName=="BepInEx.BepInPlugin"));
// RC173i migration: the installed ORBIT is recorded, not pinned (was =="3.1.1"; the user installed ORBIT 3.2.0) - BT finds ORBIT by shape,
// so every member check below is what must hold for any ORBIT version
var orbitVersion=orbitPlugin.CustomAttributes.Single(a=>a.AttributeType.FullName=="BepInEx.BepInPlugin").ConstructorArguments[2].Value.ToString();
Check(System.Version.TryParse(orbitVersion,out var orbitV)&&orbitV>=new System.Version(3,1,1),"ORBIT plugin version "+orbitVersion+" (3.1.1 or later)");
var orbitManager=T(orbit,"Orbit.Core.OrbitManager");
Check(orbitManager.Fields.Any(f=>f.Name=="_botRoster"&&!f.IsStatic&&f.FieldType.FullName=="Orbit.Core.BotRoster"),"ORBIT OrbitManager._botRoster (BotRoster)");
Check(orbitManager.Fields.Any(f=>f.Name=="MovementSystem"&&!f.IsStatic&&f.FieldType.FullName=="Orbit.Systems.MovementSystem"),"ORBIT OrbitManager.MovementSystem");
Check(M(T(orbit,"Orbit.Core.BotRoster"),"GetAgent","EFT.BotOwner").ReturnType.FullName!="System.Void","ORBIT BotRoster.GetAgent(BotOwner)");
var moveToByPath=T(orbit,"Orbit.Systems.MovementSystem").Methods.Single(m=>m.Name=="MoveToByPath");
var urgency=moveToByPath.MethodSig.Params.Count==8?moveToByPath.MethodSig.Params[6].ToTypeDefOrRef().ResolveTypeDef():null;
Check(!moveToByPath.IsStatic&&urgency!=null&&urgency.IsEnum&&urgency.Fields.Any(f=>f.Name=="Medium"),"ORBIT MovementSystem.MoveToByPath(agent, destination, pose, speed, prone, sprint, urgency.Medium, styledTravel)");
var excludedRole=M(T(orbit,"Orbit.Brain.OrbitBrainLayer"),"IsExcludedRole","EFT.BotOwner");
Check(excludedRole.IsStatic&&excludedRole.ReturnType.FullName=="System.Boolean","ORBIT OrbitBrainLayer.IsExcludedRole(BotOwner) static bool (test-bot exclusion postfix)");
// RC237: the game's vault notice for the vaults BT starts - BT implements the game's vault parameters interface (its members must
// stay these seven), finds the player's one field of that type by type (no name) and calls the player's public virtual OnVaulting
var vaultParams=T(g,"EFT.Vaulting.IVaultingParameters");
Check(vaultParams.IsInterface&&vaultParams.Methods.Select(m=>m.Name.ToString()).OrderBy(n=>n,StringComparer.Ordinal).SequenceEqual(new[]{"GetAutoVaultingStrategy","GetVaultingStrategy","get_AbsoluteForwardVelocity","get_BehindObstacleRatio","get_MaxWeightPointPosition","get_VaultingHeight","get_VaultingLength"}.OrderBy(n=>n,StringComparer.Ordinal)),"game IVaultingParameters has the seven members BT implements");
int vaultFields=0;for(TypeDef t=T(g,"EFT.Player");t!=null;t=t.BaseType?.ResolveTypeDef())vaultFields+=t.Fields.Count(f=>!f.IsStatic&&f.FieldType.FullName=="EFT.Vaulting.IVaultingParameters");
Check(vaultFields==1,"game Player has one IVaultingParameters field (found by type)");
var onVaulting=M(T(g,"EFT.Player"),"OnVaulting");Check(onVaulting.IsPublic&&onVaulting.IsVirtual&&onVaulting.ReturnType.FullName=="System.Void","game Player::OnVaulting() public virtual void");
Check(M(T(g,"EFT.MovementContext"),"TryVaulting").Body.Instructions.Any(i=>i.Operand is IMethod m&&m.Name=="OnVaulting"),"game's own vault (MovementContext::TryVaulting) ends with Player::OnVaulting");
// RC238: the vault speed the notice carries is set first by the game's own rule (its public speed setter with the Vault / Climb
// speed range of the global vaulting settings), and the notice goes to the first version of OnVaulting that is not empty
var setSpeed=T(g,"EFT.MovementContext").Methods.FirstOrDefault(m=>m.Name=="SetVaultingSpeed"&&m.Parameters.Count==3&&m.Parameters[1].Type.FullName=="UnityEngine.Vector2"&&m.Parameters[2].Type.FullName=="EFT.Vaulting.EVaultingStrategy");
Check(setSpeed!=null&&setSpeed.IsPublic&&!setSpeed.IsStatic&&setSpeed.ReturnType.FullName=="System.Void","game MovementContext::SetVaultingSpeed(Vector2, EVaultingStrategy) public void");
var speedGet=M(T(g,"EFT.MovementContext"),"get_VaultingSpeed");Check(speedGet.IsPublic&&speedGet.ReturnType.FullName=="System.Single","game MovementContext::VaultingSpeed public float");
var movesT=T(g,"EFT.GlobalConfiguration/MovesSettings");
Check(T(g,"EFT.GlobalConfiguration").Fields.Any(f=>f.Name=="VaultingSettings"&&f.IsPublic)&&T(g,"EFT.GlobalConfiguration/VaultingGlobalSettings").Fields.Any(f=>f.Name=="MovesSettings"&&f.IsPublic)&&
      movesT.Fields.Any(f=>f.Name=="VaultSettings"&&f.IsPublic)&&movesT.Fields.Any(f=>f.Name=="ClimbSettings"&&f.IsPublic)&&
      T(g,"EFT.GlobalConfiguration/VaultSettings").Fields.Any(f=>f.Name=="SpeedRange"&&f.IsPublic&&f.FieldType.FullName=="UnityEngine.Vector2")&&
      T(g,"EFT.GlobalConfiguration/ClimbSettings").Fields.Any(f=>f.Name=="SpeedRange"&&f.IsPublic&&f.FieldType.FullName=="UnityEngine.Vector2"),
      "game vaulting settings: Vault and Climb SpeedRange (Vector2) public");
Check(T(g,"EFT.VaultState").Methods.Where(m=>m.Name=="Enter"&&m.HasBody).SelectMany(m=>m.Body.Instructions).Any(i=>i.Operand is IMethod m&&m.Name=="OnVault")&&M(T(g,"EFT.MovementContext"),"OnVault").Body.Instructions.Any(i=>i.Operand is IMethod m&&m.Name=="SetVaultingSpeed"),
      "game's Vault state start sets the vault speed (VaultState::Enter -> OnVault -> SetVaultingSpeed)");
var fikaCore=plugins+"/Fika/Fika.Core.dll";
if(File.Exists(fikaCore)){using var fika=ModuleDefMD.Load(fikaCore,new ModuleCreationOptions(ctx));checks.Add("multiplayer mod installed: "+(fika.GetTypes().Any(t=>t.Methods.Any(m=>m.Name=="OnVaulting"&&m.IsVirtual&&!m.IsNewSlot))?"a player type overrides OnVaulting (observers told there)":"no OnVaulting override"));
 // RC238 (a note, not a contract): the player types whose OnVaulting does nothing (only a return) - BT's notice goes past them
 var emptyNotice=fika.GetTypes().Where(t=>t.Methods.Any(m=>m.Name=="OnVaulting"&&m.IsVirtual&&!m.IsNewSlot&&m.HasBody&&m.Body.Instructions.All(i=>i.OpCode.Code==dnlib.DotNet.Emit.Code.Nop||i.OpCode.Code==dnlib.DotNet.Emit.Code.Ret))).Select(t=>t.Name.ToString()).OrderBy(n=>n,StringComparer.Ordinal).ToList();
 checks.Add("multiplayer mod: OnVaulting empty in "+(emptyNotice.Count==0?"no player type":string.Join(", ",emptyNotice))+" (BT's notice uses the first base version with a body)");}
var missing=new List<string>();int resolved=0;
foreach(var mr in module.GetMemberRefs()){
 string assembly=mr.DeclaringType.DefinitionAssembly?.Name??"";
 if(assembly!="Assembly-CSharp")continue;
 bool ok=mr.IsMethodRef?mr.ResolveMethod()!=null:mr.ResolveField()!=null;
 if(!ok)missing.Add(mr.FullName);else resolved++;
}
Check(missing.Count==0,"all direct game member references resolve against installed 4.1.6: "+string.Join(";",missing.Take(5)));
string Hash(string p)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));
File.WriteAllText(output,JsonSerializer.Serialize(new{passed=true,checks=checks.Count,cases=checks,gameMembersResolved=resolved,unresolvedGameMembers=missing,dllSha256=Hash(dll),nativeGameSha256=Hash(game+"/Assembly-CSharp.dll"),pitSha256=Hash(plugins+"/pitFireTeam/pitFireTeam.dll"),pitMvid=pit.Mvid,pitVersion,pitReviewedBuild=reviewedMvid,pitGoToByWay,pitNativeHysteresis=nativeHysteresis,orbitSha256=Hash(plugins+"/ORBIT/ORBIT.dll"),gameExecuted=false,physicsSimulated=false},new JsonSerializerOptions{WriteIndented=true}));
// RC173i migration: the label names the installed ORBIT (was the literal "ORBIT3.1.1")
Console.WriteLine($"PASS {checks.Count} installed SPT4.1.6/PIT{pitVersion}/ORBIT{orbitVersion} metadata contracts; {resolved} game members resolved; no game method executed");
