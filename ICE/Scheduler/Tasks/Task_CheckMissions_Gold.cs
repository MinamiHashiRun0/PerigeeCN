using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game.WKS;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using ICE.Sounds;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.Dailies;
using ICE.Utilities.GatheringHelper;
using ICE.Utilities.GatheringHelper.RouteLoader;
using System.Collections.Generic;
using System.Linq;
using static ECommons.UIHelpers.AddonMasterImplementations.AddonMaster;

namespace ICE.Scheduler.Tasks
{
    /// <summary>
    /// Perigee's part of the mission picker: Gold Completion's pick (GoldPick / GoldPickPool and its log line), Red Alert
    /// gathering / fishing missions accepted before travelling, and missions the game won't let us accept for now.
    /// Kept apart from ICE's file so upstream changes merge cleanly.
    /// </summary>
    internal static partial class Task_CheckMissions
    {
        /// <summary>Perigee: Red Alert gathering / fishing missions are accepted before the trip to the site.</summary>
        private static bool AcceptBeforeTravel(CosmicHelper.CosmicInfo sheetInfo)
            => sheetInfo.IsCritical && (sheetInfo.IsGatherMission || sheetInfo.IsFishMission);

        /// <summary>
        /// Perigee: travel to a gathering or fishing mission's spot. For a Red Alert (critical) mission the spots are at
        /// the alert site, so use the same travel as the turn-in trip: the Red Alert NPC teleport when the site is far
        /// (see Task_NavmeshMove.FindBestTravel), instead of crossing the moon.
        /// </summary>
        private static void MoveToMissionSpot(Vector3 destination, uint missionId, CosmicHelper.CosmicInfo sheetInfo)
        {
            if (sheetInfo.IsCritical)
                Task_NavmeshMove.Enqueue_RedAlertNavmesh(destination, missionId: missionId);
            else
                Task_NavmeshMove.Enqueue_NavmeshTask(destination);
        }

        // Perigee: missions the game won't let us accept right now: one just abandoned stays on the board, but accepting
        // it gives an error toast ("complete another mission first"). Marked when abandoning (NoteAbandoned), or after
        // refused accepts as a fallback. Skipped by the pickers until another mission
        // is completed (ClearAcceptBlocks), until its window closes (a weather / timed mission's next window brings a
        // new one that can be accepted), or after a long fallback time.
        private static readonly Dictionary<uint, DateTime> _acceptBlocked = new();
        private static uint _acceptMission;
        private static int _acceptTries;
        private const int AcceptTriesToBlock = 5;
        private static readonly TimeSpan AcceptBlockFor = TimeSpan.FromHours(3);
        private static uint _verifyMission;
        private static uint _verifyJob;
        private static long _verifySince;
        private static uint _jobChangeMission;
        private static uint _jobChangeJob;
        private static long _jobChangeSince;
        private const int JobChangeTimeoutMs = 12000;
        private const int GrabVerifyTimeoutMs = 12000;

        /// <summary>How long a refused mission stays skipped: to the end of its open window if it has one, else the fallback.</summary>
        private static DateTime AcceptBlockedUntil(uint missionId)
        {
            var until = DateTime.UtcNow + AcceptBlockFor;
            if (Utilities.Conditions.ConditionSoon.All(new[] { missionId }).FirstOrDefault(w => w.FromUtc <= DateTime.UtcNow && w.ToUtc > DateTime.UtcNow) is { } window
                && window.ToUtc.AddMinutes(1) < until)
                until = window.ToUtc.AddMinutes(1);
            return until;
        }

        /// <summary>A mission is being abandoned: the game won't take it again until another mission is completed, so skip it
        /// from the start instead of learning that from refused accepts.</summary>
        internal static void NoteAbandoned(uint missionId)
        {
            if (missionId != 0)
                _acceptBlocked[missionId] = AcceptBlockedUntil(missionId);
        }

        /// <summary>A mission was completed: the game lets abandoned missions be accepted again.</summary>
        internal static void ClearAcceptBlocks() => _acceptBlocked.Clear();

        /// <summary>True while the game refuses this mission (see <see cref="_acceptBlocked"/>).</summary>
        internal static bool AcceptBlocked(uint missionId)
        {
            if (!_acceptBlocked.TryGetValue(missionId, out var until))
                return false;
            if (DateTime.UtcNow < until)
                return true;
            _acceptBlocked.Remove(missionId);
            return false;
        }

