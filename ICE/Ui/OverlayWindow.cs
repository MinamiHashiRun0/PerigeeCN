using Dalamud.Game.Text;
using Dalamud.Interface;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using ICE.Ui.MainUi;
using ICE.Ui.MainUi.Settings;
using ICE.Ui.MainUi.Settings.Settings_Misc;
using ICE.ConfigFiles;
using ICE.Utilities.Conditions;
using ICE.Utilities.Cosmic_Helper;
using ICE.Utilities.Dailies;
using ICE.Utilities.ImGuiTools;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using static ICE.Utilities.Cosmic_Helper.CosmicHelper;

namespace ICE.Ui
{
    internal partial class OverlayWindow : Window
    {
        public OverlayWindow() : base("Perigee 悬浮窗###Perigee Overlay")
        {
            Flags = ImGuiWindowFlags.None;
            RespectCloseHotkey = false;
     
            P.windowSystem.AddWindow(this);
            TitleBarButtons.Add(
                new()
                {
                    ShowTooltip = () => ImGui.SetTooltip("Overlay Settings"),
                    Icon = FontAwesomeIcon.Cog,
                    IconOffset = new(1, 1),
                    Click = _ => ImGui.OpenPopup("OverlaySettingsPopup")
                });
        }

        public override void PreDraw()
        {
            Flags = C.Overlay_AutoResize
                ? ImGuiWindowFlags.AlwaysAutoResize
                : ImGuiWindowFlags.None;

            if (C.Overlay_AutoResize)
            {
                var minWidth = ImGui.CalcTextSize(new string('A', 30)).X + ImGui.GetStyle().WindowPadding.X * 2;
                ImGui.SetNextWindowSizeConstraints(new Vector2(minWidth, 0), new Vector2(float.MaxValue, float.MaxValue));
            }
        }

        public void Dispose()
        {
            P.windowSystem.RemoveWindow(this);
        }

        internal float LastWidth { get; private set; }
        private bool wide;
        private bool layoutChanged;

        public override void Draw()
        {
            LastWidth = ImGui.GetWindowWidth();
            if (ImGui.BeginPopup("OverlaySettingsPopup"))
            {
                SettingsUi.OverlaySettings();
                ImGui.EndPopup();
            }

            SelectableSidebar.AutoSelectClass(C.AutoPickCurrentJob);
            SelectableSidebar.AutoSelectMoonUpdate(C.AutoSelectMoon);

            MissionDetails();
            if (C.ScEnabled && C.ScOverlay && CnScCraft.Active)
            {
                ImGui.TextWrapped($"SC ｜ {CnScCraft.Status}");
                if (AddonHelper.IsAddonActive("Synthesis")) ImGui.TextWrapped(CnScLink.Advice());
            }

            bool showRelic = ShowRelicProgress();
            bool hasProgress = showRelic || C.ShowCurrentScore || C.ShowTotalScore ||
                (C.ShowMasteryScore && Player.Territory.RowId == CosmicMoonRegistry.Auxesia.TerritoryId);
            var next = CnOverlay.Wide(C.CnOverlayResponsive, C.Overlay_AutoResize, wide, LastWidth, C.CnOverlayBreakpoint, hasProgress);
            layoutChanged = next != wide;
            wide = next;
            if (wide)
            {
                ImGui.Separator();
                float progressWidth = CnOverlay.ProgressWidth(ImGui.GetContentRegionAvail().X);
                if (ImGui.BeginTable("##PGCN.Overlay.Columns", 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.NoSavedSettings))
                {
                    try
                    {
                        ImGui.TableSetupColumn("##conditions", ImGuiTableColumnFlags.WidthStretch, 1f);
                        ImGui.TableSetupColumn("##progress", ImGuiTableColumnFlags.WidthFixed, progressWidth);
                        ImGui.TableNextRow();
                        ImGui.TableSetColumnIndex(0);
                        DrawWeatherTable();
                        ImGui.PushTextWrapPos(0f);
                        try { DrawOverview(); } finally { ImGui.PopTextWrapPos(); }
                        ImGui.TableSetColumnIndex(1);
                        ClassExpDetails();
                        if (showRelic) DrawRelicProgress();
                    }
                    finally { ImGui.EndTable(); }
                }
                return;
            }
            DrawWeatherTable();
            ClassExpDetails();
            DrawOverview();
            if (showRelic) DrawRelicProgress();
        }

