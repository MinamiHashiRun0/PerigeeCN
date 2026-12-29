using ECommons.Automation.NeoTaskManager;
using ECommons.Configuration;
using ECommons.GameHelpers;
using ICE.ConfigFiles;
using ICE.IPC;
using ICE.Ui;
using ICE.Utilities.Cosmic_Helper;
using Pictomancy;
using System.Collections.Generic;
using Dalamud.IoC;
using Dalamud.Plugin.Services;
using ICE.Scheduler.Handlers.PictoStuff;
using ICE.Utilities.GatheringHelper.RouteLoader;

namespace ICE;

public sealed partial class ICE : IDalamudPlugin
{
    public static string Name => "Perigee";

    internal static ICE P = null!;
    private Config config;
    public static Config C => P.config;
    public static PctContext PictoService;

    // Missing ECommons PluginService. Update to Svc when ECommons get updated
    [PluginService] public static IUnlockState UnlockState { get; set; } = null!;
    
    public MissionTimer MissionTimer { get; private set; }

    // Window's that I use, base window to the settings... need these to actually show shit 
    internal WindowSystem windowSystem;
    internal MainWindow mainWindow;
    internal OverlayWindow overlayWindow;
    internal DebugWindow debugWindow;
    internal InfoWindow infoWindow;
    internal Window_ExternalDetails externalDetails;

    // Taskmanager from Ecommons
    internal TaskManager TaskManager;

    // Internal IPC's that I use for... well plugins. 
    internal LifestreamIPC Lifestream;
    internal NavmeshIPC Navmesh;
    internal PandoraIPC Pandora;
    internal ArtisanIPC Artisan;
    internal VislandIPC Visland;
    internal AutoHookIPC AutoHook;
    internal IceCosmicExplorationIPC IceIpc;
    internal GlamourerIPC GlamourIpc;
    internal NotificationMasterIPC NotificationIPC;
#if PGCN_EMBEDDED
    private readonly PerigeeCnBridge.Bridge bridge;
#endif

