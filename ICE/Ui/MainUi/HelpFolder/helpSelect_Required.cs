using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using ECommons.Reflection;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ICE.Ui.MainUi.HelpFolder
{
    internal class helpSelect_Required
    {
        public static void Draw()
        {
            ImGui.TextWrapped("These are a list of the following plugins that are required for the plugin to function. If you don't have these installed, it will not function properly");

            ImGui.Separator();
            ImGuiEx.IconWithText(FontAwesomeIcon.Hammer, "Crafting");
            if (C.ScEnabled) HasPlugin("https://raw.githubusercontent.com/extrant/DalamudPlugins/main/pluginmaster.json", "SirenCraft");
            else HasPlugin("https://love.puni.sh/ment.json", "Artisan");

            ImGui.Separator();
            ImGuiEx.IconWithText(FontAwesomeIcon.Feather, "Gathering");
            ImGui.Text("For botanist/miner/fisher");
            HasPlugin("https://puni.sh/api/repository/veyn", "vnavmesh");
            ImGui.Dummy(new Vector2(0, 10));
            ImGui.Text("捕鱼人：AutoHook 与 MissFisher（空天姬）只启用一个");
            if (global::ICE.CnFishing.MissOnly)
                ImGui.TextWrapped("当前：MissFisher。请在空天姬内配置宇宙探索规则；不导入或转换 AutoHook 预设。");
            else if (global::ICE.CnFishing.AutoOnly)
                ImGui.Text("当前：AutoHook，使用任务表中的钓鱼预设。");
            else if (Utils.HasPlugin("MissFisher") && Utils.HasPlugin("AutoHook"))
                ImGui.TextWrapped("两个钓鱼插件均已启用，钓鱼联动暂停。请停用其中一个。");
            else
            {
                ImGui.TextWrapped("尚未就绪，请在卫月中启用其中一个钓鱼插件。以下订阅源任选其一。");
                HasPlugin("https://love.puni.sh/ment.json", "AutoHook");
                HasPlugin("https://raw.githubusercontent.com/BlackCleaverLoli/MissFisher/refs/heads/main/MissFisher.json", "MissFisher");
            }

            ImGui.Separator();
            ImGuiEx.IconWithText(FontAwesomeIcon.Running, "Automating Hub Activities");
            HasPlugin("https://puni.sh/api/repository/veyn", "vnavmesh");

            ImGui.Separator();
            ImGui.TextWrapped("This isn't required, but highly recommended for leveling up characters. It will auto equip gear from your armory/inventory, and swap it out when running Leveling Grind Mode");
            ImGuiEx.IconWithText(FontAwesomeIcon.Leaf, "Stylist");
            HasPlugin("https://raw.githubusercontent.com/NightmareXIV/MyDalamudPlugins/main/pluginmaster.json", "Stylist");
        }

        public static void HasPlugin(string repo, string pluginName)
        {
            bool isInstalled = DalamudReflector.HasRepo($"{repo}");
            if (isInstalled)
            {
                FontAwesome.Print(EColor.Green, FontAwesome.Check);
                ImGui.SameLine();
                ImGui.Text($"{pluginName} Repo is Installed");
            }
            else
            {
                FontAwesome.Print(EColor.Red, FontAwesome.Cross);
                ImGui.SameLine();
                if (ImGui.Button($"Install {pluginName} Repo"))
                {
                    DalamudReflector.AddRepo(repo, true);
                    DalamudReflector.SaveDalamudConfig();
                }
            }

            bool hasPlugin = Utils.HasPlugin($"{pluginName}");

            if (hasPlugin)
            {
                FontAwesome.Print(EColor.Green, FontAwesome.Check);
                ImGui.SameLine();
                ImGui.Text($"{pluginName} is installed");
            }
            else
            {
                FontAwesome.Print(EColor.Red, FontAwesome.Cross);
                ImGui.SameLine();
                using (ImRaii.Disabled(installingPlugin))
                {
                    if (ImGui.Button($"Install {pluginName}"))
                    {
                        _ = InstallPlugin(repo, pluginName);
                    }
                }
            }
        }

        private static bool installingPlugin = false;
        private static async Task InstallPlugin(string repo, string pluginName)
        {
            if (installingPlugin) return; // Already installing

            installingPlugin = true;
            try
            {
                await DalamudReflector.AddPlugin(repo, pluginName);
                DalamudReflector.SaveDalamudConfig();
            }
            finally
            {
                installingPlugin = false;
            }
        }
    }
}
