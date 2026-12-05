using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using GatherBuddy.Crafting;
using GatherBuddy.RebornUI;
using GatherBuddy.Vulcan;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace GatherBuddy.Gui;

public partial class VulcanWindow
{
    private string _inGameMacroText = string.Empty;
    private string _inGameMacroName = string.Empty;
    private string? _inGameMacroError = null;
    private UserMacro? _previewInGameMacro = null;
    private int _previewMinCraft;
    private int _previewMinCtrl;
    private int _previewMinCP;
    private string? _selectedMacroId = null;
    private string _macroSearch = string.Empty;
    private string _editingMacroStatsId = string.Empty;
    private int _editingMacroMinCraft;
    private int _editingMacroMinCtrl;
    private int _editingMacroMinCP;
    private readonly Dictionary<uint, uint> _skillIconCache = [];

    private const string BrowsingwayErrorDialogId = "##browsingwayError";

    private void DrawMacrosPage()
    {
        var skipUnusable = GatherBuddy.Config.SkipMacroStepIfUnable;
        if (M3Widgets.LabeledCheckbox("사용할 수 없는 단계 건너뛰기##skipUnusable", ref skipUnusable,
                tooltip: "매크로 단계를 현재 사용할 수 없으면 중단하지 않고 다음 단계로 진행합니다."))
        {
            GatherBuddy.Config.SkipMacroStepIfUnable = skipUnusable;
            GatherBuddy.Config.저장();
        }

        ImGui.SameLine(0, M3.Space3 * 2);
        var fallbackEnabled = GatherBuddy.Config.MacroFallbackEnabled;
        if (M3Widgets.LabeledCheckbox("매크로 종료 후 계산기 사용##fallbackEnabled", ref fallbackEnabled,
                tooltip: "제작이 끝나기 전에 매크로가 종료되면 계산기가 나머지 제작을 완료합니다."))
        {
            GatherBuddy.Config.MacroFallbackEnabled = fallbackEnabled;
            GatherBuddy.Config.저장();
        }

        ImGui.Dummy(new Vector2(0, M3.Space1));
        var avail = ImGui.GetContentRegionAvail();
        var leftWidth = VulcanUiScaling.Scaled(290f);
        using (var left = M3Panel.Begin("##macrosLeft", new Vector2(leftWidth, avail.Y), false, VulcanUiStyle.PanelBackground))
        {
            if (left)
            {
                DrawMacroListPanel();
            }
        }

        ImGui.SameLine(0, M3.Space2);
        using (var right = M3Panel.Begin("##macrosRight", new Vector2(0, avail.Y)))
        {
            if (right)
            {
                var macroLibrary = CraftingGameInterop.UserMacroLibrary;
                var selectedMacro = _selectedMacroId != null ? macroLibrary.GetMacroByStringId(_selectedMacroId) : null;
                if (selectedMacro != null)
                {
                    DrawMacroDetail(selectedMacro, macroLibrary);
                }
                else
                {
                    Draw가져오기Panel();
                }
            }
        }

        DrawBrowsingwayErrorDialog();
    }

