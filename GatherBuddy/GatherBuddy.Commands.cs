using Dalamud.Game.Command;
using Dalamud.Game.Text.SeStringHandling;
using GatherBuddy.Config.Settings;
using GatherBuddy.Crafting;
using GatherBuddy.Enums;
using GatherBuddy.Plugin;
using GatherBuddy.Time;
using System;
using System.Collections.Generic;

namespace GatherBuddy;

public partial class GatherBuddy
{
    public const string IdentifyCommand = "identify";
    public const string GearChangeCommand = "gearchange";
    public const string TeleportCommand = "teleport";
    public const string MapMarkerCommand = "mapmarker";
    public const string AdditionalInfoCommand = "information";
    public const string SetWaymarksCommand = "waymarks";
    public const string AutoCommand = "auto";
    public const string AutoOnCommand = "auto on";
    public const string AutoOffCommand = "auto off";
    public const string FullIdentify = $"/gatherbuddy {IdentifyCommand}";
    public const string FullGearChange = $"/gatherbuddy {GearChangeCommand}";
    public const string FullTeleport = $"/gatherbuddy {TeleportCommand}";
    public const string FullMapMarker = $"/gatherbuddy {MapMarkerCommand}";
    public const string FullAdditionalInfo = $"/gatherbuddy {AdditionalInfoCommand}";
    public const string FullSetWaymarks = $"/gatherbuddy {SetWaymarksCommand}";
    public const string FullAuto = $"/gatherbuddy {AutoCommand}";
    public const string FullAutoOn = $"/gatherbuddy {AutoOnCommand}";
    public const string FullAutoOff = $"/gatherbuddy {AutoOffCommand}";

    private readonly Dictionary<string, CommandInfo> _commands = [];

    private void InitializeCommands()
    {
        _commands["/gatherbuddy"] = new CommandInfo(OnGatherBuddy)
        {
            HelpMessage = "GatherBuddy 인터페이스를 엽니다.",
            ShowInHelp = false,
        };

        _commands["/gbr"] = new CommandInfo(OnGatherBuddy)
        {
            HelpMessage = "Use to open the GatherBuddy interface. Use /gbr cfg to view or change settings.",
            ShowInHelp = true,
        };

        _commands["/gather"] = new CommandInfo(OnGather)
        {
            HelpMessage = "입력한 아이템이 있는 가장 가까운 채집 지점을 지도에 표시하고, 가장 가까운 에테라이트로 순간이동한 뒤 적절한 장비를 착용합니다.\n"
              + "'alarm'을 사용하면 마지막으로 발동한 알림의 아이템을 채집하고, 'next'를 사용하면 이전과 같은 아이템을 다음으로 적합한 장소에서 채집합니다.",
            ShowInHelp = true,
        };

        _commands["/gatherbtn"] = new CommandInfo(OnGatherBtn)
        {
            HelpMessage =
                "입력한 아이템이 있는 가장 가까운 원예가 채집 지점을 지도에 표시하고, 가장 가까운 에테라이트로 순간이동한 뒤 적절한 장비를 착용합니다.",
            ShowInHelp = true,
        };

        _commands["/gathermin"] = new CommandInfo(OnGatherMin)
        {
            HelpMessage =
                "입력한 아이템이 있는 가장 가까운 광부 채집 지점을 지도에 표시하고, 가장 가까운 에테라이트로 순간이동한 뒤 적절한 장비를 착용합니다.",
            ShowInHelp = true,
        };

        _commands["/gatherfish"] = new CommandInfo(OnGatherFish)
        {
            HelpMessage =
                "입력한 물고기가 있는 가장 가까운 낚시터를 지도에 표시하고, 가장 가까운 에테라이트로 순간이동한 뒤 낚시 장비를 착용합니다.",
            ShowInHelp = true,
        };

        _commands["/gathergroup"] = new CommandInfo(OnGatherGroup)
        {
            HelpMessage = "현재 시각에 해당하는 채집 그룹의 채집 지점으로 순간이동합니다. 자세한 내용은 /gathergroup를 사용하세요.",
            ShowInHelp = true,
        };

        _commands["/gbc"] = new CommandInfo(OnGatherBuddyShort)
        {
            HelpMessage = "설정 옵션을 빠르게 전환합니다. 인수 없이 실행하면 도움말을 표시합니다.",
            ShowInHelp = true,
        };

        _commands["/gatherdebug"] = new CommandInfo(OnGatherDebug)
        {
            ShowInHelp = false,
        };

        _commands["/vulcan"] = new CommandInfo(OnVulcan)
        {
            HelpMessage = "Vulcan 제작 인터페이스를 엽니다. 목록 ID 또는 이름을 지정하면 해당 목록으로 이동하며, 'craft <recipeId|name> [qty]'를 사용하면 채집부터 제작까지 즉시 시작합니다.",
            ShowInHelp = true,
        };

        _commands["/vvendor"] = new CommandInfo(OnVendor)
        {
            HelpMessage = "Vulcan의 상인 탭을 엽니다. 'buylist'를 사용하면 상인 구매 목록 창을 엽니다.",
            ShowInHelp = true,
        };

        _commands["/vbuylist"] = new CommandInfo(OnVendorBuyList)
        {
            HelpMessage = "Vulcan 상인 구매 목록 창을 엽니다.",
            ShowInHelp = true,
        };

        _commands["/vulcanmb"] = new CommandInfo(OnVulcanMarketboard)
        {
            HelpMessage = "Vulcan 장터 탭을 엽니다.",
            ShowInHelp = true,
        };

        _commands["/vcollect"] = new CommandInfo(OnCollectablesWindow)
        {
            HelpMessage = "소장품 납품 및 구매 창을 엽니다.",
            ShowInHelp = true,
        };

        foreach (var (command, info) in _commands)
        {
            Dalamud.Commands.AddHandler(command, info);
        }
    }