        /// <summary>Abort the current mission choice, cool it down briefly, and let GoldPick choose again.</summary>
        private static bool AbortGrabSelection(uint missionId, string reason)
        {
            IceLogging.Warning($"[Gold Grab] mission={missionId} {reason}; returning to mission picker", "[Check Missions: Grab]");
            _acceptBlocked[missionId] = DateTime.UtcNow.AddSeconds(15);
            _verifyMission = 0;
            _jobChangeMission = 0;
            P.TaskManager.Tasks.Clear();
            SchedulerMain.State = IceState.GrabMission;
            return true;
        }

        /// <summary>
        /// After equipping the chosen job and travelling, wait until the mission agent is actually showing that
        /// job's board and the chosen mission is present before allowing InitiateMission.
        /// </summary>
        private static bool? PrepareMissionForGrab(uint missionId, uint job)
        {
            string tag = "[Check Missions: Prepare Grab]";
            if (CosmicHelper.CurrentLunarMission == missionId)
            {
                _verifyMission = 0;
                return true;
            }
            if (CosmicHelper.CurrentLunarMission != 0)
                return AbortGrabSelection(missionId, $"another mission became active ({CosmicHelper.CurrentLunarMission})");

            long now = Environment.TickCount64;
            if (_verifyMission != missionId || _verifyJob != job)
            {
                _verifyMission = missionId;
                _verifyJob = job;
                _verifySince = now;
                IceLogging.Info($"verify start mission={missionId} chosenJob={job} playerJob={(uint)Player.Job}", tag);
            }

            if ((uint)Player.Job != job)
                return AbortGrabSelection(missionId, $"job changed before verification: expectedJob={job} actualJob={(uint)Player.Job}");
            if (!PlayerHelper.IsScreenReady())
            {
                if (now - _verifySince > GrabVerifyTimeoutMs)
                    return AbortGrabSelection(missionId, $"screen not ready during verification: expectedJob={job}");
                return false;
            }

            int selectedJob = AgentWKSMissionEx.SelectedJobId();
            if (selectedJob != (int)job)
            {
                if (EzThrottler.Throttle("PerigeeCN.GoldVerifyJobTab", 250))
                    CorrectJobTab(job);
                if (now - _verifySince > GrabVerifyTimeoutMs)
                    return AbortGrabSelection(missionId, $"cannot select job tab {job}");
                return false;
            }

            if (!(GenericHelpers.TryGetAddonMaster<WKSMission>("WKSMission", out var missionUi) && missionUi.IsAddonReady))
            {
                ReOpenMissionUi(tag);
                if (now - _verifySince > GrabVerifyTimeoutMs)
                    return AbortGrabSelection(missionId, $"mission window not ready for job {job}");
                return false;
            }

            var available = CosmicHandler.All_AvailableMissions();
            if (!available.Contains(missionId))
            {
                // Give the agent time to rebuild its lists, then retry; never call the setter every frame.
                if (EzThrottler.Throttle("PerigeeCN.GoldRefreshJobBoard", 500))
                    CorrectJobTab(job);
                if (now - _verifySince > GrabVerifyTimeoutMs)
                    return AbortGrabSelection(missionId, $"mission not on chosen job board: job={job} visible={available.Count}");
                return false;
            }

            int elapsed = (int)(now - _verifySince);
            _verifyMission = 0;
            IceLogging.Info(
                $"verify ok mission={missionId} chosenJob={job} actualJob={(uint)Player.Job} selectedJob={selectedJob} " +
                $"visible={available.Count} elapsed={elapsed}ms", tag);
            return true;
        }

        /// <summary>Perigee: the last mission accepted only to be abandoned for a re-roll (not a gold try).</summary>
        internal static uint RerollMissionId { get; private set; }