    private void Draw가져오기Panel()
    {
        using (ImRaii.PushFont(M3.TitleMedium))
        {
            ImGui.TextUnformatted("매크로 가져오기");
        }

        M3Text.Draw("TeamCraft 또는 Artisan의 제작 매크로를 붙여 넣으세요. /ac 명령 줄, 한 줄에 기술 하나씩 작성한 형식, Artisan JSON 내보내기를 지원합니다.",
            M3TextStyle.Muted, true);
        ImGui.Dummy(new Vector2(0, M3.Space2));

        if (M3Widgets.Button("##browseTC", "TeamCraft 둘러보기", M3ButtonStyle.Tonal, FontAwesomeIcon.Globe,
                tooltip: "Browsingway 오버레이에서 TeamCraft 커뮤니티 제작 순서를 엽니다.\n\n"
                  + "설정 방법:\n"
                  + "1. Browsingway 플러그인을 설치합니다\n"
                  + "2. /bw config 명령을 실행합니다\n"
                  + "3. 새 오버레이를 만듭니다(+ 버튼)\n"
                  + "4. Command Name을 'teamcraft'로 설정합니다\n"
                  + "5. 설정을 닫고 이 버튼을 클릭합니다\n\n"
                  + "웹 브라우저에서 https://ffxivteamcraft.com/community-rotations를 열어도 됩니다."))
        {
            try
            {
                Dalamud.Commands.ProcessCommand("/bw overlay teamcraft disabled off");
                Dalamud.Commands.ProcessCommand("/bw overlay teamcraft url https://ffxivteamcraft.com/community-rotations");
                GatherBuddy.Log.Information("Browsingway 오버레이에서 TeamCraft를 여는 중");
            }
            catch (Exception ex)
            {
                GatherBuddy.Log.Warning($"Could not open Browsingway overlay: {ex.Message}");
                M3Dialog.Open(BrowsingwayErrorDialogId);
            }
        }

        ImGui.SameLine(0, M3.Space2);
        if (M3Widgets.Button("##hideTC", "오버레이 숨기기", M3ButtonStyle.Text, FontAwesomeIcon.EyeSlash))
        {
            try
            {
                Dalamud.Commands.ProcessCommand("/bw overlay teamcraft disabled on");
                GatherBuddy.Log.Information("TeamCraft 오버레이 숨기는 중");
            }
            catch (Exception ex)
            {
                GatherBuddy.Log.Warning($"Could not hide Browsingway overlay: {ex.Message}");
            }
        }

        ImGui.Dummy(new Vector2(0, M3.Space2));
        var width = ImGui.GetContentRegionAvail().X;
        M3Widgets.TextField("##macroName", "매크로 이름", ref _inGameMacroName, width, 100);
        ImGui.Dummy(new Vector2(0, M3.Space1));
        M3Widgets.SectionLabel("매크로 내용");
        using (ImRaii.PushStyle(ImGuiStyleVar.FrameRounding, M3.ShapeExtraSmall)
                   .Push(ImGuiStyleVar.FramePadding, new Vector2(M3.Space3, M3.Space2)))
        using (ImRaii.PushColor(ImGuiCol.FrameBg, M3.Scheme.SurfaceContainerHighest))
        {
            ImGui.InputTextMultiline("##macroText", ref _inGameMacroText, 500000, new Vector2(width, VulcanUiScaling.Scaled(200f)));
        }

        ImGui.Dummy(new Vector2(0, M3.Space1));
        if (M3Widgets.Button("##parseBtn", "분석 및 미리보기", M3ButtonStyle.Filled, FontAwesomeIcon.Eye,
                enabled: !string.IsNullOrWhiteSpace(_inGameMacroText)))
        {
            ParseInGameMacro();
        }

        if (_inGameMacroError != null)
        {
            ImGui.Dummy(new Vector2(0, M3.Space1));
            M3Widgets.Banner("##macroError", _inGameMacroError, M3Severity.Error, FontAwesomeIcon.ExclamationCircle);
        }

        if (_previewInGameMacro != null)
        {
            ImGui.Dummy(new Vector2(0, M3.Space2));
            DrawInGameMacro미리보기(_previewInGameMacro);
        }
    }

    private static void DrawBrowsingwayErrorDialog()
    {
        using var dialog = M3Dialog.Begin(BrowsingwayErrorDialogId, "Browsingway를 사용할 수 없습니다",
            "Browsingway 플러그인이 없거나 로드되지 않았습니다. 웹 브라우저에서 TeamCraft를 열고 매크로를 여기에 붙여 넣을 수 있습니다.",
            FontAwesomeIcon.ExclamationTriangle);
        if (dialog.IsOpen)
        {
            M3Dialog.Actions([new M3DialogAction("OK", M3ButtonStyle.Filled)]);
        }
    }