    public ICE(IDalamudPluginInterface pi)
    {
        foreach (var plugin in pi.InstalledPlugins)
            if (plugin.IsLoaded && plugin.InternalName is "Perigee" or "ICE" or "PerigeeCN")
                throw new System.InvalidOperationException($"Perigee CN：请先停用 {plugin.InternalName}，再加载本地版。");
        P = this;
#if PGCN_EMBEDDED
        bridge = new PerigeeCnBridge.Bridge(pi);
        try
        {
            EzConfig.PluginConfigDirectoryOverride = "PerigeeCN";
#endif
        ECommonsMain.Init(pi, P, Module.DalamudReflector, ECommons.Module.ObjectFunctions);
        new ECommons.Schedulers.TickScheduler(Load);
        PictoService = PctService.Initialize(pi);
#if PGCN_EMBEDDED
        }
        catch { bridge.Dispose(); throw; }
#endif
    }
    public void Load()
    {
        // Never migrate ICE's legacy config when using its compatibility name.
        EzConfig.PluginConfigDirectoryOverride = "PerigeeCN";
        config = EzConfig.Init<Config>();
        if (config.ScPgMinMs < 0 || config.ScPgMaxMs < 0 || config.ScPgNearMinMs < 0 || config.ScPgNearMaxMs < 0)
        {
            if (config.ScPgMinMs < 0 || config.ScPgMaxMs < 0)
                (config.ScPgMinMs, config.ScPgMaxMs) = CnScGate.DefaultRange(config.ScDelayMs);
            if (config.ScPgNearMinMs < 0 || config.ScPgNearMaxMs < 0)
                (config.ScPgNearMinMs, config.ScPgNearMaxMs) = CnScGate.DefaultRange(config.ScNearbyMs);
            config.SaveDebounced();
        }
        if (!config.CnSlimLayoutMigrated)
        {
            if (config.CnOverlayBreakpoint == 560 || (!config.CnCompactLayoutMigrated && config.CnOverlayBreakpoint == 760))
                config.CnOverlayBreakpoint = 460;
            config.CnCompactLayoutMigrated = true;
            config.CnSlimLayoutMigrated = true;
            config.SaveDebounced();
        }

        //IPC's that are used
        Lifestream = new();
        Navmesh = new();
        Pandora = new();
        Artisan = new();
        Visland = new();
        AutoHook = new();
        IceIpc = new();
        GlamourIpc = new(Svc.PluginInterface);
        NotificationIPC = new();

        // all the windows
        windowSystem = new();
        mainWindow = new();
        overlayWindow = new();
        debugWindow = new();
        infoWindow = new();
        externalDetails = new();

        EzCmd.Add("/perigee", OnCommand, """
            Open plugin interface
            /perigee help - shows all commands
            /perigee clear - removes all missions
            /perigee stop - stops Perigee
            /perigee start - Starts Perigee
            /perigee add | remove | toggle | only 
            /perigee flag [id] - Opens the map and marks where the area of gathering is.
            """);
        Init();
        Svc.Framework.Update += Tick;
        Svc.Chat.LogMessage += Utilities.Conditions.FishLog.OnLogMessage;
        Svc.PluginInterface.UiBuilder.Draw += OnDraw;

        TaskManager = new(new(showDebug: false, timeLimitMS: 10 * 60 * 3000));
        Svc.PluginInterface.UiBuilder.Draw += windowSystem.Draw;
        Svc.PluginInterface.UiBuilder.OpenMainUi += () =>
        {
            mainWindow.IsOpen = true;
        };
        Svc.PluginInterface.UiBuilder.OpenConfigUi += () =>
        {
            mainWindow.IsOpen = true;
            C.SelectedTab = WindowSelection.MiscSettings;
        };

        Svc.ClientState.TerritoryChanged += OnTerritoryChange;

        // timer stuff
        MissionTimer = new MissionTimer();

        DictionaryCreation();
        Task_Gamba.EnsureGambaWeightsInitialized();
        CosmicHelper.UpdateCriticalWeather();
        TestLoadRoutes();
        CosmicHelper.Task_UpdateRelicMissionInfo();
        GatheringRouteLoader.LoadAllRoutes();

        MigrateConfigSettings();
        _ = Sounds.SoundPlayer.InitializeAsync();

        UpdateMissingGathering();
    }

    private static void Init()
    {
        ExcelHelper.Init();
        ConsumableInfo.Init();
    }

    private readonly CnOverlay overlayVisibility = new();

    private void Tick(object _)
    {
        if (SchedulerMain.State == IceState.Idle || !C.CnSuspendGatherChill) CnGcGuard.Tick(false);
        if (SchedulerMain.State == IceState.Idle)
        {
            if (CnScCraft.Active) CnScCraft.Reset();
            CnCraftGuard.Poll(false);
        }
        CnNearby.Tick();
        var zone = (uint)Svc.ClientState.TerritoryType;
        if (overlayVisibility.Update(Svc.ClientState.IsLoggedIn, Player.Available, zone,
            CosmicMoonRegistry.IsKnownCosmicTerritory(zone), C.ShowOverlay) is bool visible)
            overlayWindow.IsOpen = visible;
        if (SchedulerMain.State == IceState.Idle)
            CnFishing.Stop();
        Utilities.Conditions.ConditionsWatch.Tick();
        Utilities.Conditions.FishLog.Tick();
        if (Player.Available && PlayerHelper.IsInCosmicZone())
        {
            if (EzThrottler.Throttle("Update Character Stats"))
            {
                CosmicHelper.Task_UpdateRelicMissionInfo();
            }
            PlayerHandlers.Tick();
            if (SchedulerMain.State != IceState.Idle && CnCraftGuard.Poll(true) && (!C.CnSuspendGatherChill || CnGcGuard.Tick(true)))
                SchedulerMain.Tick();
            WeatherForecastHandler.Tick();
            Utilities.Dailies.DailiesDoneTracker.Tick();
            Utilities.Conditions.RedAlerts.Tick();
            Utilities.Conditions.MechOps.Tick();

            if (C.FakeIncreaseFisher)
            {
                GlamourIpc.SetClownHead();
            }
            else
            {
                GlamourIpc.ResetClownHead();
            }
        }
        else if (!Player.Available)
        {
            // Moon travel passes through a loading screen with no player: don't stop a run that's travelling.
            if (SchedulerMain.State != IceState.Idle && !MoonTravel.Busy)
                PlayerHandlers.DisablePlugin();
            if (PlayerHandlers.PlayerFirstCosmicZone)
                PlayerHandlers.PlayerFirstCosmicZone = false;
        }

        if (PlayerHelper.IsInCosmicZone())
        {
            GenericManager.Tick();
            TextAdvancedManager.Tick();
            YesAlreadyManager.Tick();
        }
        else
        {
            if (SchedulerMain.State != IceState.Idle && !MoonTravel.Busy)
                SchedulerMain.DisablePlugin();
        }

        if (SchedulerMain.State == IceState.Idle && !GenericManager.Pandora_WasRestored)
        {
            if (EzThrottler.Throttle("Turning on pandora features"))
                GenericManager.RestorePandoraStates();
        }
    }