        /// <summary>
        /// Perigee: Gold Completion's pick, across the critical, provisional and standard boards at once. Skips missions
        /// that are stopped for this character (crafter ran out of materials twice with its current gear, GoldRecord);
        /// takes Red Alert missions first (they don't wait), then the least recently missed — missions never missed
        /// (untried, or only golded spawners) before ones missed lately, so luck-based missions (fishing chains) keep
        /// getting tries without blocking the rest — then the best gold record.
        /// </summary>
        private static bool? GoldPick()
        {
            string tag = "[Check Missions: Gold Completion]";
            if (!(CosmicHandler.CanQueryMissionsWithoutUi() || (GenericHelpers.TryGetAddonMaster<WKSMission>("WKSMission", out var ui) && ui.IsAddonReady)))
            {
                ReOpenMissionUi(tag);
                return false;
            }
            // A Red Alert likely about to start (or on) on another moon with criticals you need: go there first.
            if (GoldHop.TryRedAlertHop())
                return true;
            if (GoldPool.Active)
                return GoldPickPool(tag);
            if (!CorrectJobTab(Mission_Settings.SelectedJob) ||
                AgentWKSMissionEx.SelectedJobId() != (int)Mission_Settings.SelectedJob)
                return false;
            if (GpWait.IsGatherer(Mission_Settings.SelectedJob) && GpWait.Blocked)
            {
                if (EzThrottler.Throttle("Gold Completion: GP refill", 60_000))
                    IceLogging.Info($"Gold Completion: waiting for GP to refill ({Utilities.Conditions.RedAlerts.Span(DateTime.UtcNow + GpWait.Remaining())})", tag);
                return true;
            }

            var cid = (ulong)Player.CID;
            var prio = C.MissionTypePrio;
            var available = new HashSet<uint>();
            if (prio.Contains(MissionTypes.Critical))
                available.UnionWith(CosmicHandler.Critical_AvailableMissions());
            if (prio.Contains(MissionTypes.Provisional))
                available.UnionWith(CosmicHandler.Provisional_AvailableMissions());
            if (prio.Contains(MissionTypes.Standard))
                available.UnionWith(CosmicHandler.Basic_AvailableMissions());

            var stopped = new List<uint>();
            var candidates = new List<uint>();
            foreach (var (kind, ids) in MissionLibrary)
            {
                if (kind is MissionKind.Master or MissionKind.Unknown)
                    continue;
                foreach (var id in ids)
                {
                    if (!available.Contains(id) || candidates.Contains(id) || stopped.Contains(id) || AcceptBlocked(id))
                        continue;
                    if (GoldRecord.Stopped(cid, id))
                        stopped.Add(id);
                    else
                        candidates.Add(id);
                }
            }

            if (stopped.Count > 0 && EzThrottler.Throttle("Gold Completion: stopped list", 60_000))
                IceLogging.Info($"Up but stopped (ran out of materials {GoldRecord.DepletedToStop}x with this gear): " +
                    string.Join(", ", stopped.Select(id => $"[{id}] {CosmicHelper.SheetMissionDict[id].Name}")), tag);

            var pick = candidates
                .OrderByDescending(id => CosmicHelper.SheetMissionDict[id].IsCritical)
                .ThenBy(id => GoldRecord.LastMiss(cid, id))
                .ThenByDescending(id => GoldRecord.Get(cid, id) is { } r ? GoldRecord.Odds(r) ?? 0.5 : 0.5)
                .FirstOrDefault();
            if (pick == 0)
            {
                IceLogging.Info("Gold Completion: nothing to take on the board right now", tag);
                if (EzThrottler.Throttle("Conditions log: nothing up", 60_000))
                    Utilities.Conditions.ConditionsLog.Write("nothing_up", ("pool", false), ("stopped", stopped.Count), ("boardUp", available.Count));
                return true;
            }

            var info = CosmicHelper.SheetMissionDict[pick];
            var rec = GoldRecord.Get(cid, pick);
            var chosenJob = info.Jobs.Contains(Mission_Settings.SelectedJob)
                && Player.GetLevel((Job)Mission_Settings.SelectedJob) >= info.Level
                ? Mission_Settings.SelectedJob
                : GoldPool.ChooseJob(info, GoldPool.Crystals());
            if (chosenJob == 0)
            {
                IceLogging.Warning($"Gold Completion: no eligible job for [{pick}] {info.Name}", tag);
                _acceptBlocked[pick] = DateTime.UtcNow.AddSeconds(15);
                return true;
            }
            IceLogging.Info($"Gold Completion pick: [{pick}] {info.Name}" +
                (rec == null ? " (no record yet)" : $" ({GoldRecord.Text(rec)})"), tag);
            LogGoldPick(pick, "one class", candidates.Count, rec);
            GoldHop.Reset();
            Mission_Settings.SelectedJob = chosenJob;
            Insert_GrabMissionTask(pick, chosenJob);
            return true;
        }