    private void DrawInGameMacro미리보기(UserMacro macro)
    {
        using var card = M3Card.Begin("##macro미리보기", "미리보기", FontAwesomeIcon.Eye, M3.AccentFor(2), subtitle: $"{macro.Name}, {macro.Actions.Count} actions");
        M3Text.Draw("최소 능력치(선택 사항)", M3TextStyle.Label);
        M3Widgets.RowNumber("작업 숙련도##previewMinCraft", ref _previewMinCraft, 10, 0);
        M3Widgets.RowNumber("가공 숙련도##previewMinCtrl", ref _previewMinCtrl, 10, 0);
        M3Widgets.RowNumber("CP##previewMinCP", ref _previewMinCP, 5, 0);
        _previewMinCraft = Math.Max(0, _previewMinCraft);
        _previewMinCtrl = Math.Max(0, _previewMinCtrl);
        _previewMinCP = Math.Max(0, _previewMinCP);

        if (M3Widgets.Button("##importInGameBtn", "가져오기", M3ButtonStyle.Filled, FontAwesomeIcon.File가져오기))
        {
            macro.MinCraftsmanship = _previewMinCraft;
            macro.MinControl = _previewMinCtrl;
            macro.MinCP = _previewMinCP;
            가져오기InGameMacro(macro);
        }

        ImGui.SameLine(0, M3.Space2);
        if (M3Widgets.Button("##cancelInGameBtn", "취소", M3ButtonStyle.Text))
        {
            _previewInGameMacro = null;
            _inGameMacroError = null;
        }
    }
    private void ParseInGameMacro()
    {
        _inGameMacroError = null;
        _previewInGameMacro = null;

        try
        {
            var macroName = string.IsNullOrWhiteSpace(_inGameMacroName) ? null : _inGameMacroName;
            var macro = MacroParser.ParseInGameMacro(_inGameMacroText, macroName);

            if (macro == null || macro.Actions.Count == 0)
            {
                _inGameMacroError = "매크로를 분석하지 못했습니다. 인식 가능한 제작 기술 이름이 포함되어 있는지 또는 지원되는 Artisan JSON 내보내기 형식인지 확인하세요.";
            }
            else
            {
                _previewInGameMacro = macro;
                _previewMinCraft = macro.MinCraftsmanship;
                _previewMinCtrl = macro.MinControl;
                _previewMinCP = macro.MinCP;
            }
        }
        catch (Exception ex)
        {
            _inGameMacroError = $"Failed to parse macro: {ex.Message}";
            GatherBuddy.Log.Error($"Failed to parse in-game macro: {ex.Message}");
        }
    }

    private void 가져오기InGameMacro(UserMacro macro)
    {
        try
        {
            var macroLibrary = CraftingGameInterop.UserMacroLibrary;
            macroLibrary.AddMacro(macro, 0);

            GatherBuddy.Log.Information($"가져오기ed in-game macro: {macro.Name}");

            _selectedMacroId = macro.Id;
            _previewInGameMacro = null;
            _inGameMacroText = string.Empty;
            _inGameMacroName = string.Empty;
            _inGameMacroError = null;
        }
        catch (Exception ex)
        {
            _inGameMacroError = $"Failed to import macro: {ex.Message}";
            GatherBuddy.Log.Error($"Failed to import in-game macro: {ex.Message}");
        }
    }