    private void DisposeCommands()
    {
        foreach (var command in _commands.Keys)
        {
            Dalamud.Commands.RemoveHandler(command);
        }
    }

    private void OnGatherBuddy(string command, string arguments)
    {
        if (arguments.Equals("cfg", StringComparison.OrdinalIgnoreCase) || arguments.StartsWith("cfg ", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var line in ConfigCommand.Run(ConfigStore, arguments[3..]))
            {
                Communicator.Print(line);
            }

            return;
        }

        if (arguments.Equals("vulcan", StringComparison.OrdinalIgnoreCase))
        {
            _vulcanWindow?.Toggle();
            return;
        }

        if (arguments.Equals("unpin", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var window in WindowSystem.Windows)
            {
                window.IsPinned = false;
            }

            Communicator.Print("Disabled pinning on all GatherBuddy windows.");
            return;
        }

        if (arguments.Equals("unclick", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var window in WindowSystem.Windows)
            {
                window.IsClickthrough = false;
            }

            Communicator.Print("Disabled clickthrough on all GatherBuddy windows.");
            return;
        }

        if (!Executor.DoCommand(arguments))
        {
            Interface.Toggle();
        }
    }

    private void OnGather(string command, string arguments)
    {
        if (arguments.Length == 0)
        {
            Communicator.NoItemName(command, "item");
        }
        else
        {
            Executor.GatherItemByName(arguments);
        }
    }

    private void OnGatherBtn(string command, string arguments)
    {
        if (arguments.Length == 0)
        {
            Communicator.NoItemName(command, "item");
        }
        else
        {
            Executor.GatherItemByName(arguments, GatheringType.Botanist);
        }
    }

    private void OnGatherMin(string command, string arguments)
    {
        if (arguments.Length == 0)
        {
            Communicator.NoItemName(command, "item");
        }
        else
        {
            Executor.GatherItemByName(arguments, GatheringType.Miner);
        }
    }

    private void OnGatherFish(string command, string arguments)
    {
        if (arguments.Length == 0)
        {
            Communicator.NoItemName(command, "fish");
        }
        else
        {
            Executor.GatherFishByName(arguments);
        }
    }

    private void OnGatherGroup(string command, string arguments)
    {
        if (arguments.Length == 0)
        {
            Communicator.Print(GatherGroupManager.CreateHelp());
            return;
        }

        var argumentParts = arguments.Split();
        var minute = (Time.EorzeaMinuteOfDay + (argumentParts.Length < 2 ? 0 : int.TryParse(argumentParts[1], out var offset) ? offset : 0))
          % RealTime.MinutesPerDay;
        if (!GatherGroupManager.TryGetValue(argumentParts[0], out var group))
        {
            Communicator.NoGatherGroup(argumentParts[0]);
            return;
        }

        var node = group.CurrentNode((uint)minute);
        if (node == null)
        {
            Communicator.NoGatherGroupItem(argumentParts[0], minute);
        }
        else
        {
            if (node.Annotation.Length > 0)
            {
                Communicator.Print(node.Annotation);
            }

            if (node.PreferLocation == null)
            {
                Executor.GatherItem(node.Item);
            }
            else
            {
                Executor.GatherLocation(node.PreferLocation);
            }
        }
    }

