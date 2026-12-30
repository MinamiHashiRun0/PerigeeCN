using Dalamud.Game.ClientState.Conditions;
using ECommons.GameHelpers;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.GatheringHelper;
using static ECommons.UIHelpers.AddonMasterImplementations.AddonMaster;

namespace ICE.Scheduler.Tasks;

internal partial class Task_NavmeshMove
{
    private static Func<bool?> RedAlertTrip(NpcData.NPCInfo npc, uint missionId)
    {
        var trip = new CnRedTravel(C.Delay_Aethernet ? random.Next(2000,6001) : 400);
        uint territory = Player.Territory.RowId;
        bool Abort(string reason)
        {
            Svc.Log.Warning($"[PG传送] #{missionId} {reason}");
            IceLogging.ChatError(reason + "，已停止 PG，未重试传送。", "[PG传送]");
            SchedulerMain.DisablePlugin();
            return true;
        }
        return () =>
        {
            try
            {
                // The menu closes before the server moves the player. No UI or NPC work in this gap.
                if (trip.InGrace(Environment.TickCount64)) return false;
                if (!Player.Available || !PlayerHelper.IsScreenReady())
                {
                    if (trip.Tick(Environment.TickCount64,false,false,false,true,false,false,false)==CnRedTravel.Action.Stop)
                        return Abort("等待传送画面恢复超时");
                    return false;
                }
                if (Player.Territory.RowId!=territory || CosmicHelper.CurrentLunarMission!=missionId ||
                    !CosmicHelper.SheetMissionDict.TryGetValue(missionId,out var mission) || !mission.IsCritical ||
                    !GatheringUtil.CriticalSpots.TryGetValue(mission.Critical_MapKey,out var site) || site.WorldCords==Vector3.Zero)
                    return Abort("任务或传送目标已变化");
                bool near = Player.DistanceTo(npc.Location_Circle)<5;
                float distance = Player.DistanceTo(site.WorldCords);
                bool talk = GenericHelpers.TryGetAddonMaster<Talk>(out var dialogue) && dialogue.IsAddonReady;
                bool menu = GenericHelpers.TryGetAddonMaster<SelectString>(out var options) && options.IsAddonReady;
                bool yes = GenericHelpers.TryGetAddonMaster<SelectYesno>(out var confirm) && confirm.IsAddonReady;
                bool busy = PlayerHelper.CustomIsBusy || Svc.Condition[ConditionFlag.OccupiedInEvent] ||
                    Svc.Condition[ConditionFlag.OccupiedInQuestEvent] || Player.IsJumping || Player.Mounted;
                var actor = near ? Svc.Objects.FirstOrDefault(x => x.BaseId==npc.NpcId && x.IsTargetable && Player.DistanceTo(x.Position)<6) : null;
                if (near && Player.Mounted && !talk && !menu && !yes && !trip.Started && EzThrottler.Throttle("PG.Red.Dismount",1000)) Utils.Dismount();
                var action = trip.Tick(Environment.TickCount64,near,distance<75,true,busy || (near && actor==null),talk,menu,yes);
                if (action!=CnRedTravel.Action.Wait)
                    Svc.Log.Info($"[PG传送] #{missionId} {action} NPC={npc.NpcId} 距目标={distance:F1} 占用={busy} 对话={talk}/{menu}/{yes}");
                switch (action)
                {
                    case CnRedTravel.Action.Interact:
                        if (actor==null || !C.Perigee_RedAlertNpc) return Abort("传送 NPC 不可用或已关闭");
                        Utils.TargetgameObject(actor);
                        Utils.InteractWithObject(actor);
                        break;
                    case CnRedTravel.Action.Talk: dialogue!.Click(); break;
                    case CnRedTravel.Action.Select:
                        var entries = options!.Entries;
                        if (site.NpcSelector>=entries.Length || !CnRedTravel.IsMenu(entries[site.NpcSelector].Text))
                            return Abort("未识别紧急探索目的地菜单");
                        trip.Destination = entries[site.NpcSelector].Text;
                        entries[site.NpcSelector].Select();
                        break;
                    case CnRedTravel.Action.Confirm:
                        if (!CnRedTravel.IsConfirm(confirm!.Text,trip.Destination)) return Abort("传送确认与目的地不符");
                        confirm.Yes();
                        break;
                    case CnRedTravel.Action.Arrived: return true;
                    case CnRedTravel.Action.Stop: return Abort("等待到达或解除 NPC 交互超时");
                }
                return false;
            }
            catch (Exception e) { return Abort("传送检查异常："+e.GetType().Name); }
        };
    }
}