    private void DrawMacroListPanel()
    {
        M3Widgets.SearchField("##macroSearch", "매크로 검색", ref _macroSearch, ImGui.GetContentRegionAvail().X - M3Widgets.IconButtonSize - M3.Space1);
        ImGui.SameLine(0, M3.Space1);
        Ui.CenterInRow(ImGui.GetItemRectSize().Y, M3Widgets.IconButtonSize);
        if (M3Widgets.IconButton("##new가져오기", FontAwesomeIcon.Plus, "매크로 가져오기", M3ButtonStyle.Tonal))
        {
            _selectedMacroId = null;
        }

        ImGui.Dummy(new Vector2(0, M3.Space1));
        var macroLibrary = CraftingGameInterop.UserMacroLibrary;
        var allMacros = macroLibrary.GetAllMacros();
        if (allMacros.Count == 0)
        {
            M3Widgets.EmptyState("##noMacros", "매크로가 없습니다", "가져오기 one with the panel on the right.", FontAwesomeIcon.Scroll);
            return;
        }

        var filtered = string.IsNullOrWhiteSpace(_macroSearch)
            ? allMacros
            : allMacros.FindAll(m => m.Name.Contains(_macroSearch, StringComparison.OrdinalIgnoreCase)
                || (m.Author?.Contains(_macroSearch, StringComparison.OrdinalIgnoreCase) ?? false));

        if (filtered.Count == 0)
        {
            M3Text.Draw("검색 결과가 없습니다.", M3TextStyle.Faint);
            return;
        }

        var iconSize = VulcanUiScaling.Scaled(28f);
        using var rows = ImRaii.Child("##macroRows", new Vector2(-1, -1));
        if (!rows)
        {
            return;
        }

        foreach (var macro in filtered)
        {
            var isSelected = _selectedMacroId == macro.Id;
            var firstIconId = macro.Actions.Count > 0 ? GetSkillIconId(macro.Actions[0]) : 0u;
            var displayName = string.IsNullOrEmpty(macro.Author) ? macro.Name : $"{macro.Name}  ({macro.Author})";
            if (Ui.IconListRow($"##sel_{macro.Id}", firstIconId, displayName, isSelected, iconSize, macro.Actions.Count.ToString()))
            {
                _selectedMacroId = isSelected ? null : macro.Id;
            }

            M3Tooltip.Hovered(macro.MinCraftsmanship > 0 || macro.MinControl > 0 || macro.MinCP > 0
                ? $"{macro.Actions.Count} actions, needs at least {macro.MinCraftsmanship}/{macro.MinControl}/{macro.MinCP}"
                : $"{macro.Actions.Count} actions");
        }
    }

    private void DrawMacroDetail(UserMacro macro, UserMacroLibrary macroLibrary)
    {
        var largeIconSize = VulcanUiScaling.Scaled(48f);
        var start = ImGui.GetCursorScreenPos();
        var firstIconId = macro.Actions.Count > 0 ? GetSkillIconId(macro.Actions[0]) : 0u;
        if (firstIconId > 0)
        {
            M3Widgets.GameIcon(firstIconId, largeIconSize);
            ImGui.SameLine(0, M3.Space3);
        }

        using (ImRaii.Group())
        {
            ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, start.Y + (largeIconSize - ImGui.GetTextLineHeightWithSpacing() * 2f) * 0.5f));
            using (ImRaii.PushFont(M3.TitleMedium))
            {
                ImGui.TextUnformatted(macro.Name);
            }