        private void DrawWeatherTable()
        {
            if (ImGui.BeginTable("Weather/Time Info", 4, (wide ? ImGuiTableFlags.SizingStretchProp : ImGuiTableFlags.SizingFixedFit) | ImGuiTableFlags.Borders))
            {
                if (wide)
                {
                    ImGui.TableSetupColumn("##Planets", ImGuiTableColumnFlags.WidthFixed, 25f);
                    ImGui.TableSetupColumn("##Icons", ImGuiTableColumnFlags.WidthFixed, Math.Max(23f, ImGui.GetFontSize()+3));
                    ImGui.TableSetupColumn("当前", ImGuiTableColumnFlags.WidthStretch, 0.36f);
                    ImGui.TableSetupColumn("接下来", ImGuiTableColumnFlags.WidthStretch, 0.64f);
                }
                else
                {
                    ImGui.TableSetupColumn("##Planets");
                    ImGui.TableSetupColumn("##Icons");
                    ImGui.TableSetupColumn("Current");
                    ImGui.TableSetupColumn("Next");
                }

                ImGui.TableHeadersRow();

                foreach (var planet in Planets)
                {
                    if (planet.IsEnabled())
                    {
                        WeatherForcastForTerritory((ushort)planet.TerritoryId, planet.Asset);
                        TimedMissionDetailsForTerritory(planet.TerritoryId, planet.Asset);
                    }
                }

                ImGui.EndTable();
            }

        }

        private void NextForecastIcon(int index, int perLine)
        {
            if (index > 0 && (!wide || index % perLine != 0)) ImGui.SameLine(0, 2);
        }

        internal static void DrawModeSelectPopup(string popupId)
        {
            if (ImGui.BeginPopup(popupId))
            {
                MainWindow.ModeSelection();

                ImGui.EndPopup();
            }
        }
        private void MissionDetails()
        {
            var settingsIcon = C.Overlay_UseCogsIcon ? FontAwesomeIcon.Cogs : FontAwesomeIcon.Home;
            ImGui.PushFont(UiBuilder.IconFont);
            var iconWidth = ImGui.CalcTextSize(FontAwesomeIcon.Cogs.ToIconString()).X;
            ImGui.PopFont();
            var buttonSize = new Vector2(iconWidth + ImGui.GetStyle().FramePadding.X * 2, 0);
            if (ImGuiEx.IconButton(settingsIcon, "##OpenICE", buttonSize))
            {
                P.mainWindow.IsOpen = true;
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.BeginTooltip();
                ImGui.Text("Open Perigee");
                ImGui.EndTooltip();
            }
            ImGui.SameLine();
            if (ImGuiEx.IconButton(FontAwesomeIcon.ListUl, "##OverlayModeSelect", buttonSize))
            {
                ImGui.OpenPopup("Overlay Mode Select");
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.BeginTooltip();
                ImGui.Text("Change mode");
                ImGui.EndTooltip();
            }
            DrawModeSelectPopup("Overlay Mode Select");
            // Cosmodrome drone search — any hub with HasCosmodrome (Oizys, Auxesia); same button logic for all
            if (CosmicMoonRegistry.TryGetMoon(Player.Territory.RowId, out var hubMoon) && hubMoon.HasCosmodrome)
            {
                ImGui.SameLine();
                bool droneActive = SchedulerMain.State == IceState.ArtifactSearch;
                if (droneActive)
                    ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.2f, 0.6f, 0.2f, 1.0f));
                if (ImGuiEx.IconButton(FontAwesomeIcon.SearchLocation, "##DroneFinder", buttonSize))
                {
                    if (droneActive)
                        SchedulerMain.DisablePlugin();
                    else
                        SchedulerMain.State = IceState.ArtifactSearch;
                }
                if (droneActive)
                    ImGui.PopStyleColor();
                if (ImGui.IsItemHovered())
                {
                    ImGui.BeginTooltip();
                    ImGui.Text(droneActive ? "Stop Drone Finder" : "Run Drone Finder");
                    ImGui.EndTooltip();
                }
            }
            ImGui.SameLine();