    private void OnGatherBuddyShort(string command, string arguments)
    {
        switch (arguments.ToLowerInvariant())
        {
            case "window":
            Config.ShowGatherWindow = !Config.ShowGatherWindow;
            break;
            case "alarm":
            if (Config.AlarmsEnabled)
            {
                AlarmManager.Disable();
            }
            else
            {
                AlarmManager.Enable();
            }

            break;
            case "spear":
            Config.ShowSpearfishHelper = !Config.ShowSpearfishHelper;
            break;
            case "fish":
            Config.ShowFishTimer = !Config.ShowFishTimer;
            break;
            case "edit":
            if (!Config.FishTimerEdit)
            {
                Config.ShowFishTimer = true;
                Config.FishTimerEdit = true;
            }
            else
            {
                Config.FishTimerEdit = false;
            }

            break;
            case "unlock":
            Config.MainWindowLockResize = false;
            break;
            case "collect":
            CollectableManager.Start();
            return;
            case "collectstop":
            CollectableManager.Stop();
            return;
            default:
            var shortHelpString = new SeStringBuilder().AddText("사용법: ").AddColoredText(command, Config.SeColorCommands)
                .AddText(" 다음 인수 중 하나를 지정하세요:\n")
                .AddColoredText("        window", Config.SeColorArguments).AddText(" - 채집 창을 켜거나 끕니다.\n")
                .AddColoredText("        alarm", Config.SeColorArguments).AddText(" - 알림을 켜거나 끕니다.\n")
                .AddColoredText("        spear", Config.SeColorArguments).AddText(" - 작살 채집 도우미를 켜거나 끕니다.\n")
                .AddColoredText("        fish", Config.SeColorArguments).AddText(" - 낚시 타이머 창을 켜거나 끕니다.\n")
                .AddColoredText("        edit", Config.SeColorArguments).AddText(" - 낚시 타이머 편집 모드를 전환합니다.\n")
                .AddColoredText("        unlock", Config.SeColorArguments).AddText(" - Unlock the main window size.")
                .BuiltString;
            Communicator.Print(shortHelpString);
            return;
        }

        Config.Save();
    }

    private void OnVulcan(string command, string arguments)
    {
        var trimmed = arguments.Trim();
        if (trimmed.Length == 0)
        {
            _vulcanWindow?.Toggle();
            return;
        }

        var parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts[0].Equals("craft", StringComparison.OrdinalIgnoreCase))
        {
            OnVulcanCraft(parts);
            return;
        }