            M3Text.Draw(string.IsNullOrEmpty(macro.Author) ? macro.Source : $"by {macro.Author}", M3TextStyle.Muted);
        }

        ImGui.SetCursorScreenPos(new Vector2(ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X - M3Widgets.IconButtonSize, start.Y));
        if (M3Widgets.IconButton("##closeDetail", FontAwesomeIcon.Times, "닫기"))
        {
            _selectedMacroId = null;
        }

        ImGui.SetCursorScreenPos(new Vector2(start.X, start.Y + MathF.Max(largeIconSize, M3Widgets.IconButtonSize) + M3.Space2));
        if (_editingMacroStatsId != macro.Id)
        {
            _editingMacroStatsId = macro.Id;
            _editingMacroMinCraft = macro.MinCraftsmanship;
            _editingMacroMinCtrl = macro.MinControl;
            _editingMacroMinCP = macro.MinCP;
        }

        using (M3Card.Begin("##macroStats", "최소 능력치", FontAwesomeIcon.ChartBar, M3.AccentFor(0),
                   subtitle: $"생성일: {macro.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm}"))
        {
            M3Widgets.RowNumber("작업 숙련도##editMinCraft", ref _editingMacroMinCraft, 10, 0);
            M3Widgets.RowNumber("가공 숙련도##editMinCtrl", ref _editingMacroMinCtrl, 10, 0);
            M3Widgets.RowNumber("CP##editMinCP", ref _editingMacroMinCP, 5, 0);
            _editingMacroMinCraft = Math.Max(0, _editingMacroMinCraft);
            _editingMacroMinCtrl = Math.Max(0, _editingMacroMinCtrl);
            _editingMacroMinCP = Math.Max(0, _editingMacroMinCP);
            var changed = _editingMacroMinCraft != macro.MinCraftsmanship || _editingMacroMinCtrl != macro.MinControl || _editingMacroMinCP != macro.MinCP;
            if (M3Widgets.Button("##saveStats", "저장", M3ButtonStyle.Filled, FontAwesomeIcon.저장, enabled: changed))
            {
                macro.MinCraftsmanship = _editingMacroMinCraft;
                macro.MinControl = _editingMacroMinCtrl;
                macro.MinCP = _editingMacroMinCP;
                MacroValidator.InvalidateByMacroId(macro.Id);
                macroLibrary.저장();
                GatherBuddy.Log.Debug($"[MacrosTab] 저장d min stats for macro '{macro.Name}'");
                M3Snackbar.Show("저장d the minimum stats.");
            }

            if (!string.IsNullOrEmpty(macro.TeamcraftUrl))
            {
                M3Widgets.RowCopy("TeamCraft 링크", macro.TeamcraftUrl, iconOnly: true);
            }
        }

        M3Widgets.SectionLabel($"Actions ({macro.Actions.Count})");
        var actionIconSize = VulcanUiScaling.Scaled(24f);
        using (var actions = ImRaii.Child("##macroActions", new Vector2(-1, ImGui.GetContentRegionAvail().Y - M3Widgets.ButtonHeight - M3.Space2), false))
        {
            if (actions)
            {
                for (var i = 0; i < macro.Actions.Count; i++)
                {
                    var actionId = macro.Actions[i];
                    var iconId = GetSkillIconId(actionId);
                    if (iconId > 0)
                    {
                        M3Widgets.GameIcon(iconId, actionIconSize);
                    }
                    else
                    {
                        ImGui.Dummy(new Vector2(actionIconSize));
                    }

                    ImGui.SameLine(0, M3.Space2);
                    Ui.RowText($"{i + 1}.", actionIconSize, M3TextStyle.Faint);
                    ImGui.SameLine(0, M3.Space1);
                    Ui.RowText(((VulcanSkill)actionId).ToString(), actionIconSize);
                }
            }
        }

        if (M3Widgets.HoldButton($"##deleteMacro_{macro.Id}", "매크로 삭제", 1f, M3ButtonStyle.Danger, FontAwesomeIcon.Trash,
                tooltip: "길게 눌러 이 매크로를 삭제합니다."))
        {
            macroLibrary.RemoveMacro(macro.Id);
            _selectedMacroId = null;
            GatherBuddy.Log.Debug($"[MacrosTab] Deleted macro '{macro.Name}'");
            M3Snackbar.Show($"{macro.Name} 매크로를 삭제했습니다.");
        }
    }
    private uint GetSkillIconId(uint skillId)
    {
        if (_skillIconCache.TryGetValue(skillId, out var cached))
        {
            return cached;
        }

        uint iconId = 0;
        try
        {
            if (skillId >= 100000)
            {
                var sheet = Dalamud.GameData.GetExcelSheet<CraftAction>();
                if (sheet != null && sheet.TryGetRow(skillId, out var row))
                {
                    iconId = row.Icon;
                }
            }
            else if (skillId > 0)
            {
                var sheet = Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.Action>();
                if (sheet != null && sheet.TryGetRow(skillId, out var row))
                {
                    iconId = row.Icon;
                }
            }
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Debug($"[MacrosTab] Failed to get icon for skill {skillId}: {ex.Message}");
        }

        _skillIconCache[skillId] = iconId;
        return iconId;
    }
}
