using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Interface;
using FFXIVClientStructs.FFXIV.Client.Game;
using GatherBuddy.Crafting;
using GatherBuddy.RebornUI;
using GatherBuddy.Vulcan;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public class RecipeCraftSettingsPopup
{
    private uint _recipeId;
    private string _recipeName = string.Empty;
    private RecipeCraftSettings _editingSettings = new();
    private CraftingListItem? _editingListItem;
    private CraftingListDefinition? _editingList;
    private bool _isPrecraftMode;

    private List<(uint ItemId, string Name, bool IsHQ)> _foodItems = [];
    private List<(uint ItemId, string Name, bool IsHQ)> _medicineItems = [];
    private List<(uint ItemId, string Name)> _manualItems = [];
    private List<(uint ItemId, string Name)> _squadron수첩Items = [];

    private 매크로ValidationResult? _validationResult;
    private string? _resolved매크로Id;
    private string? _lastValidated매크로Id;
    private uint? _lastValidated음식Id;
    private bool _lastValidated음식HQ;
    private uint? _lastValidated약품Id;
    private bool _lastValidated약품HQ;
    private int _lastValidatedStartingQuality;


    private class 재료Data
    {
        public uint ItemId { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public int Total필요ed { get; set; }
        public int AvailableNQ { get; set; }
        public int AvailableHQ { get; set; }
        public int DesiredHQ { get; set; }
        public bool CanBeHQ { get; set; }
    }

    internal static RebornUI.HostedPanelWindow CreateWindow()
        => new("GatherBuddyRecipeCraftSettings", "제작 설정", new Vector2(500f, 600f), new Vector2(460f, 320f), bodyScrolls: false);

    private void Activate()
    {
        GatherBuddy.RecipeCraftSettingsWindow?.Show(this, DrawContents, () => Subtitle);
    }

    public void 닫기()
    {
        GatherBuddy.RecipeCraftSettingsWindow?.Hide(this);
    }

    private string Subtitle
        => _editingList == null ? _recipeName
            : _isPrecraftMode ? $"{_recipeName} · precraft in {_editingList.Name}"
            : $"{_recipeName} · {_editingList.Name}";

    private readonly List<재료Data> _ingredients = [];
    private bool _useAllNQ = false;
    private uint _active재료HqInputId;
    public System.Action? On저장d { get; set; }
    private static float SettingLabelWidth => VulcanUiScaling.Scaled(130f);

    public void Open(uint recipeId, string recipeName)
    {
        GatherBuddy.Log.Debug($"[RecipeCraftSettingsPopup] Opening popup for recipe {recipeId}: {recipeName}");
        _recipeId = recipeId;
        _recipeName = recipeName;
        _editingListItem = null;
        _editingList = null;
        _isPrecraftMode = false;

        var existing = GatherBuddy.RecipeBrowserSettings.Get(recipeId);
        if (existing != null)
        {
            _editingSettings = new RecipeCraftSettings
            {
                음식Mode = existing.음식Mode,
                음식ItemId = existing.음식ItemId,
                음식HQ = existing.음식HQ,
                약품Mode = existing.약품Mode,
                약품ItemId = existing.약품ItemId,
                약품HQ = existing.약품HQ,
                수첩Mode = existing.수첩Mode,
                수첩ItemId = existing.수첩ItemId,
                Squadron수첩Mode = existing.Squadron수첩Mode,
                Squadron수첩ItemId = existing.Squadron수첩ItemId,
                재료Preferences = [with(existing.재료Preferences)],
                UseAllNQ = existing.UseAllNQ,
                Selected매크로Id = existing.Selected매크로Id,
                SolverOverride = existing.SolverOverride,
            };
        }
        else
        {
            _editingSettings = new RecipeCraftSettings();
        }

        Load소모품();
        Load재료s();
        ResetValidationState();
        Activate();
    }

    public void OpenForListItem(CraftingListItem item, CraftingListDefinition list, string recipeName)
    {
        GatherBuddy.Log.Debug($"[RecipeCraftSettingsPopup] Opening popup for list item {item.RecipeId}: {recipeName}");
        _recipeId = item.RecipeId;
        _recipeName = recipeName;
        _editingListItem = item;
        _editingList = list;
        _isPrecraftMode = false;

        var cs = item.CraftSettings;
        _editingSettings = new RecipeCraftSettings
        {
            음식Mode = cs?.음식Mode ?? ConsumableOverrideMode.목록 설정 따르기,
            음식ItemId = cs?.음식ItemId,
            음식HQ = cs?.음식HQ ?? false,
            약품Mode = cs?.약품Mode ?? ConsumableOverrideMode.목록 설정 따르기,
            약품ItemId = cs?.약품ItemId,
            약품HQ = cs?.약품HQ ?? false,
            수첩Mode = cs?.수첩Mode ?? ConsumableOverrideMode.목록 설정 따르기,
            수첩ItemId = cs?.수첩ItemId,
            Squadron수첩Mode = cs?.Squadron수첩Mode ?? ConsumableOverrideMode.목록 설정 따르기,
            Squadron수첩ItemId = cs?.Squadron수첩ItemId,
            재료Preferences = cs != null ? [with(cs.재료Preferences)] : [],
            UseAllNQ = cs?.UseAllNQ ?? false,
            매크로Mode = (cs != null && (cs.매크로Mode == 매크로OverrideMode.개별 설정 || !string.IsNullOrEmpty(cs.Selected매크로Id) || cs.SolverOverride != SolverOverrideMode.Default))
                ? 매크로OverrideMode.개별 설정
                : 매크로OverrideMode.목록 설정 따르기,
            Selected매크로Id = cs?.Selected매크로Id,
            SolverOverride = cs?.SolverOverride ?? SolverOverrideMode.Default,
        };

        Load소모품();
        Load재료s();
        ResetValidationState();
        Activate();
    }

    public void OpenForPrecraft(uint recipeId, string recipeName, CraftingListDefinition list)
    {
        GatherBuddy.Log.Debug($"[RecipeCraftSettingsPopup] Opening popup for precraft {recipeId}: {recipeName}");
        _recipeId = recipeId;
        _recipeName = recipeName;
        _editingListItem = null;
        _editingList = list;
        _isPrecraftMode = true;

        var cs = list.PrecraftCraftSettings.GetValueOrDefault(recipeId);
        _editingSettings = new RecipeCraftSettings
        {
            음식Mode = cs?.음식Mode ?? ConsumableOverrideMode.목록 설정 따르기,
            음식ItemId = cs?.음식ItemId,
            음식HQ = cs?.음식HQ ?? false,
            약품Mode = cs?.약품Mode ?? ConsumableOverrideMode.목록 설정 따르기,
            약품ItemId = cs?.약품ItemId,
            약품HQ = cs?.약품HQ ?? false,
            수첩Mode = cs?.수첩Mode ?? ConsumableOverrideMode.목록 설정 따르기,
            수첩ItemId = cs?.수첩ItemId,
            Squadron수첩Mode = cs?.Squadron수첩Mode ?? ConsumableOverrideMode.목록 설정 따르기,
            Squadron수첩ItemId = cs?.Squadron수첩ItemId,
            재료Preferences = cs != null ? [with(cs.재료Preferences)] : [],
            UseAllNQ = cs?.UseAllNQ ?? false,
            매크로Mode = (cs != null && (cs.매크로Mode == 매크로OverrideMode.개별 설정 || !string.IsNullOrEmpty(cs.Selected매크로Id) || cs.SolverOverride != SolverOverrideMode.Default))
                ? 매크로OverrideMode.개별 설정
                : 매크로OverrideMode.목록 설정 따르기,
            Selected매크로Id = cs?.Selected매크로Id,
            SolverOverride = cs?.SolverOverride ?? SolverOverrideMode.Default,
        };

        Load소모품();
        Load재료s();
        ResetValidationState();
        Activate();
    }

    private void DrawContents()
    {
        RefreshValidationIf필요ed();
        var footer = M3Widgets.ButtonHeight + M3.Space1 + ImGui.GetStyle().ItemSpacing.Y * 2f;
        using (var body = ImRaii.Child("##craftSettingsBody", new Vector2(-1, -footer), false))
        {
            if (body)
            {
                using (M3Card.Begin("##craftSolver", "매크로 또는 계산기", FontAwesomeIcon.Scroll, M3.AccentFor(0)))
                {
                    Draw매크로Selector();
                    Draw매크로ValidationStatus();
                    DrawRaphaelValidationStatus();
                }

                using (M3Card.Begin("##craft소모품", "소모품", FontAwesomeIcon.Utensils, M3.AccentFor(1)))
                {
                    Draw음식Selector();
                    Draw약품Selector();
                    Draw수첩Selector();
                    DrawSquadron수첩Selector();
                }

                Draw재료Quality();
            }
        }

        ImGui.Dummy(new Vector2(0, M3.Space1));
        if (M3Widgets.Button("##save", "저장", M3ButtonStyle.Filled, FontAwesomeIcon.저장))
        {
            if (!string.IsNullOrEmpty(_resolved매크로Id))
            {
                매크로Validator.Invalidate(_recipeId, _resolved매크로Id);
            }

            저장재료Preferences();
            if (_editingListItem != null && _editingList != null)
            {
                _editingListItem.CraftSettings = BuildPersistedSettings();
                _editingListItem.재료Preferences.Clear();
                GatherBuddy.CraftingListManager.저장List(_editingList);
            }
            else if (_isPrecraftMode && _editingList != null)
            {
                _editingList.SetPrecraftCraftSettings(_recipeId, BuildPersistedSettings());
                GatherBuddy.CraftingListManager.저장List(_editingList);
            }
            else
            {
                _editingSettings = BuildPersistedSettings() ?? new RecipeCraftSettings();
                GatherBuddy.RecipeBrowserSettings.Set(_recipeId, _editingSettings);
                GatherBuddy.RecipeBrowserSettings.저장();
            }

            QueueCurrentRaphaelWarmup();
            On저장d?.Invoke();
            M3Snackbar.Show($"저장d the craft settings for {_recipeName}.");
        }

        ImGui.SameLine(0, M3.Space2);
        if (M3Widgets.Button("##clearAll", "모두 초기화", M3ButtonStyle.Text, FontAwesomeIcon.Eraser,
                tooltip: "이 레시피의 모든 설정을 제거합니다."))
        {
            _editingSettings.Clear();
            if (_editingListItem != null && _editingList != null)
            {
                _editingListItem.CraftSettings = null;
                _editingListItem.재료Preferences.Clear();
                GatherBuddy.CraftingListManager.저장List(_editingList);
            }
            else if (_isPrecraftMode && _editingList != null)
            {
                _editingList.SetPrecraftCraftSettings(_recipeId, null);
                GatherBuddy.CraftingListManager.저장List(_editingList);
            }
            else
            {
                GatherBuddy.RecipeBrowserSettings.Remove(_recipeId);
                GatherBuddy.RecipeBrowserSettings.저장();
            }

            QueueCurrentRaphaelWarmup();
            On저장d?.Invoke();
        }

        ImGui.SameLine(0, M3.Space2);
        if (M3Widgets.Button("##cancel", "닫기", M3ButtonStyle.Text))
        {
            닫기();
        }
    }

    private void ResetValidationState()
    {
        _validationResult = null;
        _resolved매크로Id = null;
        _lastValidated매크로Id = null;
        _lastValidated음식Id = null;
        _lastValidated음식HQ = false;
        _lastValidated약품Id = null;
        _lastValidated약품HQ = false;
        _lastValidatedStartingQuality = -1;
    }

    private RecipeCraftSettings BuildCurrentSettings()
    {
        var settings = _editingSettings.Clone();
        if (_editingListItem == null && !_isPrecraftMode)
        {
            settings.음식Mode = settings.음식ItemId.HasValue ? ConsumableOverrideMode.개별 설정 : ConsumableOverrideMode.목록 설정 따르기;
            settings.약품Mode = settings.약품ItemId.HasValue ? ConsumableOverrideMode.개별 설정 : ConsumableOverrideMode.목록 설정 따르기;
            settings.수첩Mode = settings.수첩ItemId.HasValue ? ConsumableOverrideMode.개별 설정 : ConsumableOverrideMode.목록 설정 따르기;
            settings.Squadron수첩Mode = settings.Squadron수첩ItemId.HasValue ? ConsumableOverrideMode.개별 설정 : ConsumableOverrideMode.목록 설정 따르기;
        }

        return settings;
    }

    private RecipeCraftSettings GetSettingsForEvaluation()
    {
        var settings = BuildCurrentSettings();
        var recipe = RecipeManager.GetRecipe(_recipeId);
        if (_editingList == null || !recipe.HasValue)
        {
            return settings;
        }

        return CraftingQualityPolicyResolver.BuildEffectiveSettings(recipe.Value, settings, _editingList.UseAllHQ) ?? settings;
    }

    private RecipeCraftSettings? BuildPersistedSettings()
    {
        var settings = BuildCurrentSettings();
        if (_editingListItem == null && !_isPrecraftMode)
        {
            settings.매크로Mode = 매크로OverrideMode.개별 설정;
        }

        if (!settings.HasAnySettings())
        {
            return null;
        }

        return new RecipeCraftSettings
        {
            음식Mode = settings.음식Mode,
            음식ItemId = settings.음식Mode == ConsumableOverrideMode.개별 설정 ? settings.음식ItemId : null,
            음식HQ = settings.음식Mode == ConsumableOverrideMode.개별 설정 && settings.음식ItemId.HasValue && settings.음식HQ,
            약품Mode = settings.약품Mode,
            약품ItemId = settings.약품Mode == ConsumableOverrideMode.개별 설정 ? settings.약품ItemId : null,
            약품HQ = settings.약품Mode == ConsumableOverrideMode.개별 설정 && settings.약품ItemId.HasValue && settings.약품HQ,
            수첩Mode = settings.수첩Mode,
            수첩ItemId = settings.수첩Mode == ConsumableOverrideMode.개별 설정 ? settings.수첩ItemId : null,
            Squadron수첩Mode = settings.Squadron수첩Mode,
            Squadron수첩ItemId = settings.Squadron수첩Mode == ConsumableOverrideMode.개별 설정 ? settings.Squadron수첩ItemId : null,
            재료Preferences = [with(settings.재료Preferences)],
            UseAllNQ = settings.UseAllNQ,
            매크로Mode = settings.매크로Mode,
            Selected매크로Id = settings.매크로Mode == 매크로OverrideMode.개별 설정 ? settings.Selected매크로Id : null,
            SolverOverride = settings.매크로Mode == 매크로OverrideMode.개별 설정 ? settings.SolverOverride : SolverOverrideMode.Default,
        };
    }

    private RaphaelAssessment GetRaphaelAssessment()
    {
        var evaluationSettings = GetSettingsForEvaluation();
        if (_isPrecraftMode && _editingList != null)
        {
            if (RaphaelAssessmentService.TryAssessListPrecraft(_recipeId, _editingList, evaluationSettings, out var precraftAssessment))
            {
                return precraftAssessment;
            }
        }
        else if (_editingList != null)
        {
            if (RaphaelAssessmentService.TryAssessListRecipe(_recipeId, _editingList, evaluationSettings, out var listAssessment))
            {
                return listAssessment;
            }
        }
        else if (RaphaelAssessmentService.TryAssessRecipe(_recipeId, evaluationSettings, out var recipeAssessment))
        {
            return recipeAssessment;
        }

        return new RaphaelAssessment(
            RaphaelAssessmentState.Unavailable,
            RaphaelAssessmentOutcome.없음,
            "Raphael 검증을 사용할 수 없습니다.",
            "이 레시피에 사용할 수 있는 능력치가 없습니다.");
    }

    private bool UsesRaphaelSolverForEdit()
    {
        if (_editingList == null)
        {
            var recipe = RecipeManager.GetRecipe(_recipeId);
            if (!recipe.HasValue)
            {
                return true;
            }

            var item = new CraftingListItem(_recipeId, 1)
            {
                IsOriginalRecipe = true,
                CraftSettings = GetSettingsForEvaluation(),
            };
            var recipeExecutionContext = CraftingContextResolver.ResolveExecutionContext(item, recipe.Value, null);
            return CraftingContextResolver.UsesRaphaelSolver(recipeExecutionContext);
        }

        if (_editingListItem != null)
        {
            return !CraftingContextResolver.TryResolveListExecutionContext(_editingList, _editingListItem, GetSettingsForEvaluation(), out var itemExecutionContext)
                || CraftingContextResolver.UsesRaphaelSolver(itemExecutionContext);
        }

        return !CraftingContextResolver.TryResolveListExecutionContext(_editingList, _recipeId, !_isPrecraftMode, GetSettingsForEvaluation(), out var listExecutionContext)
            || CraftingContextResolver.UsesRaphaelSolver(listExecutionContext);
    }

    private void DrawRaphaelValidationStatus()
    {
        저장재료Preferences();
        if (!UsesRaphaelSolverForEdit())
        {
            M3Text.Draw("현재 선택에서는 Raphael을 사용하지 않습니다.", M3TextStyle.Faint);
            return;
        }

        var assessment = GetRaphaelAssessment();
        var color = assessment.State switch
        {
            RaphaelAssessmentState.Ready when assessment.Outcome is RaphaelAssessmentOutcome.FullQuality
                or RaphaelAssessmentOutcome.CollectibleTier3
                or RaphaelAssessmentOutcome.MinimumQualityMet
                or RaphaelAssessmentOutcome.NoQualityRequired
                => M3.Scheme.Success,
            RaphaelAssessmentState.Ready => M3.Scheme.Warning,
            RaphaelAssessmentState.Failed => M3.Scheme.Error,
            RaphaelAssessmentState.Unavailable => M3.Scheme.Warning,
            _ => M3.Scheme.Outline,
        };

        M3Badge.Draw($"Raphael: {assessment.Summary}", color, assessment.Details);
    }

    private void QueueCurrentRaphaelWarmup()
    {
        var persistedSettings = BuildPersistedSettings();
        if (_isPrecraftMode && _editingList != null)
        {
            RaphaelAssessmentService.TryQueueWarmupForPrecraft(_recipeId, _editingList, persistedSettings);
            return;
        }

        if (_editingList != null)
        {
            RaphaelAssessmentService.TryQueueWarmupForListRecipe(_recipeId, _editingList, persistedSettings);
            return;
        }

        RaphaelAssessmentService.TryQueueWarmupForRecipe(_recipeId, persistedSettings);
    }

    private string? ResolveEffective매크로IdForEdit()
    {
        if (_editingListItem == null && !_isPrecraftMode)
        {
            return _editingSettings.SolverOverride == SolverOverrideMode.Default
                ? _editingSettings.Selected매크로Id
                : null;
        }

        if (_editingSettings.매크로Mode == 매크로OverrideMode.개별 설정)
        {
            return _editingSettings.SolverOverride == SolverOverrideMode.Default
                ? _editingSettings.Selected매크로Id
                : null;
        }

        var inheritedSolverOverride = _isPrecraftMode
            ? _editingList?.DefaultPrecraftSolverOverride ?? SolverOverrideMode.Default
            : _editingList?.DefaultFinalSolverOverride ?? SolverOverrideMode.Default;
        if (inheritedSolverOverride != SolverOverrideMode.Default)
        {
            return null;
        }

        return _isPrecraftMode ? _editingList?.DefaultPrecraft매크로Id : _editingList?.DefaultFinal매크로Id;
    }

    private void RefreshValidationIf필요ed()
    {
        저장재료Preferences();
        var evaluationSettings = GetSettingsForEvaluation();
        var macroId = ResolveEffective매크로IdForEdit();
        _resolved매크로Id = macroId;
        var list소모품 = _editingList?.소모품;
        var effective음식Id = evaluationSettings.음식Mode switch
        {
            ConsumableOverrideMode.개별 설정 => evaluationSettings.음식ItemId,
            ConsumableOverrideMode.목록 설정 따르기 => list소모품?.음식ItemId,
            _ => null,
        };
        var effective음식HQ = evaluationSettings.음식Mode switch
        {
            ConsumableOverrideMode.개별 설정 => evaluationSettings.음식HQ,
            ConsumableOverrideMode.목록 설정 따르기 => list소모품?.음식HQ ?? false,
            _ => false,
        };
        var effective약품Id = evaluationSettings.약품Mode switch
        {
            ConsumableOverrideMode.개별 설정 => evaluationSettings.약품ItemId,
            ConsumableOverrideMode.목록 설정 따르기 => list소모품?.약품ItemId,
            _ => null,
        };
        var effective약품HQ = evaluationSettings.약품Mode switch
        {
            ConsumableOverrideMode.개별 설정 => evaluationSettings.약품HQ,
            ConsumableOverrideMode.목록 설정 따르기 => list소모품?.약품HQ ?? false,
            _ => false,
        };

        var recipe = RecipeManager.GetRecipe(_recipeId);
        var startingQuality = recipe.HasValue
            ? CraftingQualityPolicyResolver.Resolve(recipe.Value, evaluationSettings).CalculateGuaranteedInitialQuality(recipe.Value)
            : 0;

        if (macroId == _lastValidated매크로Id
            && effective음식Id == _lastValidated음식Id
            && effective음식HQ == _lastValidated음식HQ
            && effective약품Id == _lastValidated약품Id
            && effective약품HQ == _lastValidated약품HQ
            && startingQuality == _lastValidatedStartingQuality)
        {
            return;
        }

        _lastValidated매크로Id = macroId;
        _lastValidated음식Id = effective음식Id;
        _lastValidated음식HQ = effective음식HQ;
        _lastValidated약품Id = effective약품Id;
        _lastValidated약품HQ = effective약품HQ;
        _lastValidatedStartingQuality = startingQuality;

        if (string.IsNullOrEmpty(macroId))
        {
            _validationResult = null;
            return;
        }

        매크로Validator.Invalidate(_recipeId, macroId);
        _validationResult = 매크로Validator.GetOrCompute(_recipeId, macroId, evaluationSettings, list소모품);
        GatherBuddy.Log.Debug($"[RecipeCraftSettingsPopup] Validation refreshed: {(_validationResult == null ? "null" : _validationResult.IsValid ? "PASS" : $"FAIL ({_validationResult.Failure})")}");
    }

    private void Draw매크로ValidationStatus()
    {
        if (string.IsNullOrEmpty(_resolved매크로Id))
        {
            return;
        }

        if (_validationResult == null || _validationResult.Failure == 매크로ValidationFailure.NoStats)
        {
            M3Text.Draw("검증: 이 직업의 장비 능력치가 없습니다.", M3TextStyle.Faint);
            return;
        }

        var details = $"Progress: {_validationResult.FinalProgress}/{_validationResult.RequiredProgress}\n"
          + $"Quality: {_validationResult.FinalQuality}\n"
          + $"Remaining durability: {_validationResult.FinalDurability}";
        if (_validationResult.IsValid)
        {
            M3Badge.Draw("검증: 통과", M3.Scheme.Success, "The macro completes the craft.\n" + details
              + (_validationResult.SkippedConditionGatedCount > 0
                    ? $"\nSkipped {_validationResult.SkippedConditionGatedCount} condition-gated actions"
                    : string.Empty));
            return;
        }

        var (color, label) = _validationResult.Failure switch
        {
            매크로ValidationFailure.CPExhausted => (M3.Scheme.Error, "fails, CP runs out"),
            매크로ValidationFailure.DurabilityFailed => (M3.Scheme.Error, "fails, durability breaks"),
            매크로ValidationFailure.InsufficientProgress => (M3.Scheme.Warning, "warning, not enough progress"),
            매크로ValidationFailure.ActionUnusable => (M3.Scheme.Warning, "warning, an action can't be used"),
            _ => (M3.Scheme.Error, "fails"),
        };
        M3Badge.Draw($"Validation: {label} at step {_validationResult.FailedAtStep}", color, details);
    }

    private static readonly M3Segment[] 매크로ModeSegments = [new("목록 설정 따르기", FontAwesomeIcon.LevelDownAlt, "목록의 선택 사용"), new("개별 설정", FontAwesomeIcon.Check)];

    private static readonly M3Segment[] OverrideModeSegments =
    [
        new("목록 설정 따르기", FontAwesomeIcon.LevelDownAlt, "목록의 선택 사용"),
        new("없음", FontAwesomeIcon.Ban, "사용 안 함"),
        new("개별 설정", FontAwesomeIcon.Check),
    ];

    private bool InListContext
        => _editingListItem != null || _isPrecraftMode;

    private void SettingLabel(string label)
    {
        Ui.RowText(label, InListContext ? M3Widgets.SegmentedHeight : M3Widgets.ComboHeight);
        ImGui.SameLine(SettingLabelWidth);
    }

    private static bool DrawModeChoice(string id, ref int mode, M3Segment[] segments, string inheritedLabel, int specificIndex)
    {
        var picked = M3Widgets.SegmentedButtons(id, segments, mode, M3Widgets.SegmentedWidth(segments));
        if (picked >= 0 && picked != mode)
        {
            mode = picked;
        }

        if (mode == 0)
        {
            ImGui.SameLine(0, M3.Space2);
            Ui.RowText($"목록: {inheritedLabel}", M3Widgets.SegmentedHeight, M3TextStyle.Muted);
            return false;
        }

        if (mode != specificIndex)
        {
            return false;
        }

        ImGui.SetCursorPosX(SettingLabelWidth);
        return true;
    }

    private void Draw매크로Selector()
    {
        SettingLabel("매크로");
        var all매크로s = CraftingGameInterop.User매크로Library.GetAll매크로s();
        if (InListContext)
        {
            var mode = (int)_editingSettings.매크로Mode;
            var inheritedId = _isPrecraftMode ? _editingList?.DefaultPrecraft매크로Id : _editingList?.DefaultFinal매크로Id;
            var inheritedSolverOverride = _isPrecraftMode
                ? _editingList?.DefaultPrecraftSolverOverride ?? SolverOverrideMode.Default
                : _editingList?.DefaultFinalSolverOverride ?? SolverOverrideMode.Default;
            var specific = DrawModeChoice("##매크로Mode", ref mode, 매크로ModeSegments, Get매크로SelectionName(inheritedId, inheritedSolverOverride, all매크로s), 1);
            _editingSettings.매크로Mode = (매크로OverrideMode)mode;
            if (!specific)
            {
                return;
            }
        }

        Draw매크로Combo(all매크로s);
    }

    private static readonly (string Label, SolverOverrideMode Mode, string? Tooltip)[] SolverChoices =
    [
        ("기본값, 계산기 사용", SolverOverrideMode.Default, null),
        ("표준 계산기", SolverOverrideMode.StandardSolver, null),
        ("Raphael 계산기", SolverOverrideMode.RaphaelSolver, null),
        ("진행도 우선", SolverOverrideMode.ProgressOnlySolver, "작업량 증가 기술만 사용하고 품질 단계는 생략합니다. 빠른 일반 품질 제작입니다."),
    ];

    private void Draw매크로Combo(List<User매크로> all매크로s)
    {
        int index;
        if (!string.IsNullOrEmpty(_editingSettings.Selected매크로Id) && _editingSettings.SolverOverride == SolverOverrideMode.Default)
        {
            var macroIndex = all매크로s.FindIndex(m => m.Id == _editingSettings.Selected매크로Id);
            index = macroIndex < 0 ? -1 : SolverChoices.Length + macroIndex;
        }
        else
        {
            index = Array.FindIndex(SolverChoices, c => c.Mode == _editingSettings.SolverOverride);
        }

        string Label(int i)
        {
            if (i < SolverChoices.Length)
            {
                return SolverChoices[i].Label;
            }

            var macro = all매크로s[i - SolverChoices.Length];
            return macro.MinCraftsmanship > 0 || macro.MinControl > 0 || macro.MinCP > 0
                ? $"{macro.Name} ({macro.MinCraftsmanship}/{macro.MinControl}/{macro.MinCP})"
                : macro.Name;
        }

        if (!M3Widgets.Combo("##매크로Selector", ref index, SolverChoices.Length + all매크로s.Count, Label, ImGui.GetContentRegionAvail().X - M3Card.RightInset,
                Get매크로SelectionName(_editingSettings.Selected매크로Id, _editingSettings.SolverOverride, all매크로s), all매크로s.Count > 6,
                itemTooltip: i => i < SolverChoices.Length ? SolverChoices[i].Tooltip : null))
        {
            return;
        }

        if (index < SolverChoices.Length)
        {
            _editingSettings.Selected매크로Id = null;
            _editingSettings.SolverOverride = SolverChoices[index].Mode;
        }
        else
        {
            _editingSettings.Selected매크로Id = all매크로s[index - SolverChoices.Length].Id;
            _editingSettings.SolverOverride = SolverOverrideMode.Default;
        }
    }

    private static string Get매크로SelectionName(string? macroId, SolverOverrideMode solverOverride, List<User매크로> all매크로s)
        => solverOverride switch
        {
            SolverOverrideMode.StandardSolver => "표준 계산기",
            SolverOverrideMode.RaphaelSolver => "Raphael 계산기",
            SolverOverrideMode.ProgressOnlySolver => "진행도 우선",
            _ when !string.IsNullOrEmpty(macroId) => all매크로s.Find(m => m.Id == macroId)?.Name ?? "(macro not found)",
            _ => "기본값, 계산기 사용",
        };

    private static string ItemLabel(string name, bool hq)
        => hq ? $"{name} {(char)SeIconChar.HighQuality}" : name;

    private static bool DrawConsumableCombo(string id, List<(uint ItemId, string Name, bool IsHQ)> items, ref uint? itemId, ref bool hq)
    {
        var current = itemId;
        var currentHq = hq;
        var index = current.HasValue ? items.FindIndex(i => i.ItemId == current.Value && i.IsHQ == currentHq) + 1 : 0;
        if (!M3Widgets.Combo(id, ref index, items.Count + 1, i => i == 0 ? "없음" : ItemLabel(items[i - 1].Name, items[i - 1].IsHQ),
                ImGui.GetContentRegionAvail().X - M3Card.RightInset, "없음", items.Count > 8))
        {
            return false;
        }

        if (index <= 0)
        {
            itemId = null;
            hq = false;
        }
        else
        {
            itemId = items[index - 1].ItemId;
            hq = items[index - 1].IsHQ;
        }

        return true;
    }

    private static bool Draw수첩Combo(string id, List<(uint ItemId, string Name)> items, ref uint? itemId)
    {
        var current = itemId ?? 0;
        var index = current == 0 ? 0 : items.FindIndex(i => i.ItemId == current) + 1;
        if (!M3Widgets.Combo(id, ref index, items.Count + 1, i => i == 0 ? "없음" : items[i - 1].Name, ImGui.GetContentRegionAvail().X - M3Card.RightInset, "없음"))
        {
            return false;
        }

        itemId = index <= 0 ? null : items[index - 1].ItemId;
        return true;
    }

    private void Draw음식Selector()
    {
        SettingLabel("음식");
        if (InListContext)
        {
            var mode = (int)_editingSettings.음식Mode;
            var specific = DrawModeChoice("##음식Mode", ref mode, OverrideModeSegments,
                GetConsumableDisplayName(_editingList?.소모품.음식ItemId, _editingList?.소모품.음식HQ ?? false), 2);
            _editingSettings.음식Mode = (ConsumableOverrideMode)mode;
            if (!specific)
            {
                return;
            }
        }

        var foodId = _editingSettings.음식ItemId;
        var foodHq = _editingSettings.음식HQ;
        if (DrawConsumableCombo("##음식Selector", _foodItems, ref foodId, ref foodHq))
        {
            _editingSettings.음식ItemId = foodId;
            _editingSettings.음식HQ = foodHq;
        }
    }

    private void Draw약품Selector()
    {
        SettingLabel("약품");
        if (InListContext)
        {
            var mode = (int)_editingSettings.약품Mode;
            var specific = DrawModeChoice("##약품Mode", ref mode, OverrideModeSegments,
                GetConsumableDisplayName(_editingList?.소모품.약품ItemId, _editingList?.소모품.약품HQ ?? false), 2);
            _editingSettings.약품Mode = (ConsumableOverrideMode)mode;
            if (!specific)
            {
                return;
            }
        }

        var medicineId = _editingSettings.약품ItemId;
        var medicineHq = _editingSettings.약품HQ;
        if (DrawConsumableCombo("##약품Selector", _medicineItems, ref medicineId, ref medicineHq))
        {
            _editingSettings.약품ItemId = medicineId;
            _editingSettings.약품HQ = medicineHq;
        }
    }

    private void Draw수첩Selector()
    {
        SettingLabel("수첩");
        if (InListContext)
        {
            var mode = (int)_editingSettings.수첩Mode;
            var list수첩Id = _editingList?.소모품.수첩ItemId;
            var specific = DrawModeChoice("##수첩Mode", ref mode, OverrideModeSegments, list수첩Id.HasValue ? GetItemName(list수첩Id.Value) : "없음", 2);
            _editingSettings.수첩Mode = (ConsumableOverrideMode)mode;
            if (!specific)
            {
                return;
            }
        }

        var manualId = _editingSettings.수첩ItemId;
        if (Draw수첩Combo("##수첩Selector", _manualItems, ref manualId))
        {
            _editingSettings.수첩ItemId = manualId;
        }
    }

    private void DrawSquadron수첩Selector()
    {
        SettingLabel("소대 수첩");
        if (InListContext)
        {
            var mode = (int)_editingSettings.Squadron수첩Mode;
            var listSquadronId = _editingList?.소모품.Squadron수첩ItemId;
            var specific = DrawModeChoice("##SquadronMode", ref mode, OverrideModeSegments, listSquadronId.HasValue ? GetItemName(listSquadronId.Value) : "없음", 2);
            _editingSettings.Squadron수첩Mode = (ConsumableOverrideMode)mode;
            if (!specific)
            {
                return;
            }
        }

        var squadronId = _editingSettings.Squadron수첩ItemId;
        if (Draw수첩Combo("##Squadron수첩Selector", _squadron수첩Items, ref squadronId))
        {
            _editingSettings.Squadron수첩ItemId = squadronId;
        }
    }

    private static string GetConsumableDisplayName(uint? itemId, bool hq)
        => itemId.HasValue ? GetItemName(itemId.Value) + (hq ? $" {(char)SeIconChar.HighQuality}" : "") : "없음";

    private void Load소모품()
    {
        _foodItems.Clear();
        _medicineItems.Clear();
        _manualItems.Clear();
        _squadron수첩Items.Clear();

        var itemSheet = Dalamud.GameData.GetExcelSheet<Item>();
        if (itemSheet == null)
        {
            return;
        }

        foreach (var item in itemSheet)
        {
            if (IsCrafters음식(item))
            {
                var name = item.Name.ExtractText();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    _foodItems.Add((item.RowId, name, false));
                    if (item.CanBeHq)
                    {
                        _foodItems.Add((item.RowId, name, true));
                    }
                }
            }
            else if (IsCraftersPot(item))
            {
                var name = item.Name.ExtractText();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    _medicineItems.Add((item.RowId, name, false));
                    if (item.CanBeHq)
                    {
                        _medicineItems.Add((item.RowId, name, true));
                    }
                }
            }
            else if (IsCrafters수첩(item))
            {
                var name = item.Name.ExtractText();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    _manualItems.Add((item.RowId, name));
                }
            }
            else if (IsSquadron수첩(item))
            {
                var name = item.Name.ExtractText();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    _squadron수첩Items.Add((item.RowId, name));
                }
            }
        }

        _foodItems = Sort소모품(_foodItems);
        _medicineItems = Sort소모품(_medicineItems);
        _manualItems = Sort소모품(_manualItems);
        _squadron수첩Items = Sort소모품(_squadron수첩Items);
    }

    private static List<(uint ItemId, string Name, bool IsHQ)> Sort소모품(List<(uint ItemId, string Name, bool IsHQ)> items)
    {
        var keyedItems = new List<((uint ItemId, string Name, bool IsHQ) Item, bool Missing, int Index)>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            keyedItems.Add((items[i], !HasItemInInventory(items[i].ItemId, items[i].IsHQ), i));
        }

        keyedItems.Sort(static (lhs, rhs) =>
        {
            var order = lhs.Missing.CompareTo(rhs.Missing);
            if (order != 0)
            {
                return order;
            }

            order = string.Compare(lhs.Item.Name, rhs.Item.Name, StringComparison.CurrentCulture);
            if (order != 0)
            {
                return order;
            }

            order = (lhs.Item.IsHQ ? 0 : 1).CompareTo(rhs.Item.IsHQ ? 0 : 1);
            return order != 0 ? order : lhs.Index.CompareTo(rhs.Index);
        });
        return keyedItems.ConvertAll(static keyed => keyed.Item);
    }

    private static List<(uint ItemId, string Name)> Sort소모품(List<(uint ItemId, string Name)> items)
    {
        var keyedItems = new List<((uint ItemId, string Name) Item, bool Missing, int Index)>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            keyedItems.Add((items[i], !HasItemInInventory(items[i].ItemId, false), i));
        }

        keyedItems.Sort(static (lhs, rhs) =>
        {
            var order = lhs.Missing.CompareTo(rhs.Missing);
            if (order != 0)
            {
                return order;
            }

            order = string.Compare(lhs.Item.Name, rhs.Item.Name, StringComparison.CurrentCulture);
            return order != 0 ? order : lhs.Index.CompareTo(rhs.Index);
        });
        return keyedItems.ConvertAll(static keyed => keyed.Item);
    }

    private static bool HasParam(Item음식? consumable, Predicate<uint> match)
    {
        if (consumable == null)
        {
            return false;
        }

        foreach (var param in consumable.Value.Params)
        {
            if (match(param.BaseParam.RowId))
            {
                return true;
            }
        }

        return false;
    }

    private static Item음식? GetItemConsumableProperties(Item item, bool hq)
    {
        if (!item.ItemAction.IsValid)
        {
            return null;
        }

        var action = item.ItemAction.Value;
        var actionParams = hq ? action.DataHQ : action.Data;
        if (actionParams[0] is not 48 and not 49)
        {
            return null;
        }

        return Dalamud.GameData.GetExcelSheet<Item음식>()?.GetRow(actionParams[1]);
    }

    private static bool IsCrafters음식(Item item)
    {
        if (item.ItemUICategory.RowId != 46)
        {
            return false;
        }

        return HasParam(GetItemConsumableProperties(item, false), static id => id is 11 or 70 or 71);
    }

    private static bool IsCraftersPot(Item item)
    {
        if (item.ItemUICategory.RowId != 44)
        {
            return false;
        }

        return HasParam(GetItemConsumableProperties(item, false), static id => id is 11 or 70 or 71 or 69 or 68);
    }

    private static bool IsCrafters수첩(Item item)
    {
        if (item.ItemUICategory.RowId != 63)
        {
            return false;
        }

        if (!item.ItemAction.IsValid)
        {
            return false;
        }

        var action = item.ItemAction.Value;
        return action.Action.RowId == 816 && action.Data[0] is 300 or 301 or 1751 or 5329;
    }

    private static bool IsSquadron수첩(Item item)
    {
        if (item.ItemUICategory.RowId != 63)
        {
            return false;
        }

        if (!item.ItemAction.IsValid)
        {
            return false;
        }

        var action = item.ItemAction.Value;
        return action.Action.RowId == 816 && action.Data[0] is 2291 or 2292 or 2293 or 2294;
    }

    private static string GetItemName(uint itemId)
    {
        var itemSheet = Dalamud.GameData.GetExcelSheet<Item>();
        if (itemSheet != null && itemSheet.TryGetRow(itemId, out var item))
        {
            return item.Name.ExtractText();
        }

        return "Unknown";
    }

    private void Load재료s()
    {
        _ingredients.Clear();
        var recipe = RecipeManager.GetRecipe(_recipeId);
        if (!recipe.HasValue)
        {
            return;
        }

        var qualityDisplaySettings = _editingList != null
            ? CraftingQualityPolicyResolver.BuildEffectiveSettings(recipe.Value, _editingSettings, _editingList.UseAllHQ) ?? _editingSettings.Clone()
            : _editingSettings.Clone();
        _useAllNQ = qualityDisplaySettings.UseAllNQ;

        var ingredients = RecipeManager.Get재료s(recipe.Value);
        foreach (var (itemId, amount) in ingredients)
        {
            var item = Dalamud.GameData.GetExcelSheet<Item>()?.GetRow(itemId);
            if (item == null)
            {
                continue;
            }

            var (availNQ, availHQ) = GetInventoryCountSplit(itemId);
            var desiredHQ = qualityDisplaySettings.재료Preferences.GetValueOrDefault(itemId, 0);
            var canBeHQ = item.Value.CanBeHq;

            _ingredients.Add(new 재료Data
            {
                ItemId = itemId,
                ItemName = item.Value.Name.ExtractText(),
                Total필요ed = amount,
                AvailableNQ = availNQ,
                AvailableHQ = availHQ,
                DesiredHQ = canBeHQ ? desiredHQ : 0,
                CanBeHQ = canBeHQ
            });
        }
    }

    private void 저장재료Preferences()
    {
        _editingSettings.재료Preferences.Clear();
        foreach (var ing in _ingredients)
        {
            if (ing.DesiredHQ > 0)
            {
                _editingSettings.재료Preferences[ing.ItemId] = ing.DesiredHQ;
            }
        }
        _editingSettings.UseAllNQ = _useAllNQ;

        var recipe = RecipeManager.GetRecipe(_recipeId);
        if (_editingList != null
            && _editingList.UseAllHQ
            && !_editingSettings.UseAllNQ
            && recipe.HasValue
            && CraftingQualityPolicyResolver.MatchesAllHQPreferences(recipe.Value, _editingSettings.재료Preferences))
        {
            _editingSettings.재료Preferences.Clear();
        }
    }

    private int CalculateCurrentQuality(Recipe recipe)
    {
        var preferences = new Dictionary<uint, int>();
        foreach (var ing in _ingredients)
        {
            if (ing.DesiredHQ > 0)
            {
                preferences[ing.ItemId] = ing.DesiredHQ;
            }
        }
        return QualityCalculator.CalculateInitialQuality(recipe, preferences);
    }

    private static int CalculateMaxQuality(Recipe recipe)
    {
        var lt = recipe.RecipeLevelTable.Value;
        return (int)(lt.Quality * recipe.QualityFactor / 100);
    }

    private void Draw재료Quality()
    {
        if (_ingredients.Count == 0)
        {
            return;
        }

        var recipe = RecipeManager.GetRecipe(_recipeId);
        var subtitle = recipe.HasValue ? $"Starting quality {CalculateCurrentQuality(recipe.Value)} of {CalculateMaxQuality(recipe.Value)}" : null;
        using var card = M3Card.Begin("##craft재료s", "재료 품질", FontAwesomeIcon.Gem, M3.AccentFor(2), subtitle: subtitle);
        M3Widgets.LabeledCheckbox("일반 품질 우선##ingredientNQ", ref _useAllNQ,
            tooltip: "Use NQ materials by default, falling back to HQ only when there isn't enough NQ.\nThe HQ amounts below still apply.");
        if (_editingList is { UseAllHQ: true })
        {
            M3Text.Draw("The list uses all HQ by default. Change the amounts below to override it for this item.", M3TextStyle.Muted, true);
        }

        using var style = M3Table.PushStyle();
        var needWidth = MathF.Ceiling(M3Text.Measure("필요", M3TextStyle.Label).X);
        var nqWidth = MathF.Ceiling(M3Text.Measure("NQ", M3TextStyle.Label).X);
        var hqWidth = MathF.Ceiling(M3Text.Measure("HQ", M3TextStyle.Label).X);
        var useHqWidth = MathF.Ceiling(M3Text.Measure("고품질 사용", M3TextStyle.Label).X);
        var anyCanBeHq = false;
        for (var i = 0; i < _ingredients.Count; i++)
        {
            var ing = _ingredients[i];
            needWidth = MathF.Max(needWidth, MathF.Ceiling(ImGui.CalcTextSize(ing.Total필요ed.ToString()).X));
            nqWidth = MathF.Max(nqWidth, MathF.Ceiling(ImGui.CalcTextSize(ing.AvailableNQ.ToString()).X));
            hqWidth = MathF.Max(hqWidth, MathF.Ceiling(ImGui.CalcTextSize(ing.AvailableHQ.ToString()).X));
            if (ing.CanBeHQ)
            {
                anyCanBeHq = true;
                useHqWidth = MathF.Max(useHqWidth, M3Widgets.NumberFieldWidth(ing.DesiredHQ.ToString(CultureInfo.InvariantCulture), true));
            }
            else
            {
                useHqWidth = MathF.Max(useHqWidth, MathF.Ceiling(ImGui.CalcTextSize("N/A").X));
            }
        }

        if (anyCanBeHq)
        {
            useHqWidth = MathF.Ceiling(Ui.ActiveNumberFieldWidth(ref _active재료HqInputId, useHqWidth, true));
        }
        else if (_active재료HqInputId != 0)
        {
            _active재료HqInputId = 0;
        }

        using var table = ImRaii.Table("##ingredients", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.PadOuterX,
            new Vector2(ImGui.GetContentRegionAvail().X - M3Card.RightInset, 0));
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("재료", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("필요", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("NQ", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("HQ", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("고품질 사용", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        ImGui.TableNextColumn();
        M3Table.Header("재료", center: false);
        ImGui.TableNextColumn();
        M3Table.Header("필요");
        ImGui.TableNextColumn();
        M3Table.Header("NQ", "소지품");
        ImGui.TableNextColumn();
        M3Table.Header("HQ", "소지품");
        ImGui.TableNextColumn();
        M3Table.Header("고품질 사용", "사용할 고품질 재료 수량");

        var rowHeight = M3Widgets.NumberFieldHeight;
        for (var i = 0; i < _ingredients.Count; i++)
        {
            var ing = _ingredients[i];
            using var id = ImRaii.PushId(i);
            ImGui.TableNextColumn();
            Ui.RowText(ing.ItemName, rowHeight);
            ImGui.TableNextColumn();
            Ui.CenteredFixed(ing.Total필요ed.ToString(), needWidth, rowHeight);
            ImGui.TableNextColumn();
            Ui.CenteredFixed(ing.AvailableNQ.ToString(), nqWidth, rowHeight, ing.AvailableNQ == 0 ? M3Text.ColorOf(M3TextStyle.Faint) : null);
            ImGui.TableNextColumn();
            Ui.CenteredFixed(ing.AvailableHQ.ToString(), hqWidth, rowHeight, ing.AvailableHQ == 0 ? M3Text.ColorOf(M3TextStyle.Faint) : M3.Scheme.Info);
            ImGui.TableNextColumn();
            if (ing.CanBeHQ)
            {
                var desiredHQ = ing.DesiredHQ;
                var prevActiveId = ImGuiP.GetActiveID();
                if (M3Widgets.NumberField("##hq", ref desiredHQ, useHqWidth, 1, 0, ing.Total필요ed))
                {
                    ing.DesiredHQ = Math.Clamp(desiredHQ, 0, ing.Total필요ed);
                }

                Ui.TrackActiveInput(ref _active재료HqInputId, prevActiveId);
            }
            else
            {
                Ui.CenteredFixed("N/A", useHqWidth, rowHeight, M3Text.ColorOf(M3TextStyle.Faint));
            }
        }
    }

    private static unsafe bool HasItemInInventory(uint itemId, bool hq)
    {
        try
        {
            var inventoryManager = InventoryManager.Instance();
            return inventoryManager != null
                && inventoryManager->GetInventoryItemCount(itemId, hq, false, false) > 0;
        }
        catch
        {
            return false;
        }
    }

    private static unsafe (int nq, int hq) GetInventoryCountSplit(uint itemId)
    {
        try
        {
            var inventoryManager = InventoryManager.Instance();
            if (inventoryManager == null)
            {
                return (0, 0);
            }

            var nqCount = 0;
            var hqCount = 0;

            var inventories = new InventoryType[]
            {
                InventoryType.Inventory1, InventoryType.Inventory2,
                InventoryType.Inventory3, InventoryType.Inventory4
            };

            foreach (var invType in inventories)
            {
                var container = inventoryManager->GetInventoryContainer(invType);
                if (container == null)
                {
                    continue;
                }

                for (var i = 0; i < container->Size; i++)
                {
                    var item = container->GetInventorySlot(i);
                    if (item == null || item->ItemId == 0)
                    {
                        continue;
                    }

                    if (item->ItemId == itemId)
                    {
                        if ((item->Flags & InventoryItem.ItemFlags.HighQuality) != 0)
                        {
                            hqCount += (int)item->Quantity;
                        }
                        else
                        {
                            nqCount += (int)item->Quantity;
                        }
                    }
                }
            }

            return (nqCount, hqCount);
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Error($"[RecipeCraftSettingsPopup] Error reading inventory: {ex.Message}");
            return (0, 0);
        }
    }
}