        _vulcanWindow?.OpenToList(trimmed);
    }

    private void OnVendor(string command, string arguments)
    {
        if (arguments.Trim().Equals("buylist", StringComparison.OrdinalIgnoreCase))
        {
            _vendorBuyListWindow?.Open();
            return;
        }

        _vulcanWindow?.OpenToVendors();
    }

    private void OnVendorBuyList(string command, string arguments)
        => _vendorBuyListWindow?.Open();

    private void OnVulcanMarketboard(string command, string arguments)
        => _vulcanWindow?.OpenToMarketboard();

    private void OnCollectablesWindow(string command, string arguments)
        => CollectablesWindow?.Open();

    private void OnVulcanCraft(string[] parts)
    {
        if (parts.Length < 2)
        {
            Communicator.Print("/vulcan craft <recipeId | itemName> [수량]");
            return;
        }

        var rest = parts[1..];
        var quantity = 1;
        string recipeArg;

        if (rest.Length >= 2 && int.TryParse(rest[^1], out var qty) && qty > 0)
        {
            quantity = qty;
            recipeArg = string.Join(" ", rest[..^1]);
        }
        else
        {
            recipeArg = string.Join(" ", rest);
        }

        Lumina.Excel.Sheets.Recipe? recipe = null;
        if (uint.TryParse(recipeArg, out var recipeId))
        {
            recipe = RecipeManager.GetRecipe(recipeId);
            if (recipe == null)
            {
                Communicator.Print($"ID가 {recipeId}인 레시피를 찾을 수 없습니다.");
                return;
            }
        }
        else
        {
            var matches = RecipeManager.FindByItemName(recipeArg);
            if (matches.Count == 0)
            {
                Communicator.Print($"'{recipeArg}'와 일치하는 레시피를 찾을 수 없습니다.");
                return;
            }

            if (matches.Count > 1)
            {
                Communicator.Print($"'{recipeArg}'와 일치하는 레시피가 여러 개입니다. 레시피 ID를 사용하세요:");
                var classJobSheet = Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>();
                foreach (var m in matches)
                {
                    var jobAbbr = classJobSheet?.GetRow(m.CraftType.RowId + 8).Abbreviation.ExtractText() ?? "??";
                    Communicator.Print($"  {m.ItemResult.Value.Name.ExtractText()} [{jobAbbr}] - ID: {m.RowId}");
                }
                return;
            }

            recipe = matches[0];
        }

        var itemName = recipe.Value.ItemResult.Value.Name.ExtractText();
        var tempList = new CraftingListDefinition
        {
            ID = -1,
            Name = $"명령: {itemName} x{quantity}",
        };
        tempList.Recipes.Add(new CraftingListItem(recipe.Value.RowId, quantity));

        GatherBuddy.Log.Information($"[Commands] /vulcan craft: {itemName} x{quantity} (recipe {recipe.Value.RowId})");
        Communicator.Print($"시작: {itemName} x{quantity}");
        Gui.VulcanWindow.StartCraftingList(tempList);
    }

    private static void OnGatherDebug(string command, string arguments)
    {
        var parts = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var subcommand = parts.Length > 0 ? parts[0].ToLowerInvariant() : "";

        Communicator.Print($"[Debug] Subcommand: '{subcommand}', Args: '{arguments}'");

        switch (subcommand)
        {
            case "findrecipe":
            if (parts.Length < 2)
            {
                Communicator.Print("사용법: /gatherdebug findrecipe <아이템 이름>\n" +
                    "예시: /gatherdebug findrecipe Rarefied Sykon");
                return;
            }

            var searchName = string.Join(" ", parts, 1, parts.Length - 1);
            var recipeSheet = Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.Recipe>();
            if (recipeSheet == null)
            {
                Communicator.Print("레시피 데이터를 불러오지 못했습니다.");
                return;
            }

            var matches = new List<Lumina.Excel.Sheets.Recipe>(10);
            foreach (var candidate in recipeSheet)
            {
                if (!candidate.ItemResult.Value.Name.ExtractText().Contains(searchName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                matches.Add(candidate);
                if (matches.Count == 10)
                {
                    break;
                }
            }

            if (matches.Count == 0)
            {
                Communicator.Print($"No recipes found matching '{searchName}'");
            }
            else
            {
                Communicator.Print($"Found {matches.Count} recipe(s) matching '{searchName}':");
                foreach (var recipe in matches)
                {
                    var itemName = recipe.ItemResult.Value.Name.ExtractText();
                    Communicator.Print($"  {itemName} - Recipe ID: {recipe.RowId}");
                }
            }
            return;

            case "recipenote":
            if (parts.Length < 3)
            {
                Communicator.Print("사용법: /gatherdebug recipenote <재료 인덱스> <클릭 횟수> [hq] [open|레시피 ID]\n" +
                    "예시: /gatherdebug recipenote 0 5 hq       (재료 0번을 HQ로 5회 클릭)\n" +
                    "예시: /gatherdebug recipenote 0 5 hq open  (제작수첩을 연 뒤 클릭)\n" +
                    "예시: /gatherdebug recipenote 0 5 hq 30503 (레시피 30503을 연 뒤 클릭)");
                return;
            }

            if (!uint.TryParse(parts[1], out var index))
            {
                Communicator.Print($"잘못된 재료 인덱스: {parts[1]}");
                return;
            }

            if (!int.TryParse(parts[2], out var count))
            {
                Communicator.Print($"잘못된 클릭 횟수: {parts[2]}");
                return;
            }

            var isHQ = parts.Length > 3 && parts[3].Equals("hq", StringComparison.OrdinalIgnoreCase);
            var autoOpen = Array.Exists(parts, p => p.Equals("open", StringComparison.OrdinalIgnoreCase));

            uint recipeId = 0;
            // Check if last arg is a recipe ID (number > 1000)
            if (parts.Length > 3)
            {
                var lastArg = parts[^1];
                if (uint.TryParse(lastArg, out var id) && id > 1000)
                {
                    recipeId = id;
                    autoOpen = true; // Implies open
                }
            }

            Crafting.CraftingGameInterop.DebugClickRecipeNote(index, count, isHQ, autoOpen, recipeId);
            return;

            case "wary":
            Dalamud.ToastGui.ShowQuest("물고기들이 주변의 기척을 눈치챈 것 같습니다. 장소를 옮길 때가 된 것 같습니다...");
            Communicator.Print("디버그: 'wary' 퀘스트 알림 표시 [영어] (ID 5517)");
            break;
            case "amiss":
            Dalamud.ToastGui.ShowQuest("물고기들이 뭔가 이상하다고 느끼는 것 같습니다. 다른 장소로 이동하는 편이 좋겠습니다.");
            Communicator.Print("디버그: 'amiss' 퀘스트 알림 표시 [영어] (ID 3516)");
            break;
            case "wary-de":
            Dalamud.ToastGui.ShowQuest("Die Fische in der Umgebung sind auf dich aufmerksam geworden. Besser, du wechselst den Ort ...");
            Communicator.Print("디버그: 'wary' 퀘스트 알림 표시 [독일어] (ID 5517)");
            break;
            case "amiss-de":
            Dalamud.ToastGui.ShowQuest("Die Fische sind misstrauisch und kommen keinen Ilm näher. Versuch es lieber an einer anderen Stelle.");
            Communicator.Print("디버그: 'amiss' 퀘스트 알림 표시 [독일어] (ID 3516)");
            break;
            case "wary-fr":
            Dalamud.ToastGui.ShowQuest("Les poissons des environs commencent à se méfier de vous. Il est temps d'aller voir ailleurs...");
            Communicator.Print("디버그: 'wary' 퀘스트 알림 표시 [프랑스어] (ID 5517)");
            break;
            case "amiss-fr":
            Dalamud.ToastGui.ShowQuest("Les poissons sont devenus méfiants. Vous devriez aller pêcher dans un autre endroit.");
            Communicator.Print("디버그: 'amiss' 퀘스트 알림 표시 [프랑스어] (ID 3516)");
            break;
            case "wary-jp":
            Dalamud.ToastGui.ShowQuest("周辺の魚が警戒し始めている。そろそろ移動した方が良さそうだ……");
            Communicator.Print("디버그: 'wary' 퀘스트 알림 표시 [일본어] (ID 5517)");
            break;
            case "amiss-jp":
            Dalamud.ToastGui.ShowQuest("魚たちに警戒されてしまったようだ……。少し場所を変えたほうがいいだろう。");
            Communicator.Print("디버그: 'amiss' 퀘스트 알림 표시 [일본어] (ID 3516)");
            break;
            case "repair":
            Communicator.Print("[디버그] 수리 모드 테스트를 강제로 시작합니다...");
            Crafting.CraftingGatherBridge.TestRepairSystem();
            break;
            case "repairstop":
            Communicator.Print("[디버그] 수리 테스트를 중지합니다...");
            Crafting.CraftingGatherBridge.StopQueue();
            Crafting.CraftingTasks.StopNavigation();
            break;
            case "repairnpcs":
            var repairNPCs = Crafting.RepairNPCHelper.RepairNPCs;
            if (repairNPCs.Count == 0)
            {
                Communicator.Print("[Debug] No repair NPCs found. Run /gatherdebug repairpopulate first.");
            }
            else
            {
                Communicator.Print($"[Debug] Found {repairNPCs.Count} repair NPCs:");
                for (var npcIndex = 0; npcIndex < repairNPCs.Count && npcIndex < 10; npcIndex++)
                {
                    var npc = repairNPCs[npcIndex];
                    var territorySheet = Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>();
                    var territory = territorySheet?.GetRow(npc.TerritoryType);
                    var placeName = territory?.PlaceName.ValueNullable?.Name.ExtractText() ?? "알 수 없음";
                    Communicator.Print($"  {npc.Name} - {placeName} ({npc.TerritoryType})");
                }
                if (repairNPCs.Count > 10)
                {
                    Communicator.Print($"  ... and {repairNPCs.Count - 10} more");
                }
            }
            break;
            case "repairpopulate":
            Communicator.Print("[디버그] 수리 NPC 정보를 수집합니다. 잠시 기다려 주세요...");
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    Crafting.RepairNPCHelper.PopulateRepairNPCs();
                    Communicator.Print($"[디버그] 수리 NPC {Crafting.RepairNPCHelper.RepairNPCs.Count}명의 정보를 수집했습니다.");
                }
                catch (Exception ex)
                {
                    Communicator.Print($"[디버그] 오류: {ex.Message}");
                }
            });
            break;
            default:
            DebugMode = !DebugMode;
            break;
        }
    }
}