    private void OnTerritoryChange(uint TerritoryId)
    {
        if (CnScCraft.Active) SchedulerMain.DisablePlugin();
        CnNearby.Stop();
        CnFishing.Stop();
        // The first valid framework tick handles overlay visibility, including hot reload.
    }

    private void OnDraw()
    {
        if (PlayerHelper.IsInCosmicZone() && Player.Available)
        {
            PictoManager.DrawPicto();
        }
    }

    public void Dispose()
    {
        GenericHelpers.Safe(CnScCraft.Reset);
        GenericHelpers.Safe(() => { CnCraftGuard.Poll(false, disposing:true); });
        GenericHelpers.Safe(() => { CnGcGuard.Tick(false, disposing: true); });
#if PGCN_EMBEDDED
        GenericHelpers.Safe(bridge.Dispose);
#endif
        GenericHelpers.Safe(CnNearby.Stop);
        GenericHelpers.Safe(CnFishing.Stop);
        GenericHelpers.Safe(() => Svc.Framework.Update -= Tick);
        GenericHelpers.Safe(() => Svc.Chat.LogMessage -= Utilities.Conditions.FishLog.OnLogMessage);
        GenericHelpers.Safe(() => Svc.PluginInterface.UiBuilder.Draw -= OnDraw);
        GenericHelpers.Safe(() => Svc.PluginInterface.UiBuilder.Draw -= windowSystem.Draw);
        GenericHelpers.Safe(() => Svc.ClientState.TerritoryChanged -= OnTerritoryChange);
        GenericHelpers.Safe(TextAdvancedManager.UnlockTA);
        GenericHelpers.Safe(YesAlreadyManager.Unlock);
        GenericHelpers.Safe(PictoService.Dispose);
        GenericHelpers.Safe(CallbackLogger.Dispose);
        ECommonsMain.Dispose();
        PictoService.Dispose();
    }