            var modeName = C.SelectedMode switch
            {
                ModeSelect.Standard => "Standard",
                ModeSelect.RelicMode => "Relic Grind",
                ModeSelect.LevelMode => "Leveling Grind",
                ModeSelect.AgendaMode => "Cosmic Agenda",
                ModeSelect.MissionGoldMode => "Gold Completion Grind",
                ModeSelect.DailiesMode => "Dailies",
                _ => C.SelectedMode.ToString(),
            };
            var state = SchedulerMain.State switch
            {
                IceState.Idle => "待机", IceState.Start => "准备中", IceState.GrabMission => "接取任务",
                IceState.ExecutingMission => "执行任务", IceState.AbandonMission => "放弃任务", IceState.ForceTurnin => "强制交纳",
                IceState.ScoreCheck => "检查评分", IceState.ManualMode => "手动模式", IceState.Waiting => "等待中",
                IceState.HubReturn => "返回基地", IceState.Repair => "修理", IceState.Gambling => "宇宙好运道",
                IceState.RelicTurnin => "提交研究数据", IceState.Spiritbond => "精制魔晶石", IceState.Shopping => "购物",
                IceState.ArtifactSearch => "无人机搜索", IceState.Craft => "制作中", IceState.Gather => "采集中",
                IceState.Fish => "捕鱼中", IceState.DualClass => "双职业任务", IceState.ScoringMission => "任务计分",
                IceState.AnimationLock => "等待动作结束", IceState.TurninMission => "交纳任务", _ => SchedulerMain.State.ToString()
            };
            ImGui.Text($"{modeName} - {state}");

            // Start/Stop toggle
            bool running = SchedulerMain.State != IceState.Idle;
            if (running)
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.2f, 0.6f, 0.2f, 1.0f));
            if (ImGuiEx.IconButton(running ? FontAwesomeIcon.Stop : FontAwesomeIcon.Play, "##StartStop", buttonSize))
            {
                if (running)
                    SchedulerMain.DisablePlugin();
                else
                    SchedulerMain.EnablePlugin();
            }
            if (running)
                ImGui.PopStyleColor();
            if (ImGui.IsItemHovered())
            {
                ImGui.BeginTooltip();
                ImGui.Text(running ? "Stop" : "Start");
                ImGui.EndTooltip();
            }

            // Stop after current mission toggle
            ImGui.SameLine();
            bool stopAfter = Mission_Settings.StopAfterCurrent;
            if (stopAfter)
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.8f, 0.5f, 0.0f, 1.0f));
            if (ImGuiEx.IconButton(FontAwesomeIcon.StepForward, "##StopAfterCurrent", buttonSize))
            {
                Mission_Settings.StopAfterCurrent = !Mission_Settings.StopAfterCurrent;
            }
            if (stopAfter)
                ImGui.PopStyleColor();
            if (ImGui.IsItemHovered())
            {
                ImGui.BeginTooltip();
                ImGui.Text(Mission_Settings.StopAfterCurrent ? "Stop after current mission: ON" : "Stop after current mission: OFF");
                ImGui.EndTooltip();
            }

            ImGui.SameLine();

            if (CosmicHelper.SheetMissionDict.TryGetValue(CosmicHelper.CurrentLunarMission, out var missionName) && SchedulerMain.State != IceState.AbandonMission)
            {
                var missionText = $"[{CosmicHelper.CurrentLunarMission}] {missionName.Name}";
                if (missionText.Length > 35)
                    missionText = missionText[..32] + "...";
                ImGui.Text(missionText);
            }
            else if (SchedulerMain.State == IceState.ArtifactSearch)
            {
                if (CosmicMoonRegistry.TryGetDronebit(Player.Territory.RowId, out var dronebit))
                {
                    PlayerHelper.GetItemCount(dronebit.boxId, out var count);

                    ImGui.Text($"Dronebox Count: {count:N0}");
                }
            }
            else
            {
                ImGui.Text("No mission");
            }
#if DEBUG
            if (C.ShowDebugGatherInfo)
            {
                ImGui.Text($"采集点总数：{Mission_Settings.nodeTotal}");
                ImGui.Text($"采集点计数：{Mission_Settings.nodeCounter}");
            }