        /// <summary>
        /// Perigee: Gold Completion across crafters and gatherers (GoldPool). Reads every job's board from memory,
        /// makes one candidate with one chosen job from the boards that actually offer it, skips stopped missions and
        /// collecting missions still waiting for GP, then ranks Red Alert, rare conditions, the user's job priority,
        /// window expiry and the gold record in that order. The chosen job is used for class change and accept.
        /// </summary>
        private static bool? GoldPickPool(string tag)
        {
            if (!DailiesMissionState.TryRead(out var boards))
                return false;

            var cid = (ulong)Player.CID;
            var crystals = GoldPool.Crystals();
            var prio = C.MissionTypePrio;
            var stopped = new List<uint>();
            var offered = new Dictionary<uint, HashSet<uint>>(); // mission → jobs whose boards actually offer it
            foreach (var (boardJob, jm) in boards)
            {
                if (!GoldPool.InPool(boardJob))
                    continue;
                var up = new List<uint>();
                if (prio.Contains(MissionTypes.Critical))
                    up.AddRange(jm.Critical);
                if (prio.Contains(MissionTypes.Provisional))
                {
                    up.AddRange(jm.Provisional);
                    up.AddRange(jm.Sequential);
                }
                if (prio.Contains(MissionTypes.Standard))
                    up.AddRange(jm.Basic);
                foreach (var id in up)
                {
                    if (AcceptBlocked(id) || stopped.Contains(id) || !CosmicHelper.SheetMissionDict.TryGetValue(id, out var m) || m.Jobs.Count == 0)
                        continue;
                    if (GoldRecord.Stopped(cid, id))
                    {
                        if (!stopped.Contains(id))
                            stopped.Add(id);
                        continue;
                    }
                    if (!offered.TryGetValue(id, out var boardJobs))
                        offered[id] = boardJobs = new HashSet<uint>();
                    boardJobs.Add(boardJob);
                }
            }

            if (stopped.Count > 0 && EzThrottler.Throttle("Gold Completion: stopped list", 60_000))
                IceLogging.Info($"Up but stopped (ran out of materials {GoldRecord.DepletedToStop}x with this gear): " +
                    string.Join(", ", stopped.Select(id => $"[{id}] {CosmicHelper.SheetMissionDict[id].Name}")), tag);

            // A golded spawner whose sequential is already up is done: take the sequential (it used to re-gold the
            // spawner, which the better gold record favored, and replace the sequential each time).
            var upAll = boards.Values.SelectMany(jm => jm.Basic.Concat(jm.Provisional).Concat(jm.Sequential).Concat(jm.Critical)).ToHashSet();
            foreach (var id in offered.Keys.ToList())
                if (CosmicHandler.MissionStatus(id) == CosmicHelper.Status.Gold && GoldPool.ChainAfter(id).Any(upAll.Contains))
                    offered.Remove(id);

            var candidates = new Dictionary<uint, GoldPool.GoldCandidate>();
            var gpWaiting = 0;
            foreach (var (id, boardJobs) in offered)
            {
                var offeredMission = CosmicHelper.SheetMissionDict[id];
                var chosenJob = GoldPool.ChooseWantedJob(cid, id, offeredMission, crystals, boardJobs);
                if (chosenJob == 0)
                    continue;
                // Check GP with the job that will actually gather. A long wait hands back to this picker so a
                // crafter mission can run meanwhile; never enqueue the same gatherer again into a hand-back loop.
                if (GpWait.IsGatherer(chosenJob) && GpWait.WaitBeforeSetOff(offeredMission) > TimeSpan.Zero)
                {
                    gpWaiting++;
                    continue;
                }
                candidates[id] = new GoldPool.GoldCandidate(id, chosenJob, chosenJob);
            }
            if (gpWaiting > 0 && EzThrottler.Throttle("Gold Completion: GP refill", 60_000))
                IceLogging.Info($"{gpWaiting} gathering mission(s) up, waiting for GP to refill ({Utilities.Conditions.RedAlerts.Span(DateTime.UtcNow + GpWait.Remaining())})", tag);

            var current = (uint)Player.Job;
            // JobPrio is the user's actual gatherers/crafters policy. Crystal and role ordering only break ties or
            // cover jobs missing from the list. The chosen job below is reused for every later operation.
            var left = GoldPool.Progress().ToDictionary(p => p.Job, p => p.Left);
            bool RareNow(uint id) => Utilities.Conditions.ConditionSoon.Pick(new[] { id }) is { } c
                && c.FromUtc <= DateTime.UtcNow && Utilities.Conditions.ConditionSoon.IsRare(c);
            // Classes an ungolded mission golds at once: a dual-class mission counts for both, so it goes first.
            int Classes(uint id) => CosmicHandler.MissionStatus(id) == CosmicHelper.Status.Gold ? 1
                : Math.Max(1, CosmicHelper.SheetMissionDict[id].Jobs.Count(GoldPool.InPool));
            // A golded spawner counts as missed when the mission it leads to was (re-golding I is how a failed III
            // comes back, so it waits like III would).
            DateTime ChainMiss(uint id)
            {
                var own = GoldRecord.LastMiss(cid, id);
                if (CosmicHandler.MissionStatus(id) != CosmicHelper.Status.Gold)
                    return own;
                foreach (var t in GoldPool.SpawnsWanted(cid, id, crystals))
                    if (GoldRecord.LastMiss(cid, t) > own)
                        own = GoldRecord.LastMiss(cid, t);
                return own;
            }
            var picked = candidates.Values
                .OrderByDescending(c => CosmicHelper.SheetMissionDict[c.MissionId].IsCritical)
                .ThenByDescending(c => RareNow(c.MissionId))
                // User job priority is authoritative. The old crystal-first rule is only a fallback.
                .ThenBy(c => GoldPool.JobPriorityIndex(c.Job))
                .ThenBy(c => GoldPool.ClassRank(c.Job, crystals))
                // A weather / timed mission that's up now goes before what's always there: its window closes, the
                // others wait. A miss doesn't move it back while the window lasts.
                .ThenByDescending(c => CosmicHelper.SheetMissionDict[c.MissionId] is var mi && (mi.IsWeather || mi.IsTimed))
                .ThenByDescending(c => Classes(c.MissionId))
                // Within a group: untried / never missed first, then the least recently missed (a mission that just
                // failed waits behind a fresh one on another crystal class), then the crystal class closest to done.
                .ThenBy(c => ChainMiss(c.MissionId))
                .ThenBy(c => crystals.Contains(c.Job) ? left.GetValueOrDefault(c.Job, int.MaxValue) : 0)
                .ThenBy(c => CosmicHandler.MissionStatus(c.MissionId) == CosmicHelper.Status.Gold) // ungolded before spawners
                .ThenByDescending(c => c.Job == current)
                .ThenByDescending(c => GoldRecord.Get(cid, c.MissionId) is { } r ? GoldRecord.Odds(r) ?? 0.5 : 0.5)
                .ThenBy(c => c.Job)
                .FirstOrDefault();
            if (picked.MissionId == 0)
            {
                if (EzThrottler.Throttle("Gold Completion: nothing up", 30_000))
                    IceLogging.Info("Gold Completion: nothing ready for the pool to take on the boards right now", tag);
                if (EzThrottler.Throttle("Conditions log: nothing up", 60_000))
                    Utilities.Conditions.ConditionsLog.Write("nothing_up", ("pool", true), ("stopped", stopped.Count),
                        ("crystals", string.Join(",", crystals.Select(j => ((Job)j).ToString()))));
                return true;
            }

            var pick = picked.MissionId;
            var job = picked.Job;
            var info = CosmicHelper.SheetMissionDict[pick];
            var rec = GoldRecord.Get(cid, pick);
            var why = CosmicHandler.MissionStatus(pick) == CosmicHelper.Status.Gold ? ", golded: spawns an ungolded sequential"
                : !GoldPool.IsCrafter(job) ? ", gatherer" : crystals.Contains(job) ? ", soul crystal" : ", untried (no soul crystal)";
            IceLogging.Info($"Gold Completion pick: {(Job)job} [{pick}] {info.Name}{why}" +
                $" jobs=[{string.Join(",", info.Jobs)}] chosenJob={job} boardJob={picked.BoardJob} jobPrio={GoldPool.JobPriorityIndex(job)}" +
                (rec == null ? " (no record yet)" : $" ({GoldRecord.Text(rec)})"), tag);
            LogGoldPick(pick, why.TrimStart(',', ' '), candidates.Count, rec);
            GoldHop.Reset();
            GoldPool.AnnounceDone();
            Mission_Settings.SelectedJob = job;
            Insert_GrabMissionTask(pick, job);
            return true;
        }

        /// <summary>Conditions log: a Gold Completion pick, how long after arriving / the last hop, and the candidates.</summary>
        private static void LogGoldPick(uint pick, string why, int candidates, global::ICE.ConfigFiles.Config.MissionGoldRecord? rec)
        {
            if (!Utilities.Conditions.ConditionsLog.Enabled)
                return;
            var f = new List<(string, object?)>(Utilities.Conditions.ConditionsLog.Mission(pick))
            {
                ("why", why), ("candidates", candidates), ("record", rec == null ? null : GoldRecord.Text(rec)),
                ("minutesSinceArrival", Math.Round((DateTime.UtcNow - Utilities.Conditions.ConditionsWatch.ArrivedUtc).TotalMinutes, 1)),
                ("minutesSinceHop", GoldHop.LastHopUtc == DateTime.MinValue ? null : (double?)Math.Round((DateTime.UtcNow - GoldHop.LastHopUtc).TotalMinutes, 1)),
                ("lastHopKind", GoldHop.LastHopKind),
            };
            Utilities.Conditions.ConditionsLog.Write("pick", f.ToArray());
        }
    }
}