    private void OnCommand(string command, string args)
    {
        var subcommands = args.Split(' ');

        if (subcommands.Length == 0 || args == "")
        {
            mainWindow.IsOpen = !mainWindow.IsOpen;
            return;
        }

        var firstArg = subcommands[0];

        if (firstArg.ToLower() == "d" || firstArg.ToLower() == "debug")
        {
            debugWindow.IsOpen = true;
            return;
        }
        else if (firstArg.ToLower() == "i")
        {
            infoWindow.IsOpen = true;
            return;
        }
        else if (firstArg.ToLower() == "s" || firstArg.ToLower() == "settings")
        {
            mainWindow.IsOpen = true;
            C.SelectedTab = WindowSelection.MiscSettings;
            return;
        }
        else if (firstArg.ToLower() == "clear")
        {
            foreach (var mission in C.MissionConfig)
            {
                mission.Value.Enabled = false;
            }
            C.Save();
        }
        else if (firstArg.ToLower() == "stop")
        {
            SchedulerMain.DisablePlugin();
        }
        else if (firstArg.ToLower() == "start")
        {
            SchedulerMain.EnablePlugin();
        }
        else if (firstArg.ToLower() == "add")
        {
            uint[] ids = [.. subcommands.Skip(1).Select(uint.Parse)];
            var idSet = new HashSet<uint>(ids);
            if (ids.Length == 0) return;

            foreach (var id in idSet)
            {
                if (C.MissionConfig.TryGetValue(id, out var mission))
                {
                    mission.Enabled = true;
                }
            }
            C.Save();
        }
        else if (firstArg.ToLower() == "remove")
        {
            uint[] ids = [.. subcommands.Skip(1).Select(uint.Parse)];
            var idSet = new HashSet<uint>(ids);
            if (ids.Length == 0) return;

            foreach (var id in idSet)
            {
                if (C.MissionConfig.TryGetValue(id, out var mission))
                {
                    mission.Enabled = false;
                }
            }
            C.Save();
        }
        else if (firstArg.ToLower() == "toggle")
        {
            uint[] ids = [.. subcommands.Skip(1).Select(uint.Parse)];
            var idSet = new HashSet<uint>(ids);
            if (ids.Length == 0) return;

            foreach (var id in idSet)
            {
                if (C.MissionConfig.TryGetValue(id, out var mission))
                {
                    mission.Enabled = !mission.Enabled;
                }
            }
            C.Save();
        }
        else if (firstArg.ToLower() == "only")
        {
            uint[] ids = [.. subcommands.Skip(1).Select(uint.Parse)];
            var idSet = new HashSet<uint>(ids);
            if (ids.Length == 0) return;

            foreach (var mission in C.MissionConfig.Where(x => x.Value.Enabled))
            {
                mission.Value.Enabled = false;
            }
            foreach (var id in idSet)
            {
                if (C.MissionConfig.TryGetValue(id, out var mission))
                {
                    mission.Enabled = true;
                }
            }
        }
        else if (firstArg.ToLower() == "flag")
        {
            if (subcommands.Length != 2) return;
            if (!PlayerHelper.IsInCosmicZone()) return;

            int missionId = int.Parse(subcommands[1]);
            var info = CosmicHelper.SheetMissionDict.FirstOrDefault(mission => mission.Key == missionId);
            if (info.Value == default) return;
            if (info.Value.MarkerId == 0) return;

            Utils.SetGatheringRing(info.Value.TerritoryId, (int)info.Value.MapPosition.X, (int)info.Value.MapPosition.Y, info.Value.Radius, info.Value.Name);
        }
        else if (firstArg.ToLower() == "help")
        {
            string helpMessage = $"- - Perigee Commands Help - - \n" +
                                 $"/perigee help - show all available commands\n" +
                                 $"/perigee -> opens the main settings\n" +
                                 $"/perigee s -> opens the settings menu\n" +
                                 $" - - - Mission specific - - - \n" +
                                 $"/perigee stop - Stops Perigee\n" +
                                 $"/perigee start - starts Perigee \n" +
                                 $"The rest of the commands work by doing a single id/multiple in a row \n" +
                                 $"EX. /perigee add 10 155 185\n" +
                                 $"/perigee add (ids) - enables select missions\n" +
                                 $"/perigee remove (ids) - removes/disables select missions\n" +
                                 $"/perigee toggle (ids) - toggles select mission ids\n" +
                                 $"/perigee only (ids) - makes only select missions enabled\n" +
                                 $"/perigee flag (id) - opens the map and flags the mission (if it has one).\n";
            Svc.Chat.Print(helpMessage);
        }
        else if (firstArg.ToLower() == "overlay")
        {
            overlayWindow.IsOpen = false;
            overlayWindow.IsOpen = true;
        }
    }

    public void TestLoadRoutes()
    {

    }
}