#endif
        }
        private static HashSet<uint> GetOverlayJobFilter()
        {
            if (C.Overlay_FilterByCurrentJob)
                return new HashSet<uint> { (uint)Player.Job };
            if (C.Overlay_FilterJobs.Count > 0)
                return C.Overlay_FilterJobs;
            return null;
        }

        private static Dictionary<uint, List<KeyValuePair<uint, CosmicInfo>>> GetExPlusTokenWeatherMissions(uint territoryId)
        {
            var jobFilter = GetOverlayJobFilter();
            var result = new Dictionary<uint, List<KeyValuePair<uint, CosmicInfo>>>();
            foreach (var kvp in SheetMissionDict)
            {
                var mission = kvp.Value;
                if (mission.TerritoryId == territoryId
                    && mission.Rank >= 6
                    && mission.Weather != CosmicWeather.None
                    && mission.TokenItemId != 0
                    && (jobFilter == null || mission.Jobs.Any(j => jobFilter.Contains(j)))
                    && CosmicHelper.WeatherIds.TryGetValue(mission.Weather, out var iconId))
                {
                    var key = (uint)iconId;
                    if (!result.ContainsKey(key))
                        result[key] = new List<KeyValuePair<uint, CosmicInfo>>();
                    result[key].Add(kvp);
                }
            }
            return result;
        }
        private void DrawWeatherIcon(WeatherForecast forecast, Dictionary<uint, List<KeyValuePair<uint, CosmicInfo>>> weatherMissions, string extraTooltip = null)
        {
            if (!Svc.Texture.TryGetFromGameIcon(forecast.IconId, out var weatherIcon))
                return;

            var iconSize = new Vector2(23, 23);
            bool highlight = weatherMissions.ContainsKey(forecast.IconId);

            if (highlight)
            {
                var drawList = ImGui.GetWindowDrawList();
                var pos = ImGui.GetCursorScreenPos();
                var center = pos + iconSize * 0.5f;
                drawList.AddCircle(center, 13, ImGui.GetColorU32(new Vector4(1.0f, 0.85f, 0.0f, 1.0f)), 0, 2.0f);
            }

            ImGui.Image(weatherIcon.GetWrapOrEmpty().Handle, iconSize);

            if (ImGui.IsItemHovered())
            {
                ImGui.BeginTooltip();
                ImGui.Text($"{forecast.Name}");
                if (extraTooltip != null)
                    ImGui.Text(extraTooltip);
                if (highlight)
                {
                    ImGui.Separator();
                    foreach (var mission in weatherMissions[forecast.IconId])
                    {
                        foreach (var jobId in mission.Value.Jobs)
                        {
                            if (CosmicHelper.ClassInfoDict.TryGetValue(jobId, out var jobIcon))
                            {
                                ImGui.Image(jobIcon.JobIcon.GetWrapOrEmpty().Handle, new Vector2(18, 18));
                                ImGui.SameLine(0, 4);
                            }
                        }
                        ImGui.AlignTextToFramePadding();
                        ImGui.Text($"[{mission.Key}] {mission.Value.Name} ({mission.Value.TokenItemAmount}x tokens)");
                    }
                }
                if (C.Overlay_WeatherSelected)
                {
                    List<uint> enabledWeathers= new();
                    foreach (var mission in C.MissionConfig)
                    {
                        if (!mission.Value.Enabled)
                            continue;

                        var sheetInfo = CosmicHelper.SheetMissionDict[mission.Key];
                        if (sheetInfo.Weather == CosmicWeather.None)
                            continue;

                        if (CosmicHelper.WeatherIds.TryGetValue(sheetInfo.Weather, out var iconId) && iconId == forecast.IconId)
                            enabledWeathers.Add(mission.Key);
                    }
                    if (enabledWeathers.Count > 0)
                    {
                        ImGui.Separator();
                        if (ImGui.BeginTable($"Enabled Mission Table", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingFixedFit))
                        {
                            ImGui.TableSetupColumn("Icon");
                            ImGui.TableSetupColumn("Mission");
                            ImGui.TableSetupColumn("Name");
                            foreach (var mission in enabledWeathers)
                            {
                                var sheetInfo = CosmicHelper.SheetMissionDict[mission];
                                ImGui.TableNextRow();
                                ImGui.TableSetColumnIndex(0);
                                foreach (var job in sheetInfo.Jobs)
                                {
                                    var icon = CosmicHelper.ClassInfoDict[job].JobIcon;
                                    ImGui.Image(icon.GetWrapOrEmpty().Handle, new Vector2(23, 23));
                                    ImGui.SameLine();
                                }

                                ImGui.TableNextColumn();
                                ImGui.Text($"{mission}");

                                ImGui.TableNextColumn();
                                ImGui.Text($"{sheetInfo.Name}");
                            }

                            ImGui.EndTable();
                        }
                    }
                }
                ImGui.EndTooltip();
            }
        }
        private void WeatherForcastForTerritory(ushort territoryId, string moonAsset)
        {
            var weatherForecasts = WeatherForecastHandler.GetTerritoryForecast(territoryId);

            if (weatherForecasts.Count == 0) return;

            var weatherMissions = C.Overlay_HighlightTokenWeather
                ? GetExPlusTokenWeatherMissions(territoryId)
                : new Dictionary<uint, List<KeyValuePair<uint, CosmicInfo>>>();

            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            DrawMoonAndIcon(moonAsset, FontAwesomeIcon.Cloud);

            // Current weather column
            ImGui.TableNextColumn();
            if (weatherForecasts.Count > 0)
            {
                DrawWeatherIcon(weatherForecasts[0], weatherMissions);
            }

            // Next weather column - show next 4 weathers
            ImGui.TableNextColumn();
            int perLine = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + 2) / 25));
            for (int i = 1; i < Math.Min(6, weatherForecasts.Count); i++)
            {
                NextForecastIcon(i - 1, perLine);

                DrawWeatherIcon(weatherForecasts[i], weatherMissions, $"还有 {WeatherForecastHandler.FormatForecastTime(weatherForecasts[i].Time)}");
            }
        }
        private unsafe void TimedMissionDetailsForTerritory(uint territoryId, string moonAsset)
        {
            var eorzeaTime = DateTimeOffset.FromUnixTimeSeconds(Framework.Instance()->ClientTime.EorzeaTime);
            int currentHour = eorzeaTime.Hour;

            var jobFilter = GetOverlayJobFilter();

            var currentHourMissions = SheetMissionDict
                .Where(kvp => IsAvailableAtHour(kvp.Value, currentHour))
                .Where(kvp => kvp.Value.TerritoryId == territoryId)
                .Where(kvp => jobFilter == null || kvp.Value.Jobs.Any(j => jobFilter.Contains(j)))
                .OrderBy(kvp => kvp.Value.Jobs.FirstOrDefault())
                .ToList();

            // Get the set of mission keys currently shown (for deduplication check)
            var currentMissionKeys = currentHourMissions.Select(kvp => kvp.Key).ToHashSet();

            // Search forward for the next "interesting" hour
            List<KeyValuePair<uint, CosmicHelper.CosmicInfo>> nextHourMissions = new();
            int nextHour = -1;

            for (int offset = 1; offset <= 24; offset++)
            {
                int candidateHour = (currentHour + offset) % 24;

                var candidates = SheetMissionDict
                    .Where(kvp => IsAvailableAtHour(kvp.Value, candidateHour))
                    .Where(kvp => kvp.Value.TerritoryId == territoryId)
                    .Where(kvp => jobFilter == null || kvp.Value.Jobs.Any(j => jobFilter.Contains(j)))
                    .OrderBy(kvp => kvp.Value.Jobs.FirstOrDefault())
                    .ToList();

                if (candidates.Count == 0)
                    continue;

                // Esentially trying to find the first point where the current != the next as MUCH as we can. 
                // Trying to give more visible time coming for things
                bool isDifferent = candidates.Any(kvp => !currentMissionKeys.Contains(kvp.Key));

                if (isDifferent)
                {
                    nextHourMissions = candidates;
                    nextHour = candidateHour;
                    break;
                }
            }

            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            DrawMoonAndIcon(moonAsset, FontAwesomeIcon.Clock);

            ImGui.TableNextColumn();
            int perLine = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + 2) / 25));
            for (int i = 0; i < currentHourMissions.Count; i++)
            {
                NextForecastIcon(i, perLine);

                var mission = currentHourMissions[i];
                if (CosmicHelper.ClassInfoDict.TryGetValue(mission.Value.Jobs[0], out var jobIcon))
                {
                    var imageSize = new Vector2(23, 23);
                    ImGui.Image(jobIcon.JobIcon.GetWrapOrEmpty().Handle, imageSize);
                    if (ImGui.IsItemHovered())
                    {
                        ImGui.BeginTooltip();
                        ImGui.Text($"[{mission.Key}]");
                        ImGui.SameLine(0, 2);
                        ImGui.Text($"{mission.Value.Name}");
                        var expires = EorzeaHoursUntil(eorzeaTime, (int)mission.Value.EndTime);
                        ImGui.Text($"Expires in {FormatRealTime(expires)}");
                        ImGui.EndTooltip();
                    }
                }
            }

            ImGui.TableNextColumn();
            perLine = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + 2) / 25));
            for (int i = 0; i < nextHourMissions.Count; i++)
            {
                NextForecastIcon(i, perLine);

                var mission = nextHourMissions[i];
                if (CosmicHelper.ClassInfoDict.TryGetValue(mission.Value.Jobs[0], out var jobIcon))
                {
                    var imageSize = new Vector2(23, 23);
                    ImGui.Image(jobIcon.JobIcon.GetWrapOrEmpty().Handle, imageSize);
                    if (ImGui.IsItemHovered())
                    {
                        ImGui.BeginTooltip();
                        ImGui.Text($"[{mission.Key}]");
                        ImGui.SameLine(0, 2);
                        ImGui.Text($"{mission.Value.Name}");
                        var startsIn = EorzeaHoursUntil(eorzeaTime, (int)mission.Value.StartTime);
                        // Show which hour slot this is if it's not the immediate next hour
                        int hoursAhead = ((nextHour - currentHour) + 24) % 24;
                        string timeLabel = hoursAhead == 1 ? "距开始还有" : $"约 {hoursAhead} 艾欧泽亚小时后开始｜现实时间还需";
                        ImGui.Text($"{timeLabel} {FormatRealTime(startsIn)}");
                        ImGui.EndTooltip();
                    }
                }
            }
        }
        // Overlay weather/timed rows — one entry per moon from registry (stays in sync when filters change)
        private static (uint TerritoryId, string Asset, string Name, Func<bool> IsEnabled)[] Planets =>
            CosmicMoonRegistry.All
                .Select(m => (
                    m.TerritoryId,
                    m.IconResource,
                    m.DisplayName,
                    (Func<bool>)(() => C.ItemFilter.HasFlag(m.PlanetFilter))))
                .ToArray();
        private void DrawMoonAndIcon(string moonAsset, FontAwesomeIcon icon)
        {
            var moonTexture = Svc.Texture.GetFromManifestResource(Assembly.GetExecutingAssembly(), moonAsset).GetWrapOrEmpty();
            ImGui.Image(moonTexture.Handle, new Vector2(23, 23));
            var moonName = Planets.FirstOrDefault(p => p.Asset == moonAsset).Name;
            if (ImGui.IsItemHovered() && moonName != null)
            {
                ImGui.BeginTooltip();
                ImGui.Text(moonName);
                ImGui.EndTooltip();
            }
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.PushFont(UiBuilder.IconFont);
            ImGui.Text(icon.ToIconString());
            ImGui.PopFont();
            if (ImGui.IsItemHovered())
            {
                ImGui.BeginTooltip();
                ImGui.Text(icon == FontAwesomeIcon.Cloud ? "Weather" : "Timed");
                ImGui.EndTooltip();
            }
        }
        private static double EorzeaHoursUntil(DateTimeOffset eorzeaTime, int targetHour)
        {
            double currentFractional = eorzeaTime.Hour + eorzeaTime.Minute / 60.0 + eorzeaTime.Second / 3600.0;
            double hoursUntil = targetHour - currentFractional;
            if (hoursUntil <= 0)
                hoursUntil += 24;
            return hoursUntil;
        }
        private static string FormatRealTime(double eorzeaHours)
        {
            // 1 Eorzea hour = 175 real seconds
            int totalSeconds = (int)(eorzeaHours * 175);
            int minutes = totalSeconds / 60;
            int seconds = totalSeconds % 60;
            return minutes > 0 ? $"{minutes}分{seconds:D2}秒" : $"{seconds}秒";
        }
        private bool IsAvailableAtHour(CosmicInfo mission, int hour)
        {
            // If StartTime <= EndTime: normal range (e.g., 8-16)
            if (mission.StartTime <= mission.EndTime)
            {
                return hour >= mission.StartTime && hour < mission.EndTime;
            }
            // If StartTime > EndTime: crosses midnight (e.g., 20-4)
            else
            {
                return hour >= mission.StartTime || hour < mission.EndTime;
            }
        }
        private static void CompactBar(string name, float value, float needed, float max, string tooltip)
        {
            float goal = needed > 0 ? needed : max;
            string pct = goal > 0 ? $"{Math.Clamp((int)(value * 100 / goal), 0, 100)}%" : "—";
            var origin = ImGui.GetCursorScreenPos();
            float width = ImGui.GetContentRegionAvail().X;
            float number = ImGui.CalcTextSize("100%").X;
            string display = name;
            if (name.Length > 2 && name[0] > 127 && width - ImGui.CalcTextSize(name).X - number < 37)
            {
                tooltip = name + " · " + tooltip;
                display = name[..2];
            }
            float label = Math.Max(ImGui.CalcTextSize("技巧").X, ImGui.CalcTextSize(display).X) + 3;
            float barWidth = width - label - number - 4;
            float height = ImGui.GetTextLineHeight();
            ImGui.BeginGroup();
            ImGui.TextUnformatted(display);
            if (barWidth >= 12)
            {
                ImGui.SameLine();
                ImGui.SetCursorScreenPos(origin + new Vector2(label, (height - 8) / 2));
                ImGui_Ice.Draw_XPBar(value, needed, max, size: new Vector2(barWidth, 8));
            }
            ImGui.SameLine();
            ImGui.SetCursorScreenPos(origin + new Vector2(width - ImGui.CalcTextSize(pct).X, 0));
            ImGui.TextUnformatted(pct);
            ImGui.EndGroup();
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(tooltip);
        }

        private void ClassExpDetails()
        {
            var ScoreInfo = CosmicHelper.Cosmic_ClassInfo();
            if (wide)
            {
                if (C.ShowCurrentScore)
                {
                    IEnumerable<uint> jobs = CosmicHelper.SheetMissionDict.TryGetValue(CosmicHelper.CurrentLunarMission, out var current)
                        ? current.Jobs.Select(j => (uint)j) : new uint[] { (uint)Player.Job };
                    foreach (var job in jobs)
                        if (ScoreInfo.TryGetValue(job, out var info))
                            CompactBar(GetJobName(job), info.Score, 0, 500000, $"职业技巧点：{info.Score:N0} / 500,000");
                }
                if (C.ShowTotalScore)
                {
                    int total = ScoreInfo.Values.Sum(x => Math.Min(x.Score, 500000));
                    int done = ScoreInfo.Values.Count(x => x.Score >= 500000);
                    CompactBar("总计", total, 0, 5500000, $"总技巧点：{total:N0} / 5,500,000（{done}/11）\n" +
                        string.Join("\n", ScoreInfo.Select(x => $"{GetJobName(x.Key)}：{x.Value.Score:N0}")));
                }
                if (C.ShowMasteryScore && Player.Territory.RowId == CosmicMoonRegistry.Auxesia.TerritoryId && ScoreInfo.TryGetValue((uint)Player.Job, out var mastery))
                    CompactBar("熟练", mastery.Mastery, 0, 500000, $"熟练点：{mastery.Mastery:N0} / 500,000");
                return;
            }

            if (C.ShowCurrentScore)
            {
                if (CosmicHelper.SheetMissionDict.TryGetValue(CosmicHelper.CurrentLunarMission, out var sheetInfo))
                {
                    foreach (var job in sheetInfo.Jobs)
                    {
                        if (ScoreInfo.TryGetValue(job, out var classInfo))
                        {
                            if (CosmicHelper.ClassInfoDict.TryGetValue(job, out var icon))
                            {
                                ImGui.Image(icon.JobIcon.GetWrapOrEmpty().Handle, new(25, 25));
                                ImGui.SameLine();
                                ImGui.AlignTextToFramePadding();
                            }

                            ImGui_Ice.Draw_XPBar(classInfo.Score, 0, 500_000, $"Class Score: {classInfo.Score:N0} / {500_000:N0}");
                        }
                    }
                }
                else
                {
                    var job = (uint)Player.Job;
                    if (ScoreInfo.TryGetValue(job, out var classInfo))
                    {
                        if (CosmicHelper.ClassInfoDict.TryGetValue(job, out var icon))
                        {
                            ImGui.Image(icon.JobIcon.GetWrapOrEmpty().Handle, new(25, 25));
                            ImGui.SameLine();
                            ImGui.AlignTextToFramePadding();
                        }

                        ImGui_Ice.Draw_XPBar(classInfo.Score, 0, 500_000, $"Class Score: {classInfo.Score:N0} / {500_000:N0}");
                    }
                }
            }

            if (C.ShowTotalScore)
            {
                int maxScore = 5_500_000;
                int currentTotal = 0;
                int actualTotal = 0;
                int totalCompleted = 0;

                foreach (var job in ScoreInfo)
                {
                    currentTotal += Math.Min(job.Value.Score, 500_000);
                    if (job.Value.Score >= 500_000)
                        totalCompleted += 1;
                    actualTotal += job.Value.Score;
                }

                if (totalCompleted != 11)
                {
                    ImGui_Ice.Draw_XPBar(currentTotal, 0, maxScore, label: $"Total: {currentTotal:N0} / {maxScore:N0} [{totalCompleted} / 11]");
                }
                else
                {
                    ImGui_Ice.Draw_XPBar(actualTotal, 0, maxScore, label: $"Total Score: {actualTotal:N0}");
                }
                if (ImGui.IsItemHovered())
                {
                    ImGui.BeginTooltip();

                    foreach (var job in ScoreInfo)
                    {
                        var jobIdInfo = job.Key;
                        var jobScore = job.Value.Score;
                        var jobImage = CosmicHelper.ClassInfoDict[jobIdInfo];
                        ImGui.Image(jobImage.JobIcon.GetWrapOrEmpty().Handle, new Vector2(23, 23));
                        ImGui.SameLine();
                        ImGui.AlignTextToFramePadding();
                        ImGui.Text($"Score: {jobScore:N0}");
                    }

                    ImGui.EndTooltip();
                }
            }

            // Mastery only builds on Auxesia, so the bar is hidden on the other moons.
            if (C.ShowMasteryScore && Player.Territory.RowId == CosmicMoonRegistry.Auxesia.TerritoryId)
            {
                var job = (uint)Player.Job;
                if (ScoreInfo.TryGetValue(job, out var classInfo))
                {
                    if (CosmicHelper.ClassInfoDict.TryGetValue(job, out var icon))
                    {
                        ImGui.Image(icon.JobIcon.GetWrapOrEmpty().Handle, new(25, 25));
                        ImGui.SameLine();
                        ImGui.AlignTextToFramePadding();
                    }

                    ImGui_Ice.Draw_XPBar(classInfo.Mastery, 0, 500_000, $"Mastery: {classInfo.Mastery:N0} / {500_000:N0}");
                }
            }
        }

        private void DrawOverview()
        {
            if (!C.Overlay_OverviewMigrated)
            {
                // The old setting's "Never" carries over; everything else gets the Overview (now on by default).
                C.Overlay_ShowOverview = C.Overlay_InfoPanel != OverlayInfoPanel.Never;
                C.Overlay_OverviewMigrated = true;
                C.Save();
            }
            if (C.Overlay_ShowOverview)
            {
                var flags = C.Overlay_InfoExpanded ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None;
                if (layoutChanged) ImGui.SetNextItemOpen(C.Overlay_InfoExpanded, ImGuiCond.Always);
                var open = ImGui.CollapsingHeader("Overview##overlayInfo", flags);
                if (open != C.Overlay_InfoExpanded)
                {
                    C.Overlay_InfoExpanded = open;
                    C.Save();
                }
                if (open)
                {
                    DrawMoonToday();
                    DrawRedAlerts();
                    DrawMechOps();
                    DrawGoldProgress();
                    DrawNotices();
                }
            }
        }

        private static bool ShowRelicProgress()
        {
            if (!PlayerHelper.UsingSupportedJob() || !C.ShowExpBars) return false;

            if (C.ShowExpBars_HideWhenMaxed)
            {
                var expInfo = CosmicHelper.Cosmic_ClassInfo();
                var currentJobId = (uint)Player.Job;
                if (expInfo.TryGetValue(currentJobId, out var jobInfo)
                    && jobInfo.CurrentExp.Count > 0
                    && jobInfo.CurrentExp.Values.All(exp => exp.Current >= exp.Needed))
                {
                    return false;
                }
            }
            return true;
        }

        private void DrawRelicProgress()
        {
            {
                var currentJobId = (uint)Player.Job;
                var flags = C.Overlay_RelicXpExpanded ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None;
                if (layoutChanged) ImGui.SetNextItemOpen(C.Overlay_RelicXpExpanded, ImGuiCond.Always);
                var open = ImGui.CollapsingHeader(wide ? "工具经验###Relic Tool XP" : "Relic Tool XP", flags);
                if (open != C.Overlay_RelicXpExpanded)
                {
                    C.Overlay_RelicXpExpanded = open;
                    C.Save();
                }
                if (open)
                {
                    bool stopWhen = C.StopAtRelicLv;
                    if (ImGui.Checkbox(wide ? "到级停##compactStop" : "Stop At Relic Lv.", ref stopWhen))
                    {
                        C.StopAtRelicLv = stopWhen;
                        C.Save();
                    }
                    if (!wide || ImGui.GetContentRegionAvail().X - ImGui.GetItemRectSize().X > 76) ImGui.SameLine();
                    int relicLv = C.RelicLv;
                    ImGui.SetNextItemWidth(wide ? Math.Clamp(ImGui.GetContentRegionAvail().X, 70, 150) : 150);
                    if (ImGui.SliderInt("##RelicLvSlider", ref relicLv, 1, 20))
                    {
                        C.RelicLv = relicLv;
                        C.SaveDebounced();
                    }

                    if (!wide) ImGui_Ice.Draw_ExpTable(currentJobId);
                    else if (CosmicHelper.Cosmic_ClassInfo().TryGetValue(currentJobId, out var job))
                    {
                        ImGui.TextUnformatted($"等级 {job.Stage_Current}/20");
                        foreach (var e in job.CurrentExp.Values)
                            CompactBar(e.Name, e.Current, e.Needed, e.Max, $"{e.Name} 型研究数据\n当前：{e.Current:N0}\n必要：{e.Needed:N0}\n上限：{e.Max:N0}");
                    }
                }
            }
        }


    }
}
