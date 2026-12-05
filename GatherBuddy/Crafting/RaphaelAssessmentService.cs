using GatherBuddy.Vulcan;
using Lumina.Excel.Sheets;
using System.Collections.Generic;

namespace GatherBuddy.Crafting;

public enum RaphaelAssessmentState
{
    NotApplicable,
    Unavailable,
    NotGenerated,
    Generating,
    Failed,
    Ready,
}

public enum RaphaelAssessmentOutcome
{
    None,
    SimulationFailed,
    Incomplete,
    FailedDurability,
    FailedQualityRequirement,
    NoQualityRequired,
    MinimumQualityMet,
    CollectibleTier1,
    CollectibleTier2,
    CollectibleTier3,
    PartialQuality,
    FullQuality,
}

public sealed record RaphaelAssessment(
    RaphaelAssessmentState State,
    RaphaelAssessmentOutcome Outcome,
    string Summary,
    string Details,
    RaphaelSolveRequest? Request = null,
    string? FailureReason = null,
    int Progress = 0,
    int RequiredProgress = 0,
    int Quality = 0,
    int MaxQuality = 0,
    int QualityTarget = 0,
    int StepCount = 0)
{
    public float ProgressPercent => RequiredProgress <= 0 ? 0f : Progress * 100f / RequiredProgress;
    public float QualityPercent => MaxQuality <= 0 ? 0f : Quality * 100f / MaxQuality;
}

public static class RaphaelAssessmentService
{
    public static bool TryAssessRecipe(uint recipeId, RecipeCraftSettings? settings, out RaphaelAssessment assessment)
    {
        if (!TryGetRecipe(recipeId, out var recipe, out assessment))
        {
            return false;
        }

        if (IsQualityAgnostic(recipe))
        {
            assessment = CreateNotApplicableAssessment(recipe.RowId, null);
            return true;
        }

        var item = new CraftingListItem(recipe.RowId, 1)
        {
            IsOriginalRecipe = true,
            CraftSettings = settings?.Clone(),
        };
        var executionContext = CraftingContextResolver.ResolveExecutionContext(item, recipe, null);
        return TryAssessExecutionContext(recipe, executionContext, out assessment);
    }

    public static bool TryAssessListRecipe(uint recipeId, CraftingListDefinition list, RecipeCraftSettings? settings, out RaphaelAssessment assessment)
        => TryAssessListContext(recipeId, list, true, settings, out assessment);

    public static bool TryAssessListPrecraft(uint recipeId, CraftingListDefinition list, RecipeCraftSettings? settings, out RaphaelAssessment assessment)
        => TryAssessListContext(recipeId, list, false, settings, out assessment);

    public static bool TryAssessListQueueItem(uint recipeId, bool isOriginalRecipe, CraftingListDefinition list, out RaphaelAssessment assessment)
        => TryAssessListContext(recipeId, list, isOriginalRecipe, null, out assessment);

    public static bool TryAssessCachedSolution(CachedRaphaelSolution solution, out RaphaelAssessment assessment)
    {
        assessment = CreateUnavailableAssessment(solution.Request.RecipeId, solution.Request, "캐시된 Raphael 해법의 레시피 데이터를 사용할 수 없습니다.");
        if (!TryGetRecipe(solution.Request.RecipeId, out var recipe, out _))
        {
            return false;
        }

        if (!TryBuildCraftState(solution.Request, recipe, out var craft))
        {
            GatherBuddy.Log.Debug($"[RaphaelAssessment] Unable to build craft state for cached solution {solution.Key}");
            return false;
        }

        assessment = Assess(solution.Request, craft, solution);
        return true;
    }

    public static bool TryQueueWarmupForRecipe(uint recipeId, RecipeCraftSettings? settings)
    {
        if (!TryGetRecipe(recipeId, out var recipe, out _))
        {
            return false;
        }

        if (IsQualityAgnostic(recipe))
        {
            return false;
        }

        var item = new CraftingListItem(recipe.RowId, 1)
        {
            IsOriginalRecipe = true,
            CraftSettings = settings?.Clone(),
        };
        var executionContext = CraftingContextResolver.ResolveExecutionContext(item, recipe, null);
        if (!CraftingContextResolver.UsesRaphaelSolver(executionContext))
        {
            return false;
        }

        return TryQueueWarmupForExecutionContext(recipe, executionContext, RaphaelSolvePriority.Urgent);
    }

    public static bool TryQueueWarmupForListRecipe(uint recipeId, CraftingListDefinition list, RecipeCraftSettings? settings)
        => TryQueueWarmupForListContext(recipeId, list, true, settings, RaphaelSolvePriority.Urgent);

    public static int QueueWarmupForAddedListRecipe(uint recipeId, CraftingListDefinition list)
    {
        var queued = 0;
        var originalSettings = list.Recipes.Find(item => item.RecipeId == recipeId)?.CraftSettings;
        if (TryQueueWarmupForListRecipe(recipeId, list, originalSettings))
        {
            queued++;
        }

        var dependentPrecraftRecipeIds = CollectDependentPrecraftRecipeIds(recipeId, list);
        if (dependentPrecraftRecipeIds.Count == 0)
        {
            return queued;
        }

        var plan = list.CreatePlan();
        foreach (var plannedItem in plan.Recipes)
        {
            if (plannedItem.IsOriginalRecipe || !dependentPrecraftRecipeIds.Contains(plannedItem.RecipeId))
            {
                continue;
            }

            if (TryQueueWarmupForPrecraft(plannedItem.RecipeId, list, list.PrecraftCraftSettings.GetValueOrDefault(plannedItem.RecipeId)))
            {
                queued++;
            }
        }

        if (queued > 0)
        {
            GatherBuddy.Log.Debug($"[RaphaelAssessment] Queued {queued} Raphael warmup request(s) for added recipe {recipeId} in list '{list.Name}' including dependent precrafts where needed");
        }

        return queued;
    }

    public static bool TryQueueWarmupForPrecraft(uint recipeId, CraftingListDefinition list, RecipeCraftSettings? settings)
        => TryQueueWarmupForListContext(recipeId, list, false, settings, RaphaelSolvePriority.Urgent);

    public static int QueueWarmupForList(CraftingListDefinition list)
    {
        var queuedRequests = new Dictionary<string, RaphaelSolveRequest>();
        var plan = list.CreatePlan();
        foreach (var plannedItem in plan.Recipes)
        {
            if (!TryGetRecipe(plannedItem.RecipeId, out var recipe, out _))
            {
                continue;
            }

            if (IsQualityAgnostic(recipe))
            {
                continue;
            }

            if (!CraftingContextResolver.TryResolveListExecutionContext(list, plannedItem.RecipeId, plannedItem.IsOriginalRecipe, out var executionContext)
             || !CraftingContextResolver.UsesRaphaelSolver(executionContext))
            {
                continue;
            }

            if (!TryBuildSimulationContext(recipe, executionContext, out var context))
            {
                continue;
            }

            var request = context.RaphaelRequest;
            if (!GatherBuddy.RaphaelSolveCoordinator.IsKnown(request))
            {
                queuedRequests.TryAdd(request.GetKey(), request);
            }
        }

        if (queuedRequests.Count == 0)
        {
            return 0;
        }

        GatherBuddy.Log.Debug($"[RaphaelAssessment] Queueing {queuedRequests.Count} background Raphael warmup request(s) for list '{list.Name}'");
        GatherBuddy.RaphaelSolveCoordinator.EnqueueSolvesFromRequests(queuedRequests.Values, RaphaelSolvePriority.Background);
        return queuedRequests.Count;
    }

    private static bool TryAssessListContext(
        uint recipeId,
        CraftingListDefinition list,
        bool isOriginalRecipe,
        RecipeCraftSettings? settings,
        out RaphaelAssessment assessment)
    {
        if (!TryGetRecipe(recipeId, out var recipe, out assessment))
        {
            return false;
        }

        if (IsQualityAgnostic(recipe))
        {
            assessment = CreateNotApplicableAssessment(recipe.RowId, null);
            return true;
        }

        CraftingExecutionContext executionContext;
        var hasExecutionContext = settings == null
            ? CraftingContextResolver.TryResolveListExecutionContext(list, recipeId, isOriginalRecipe, out executionContext)
            : CraftingContextResolver.TryResolveListExecutionContext(list, recipeId, isOriginalRecipe, settings, out executionContext);
        if (!hasExecutionContext)
        {
            assessment = CreateUnavailableAssessment(recipeId, null, "목록의 제작 설정을 확인할 수 없습니다.");
            return false;
        }

        return TryAssessExecutionContext(recipe, executionContext, out assessment);
    }

    private static bool TryAssessExecutionContext(
        Recipe recipe,
        CraftingExecutionContext executionContext,
        out RaphaelAssessment assessment)
    {
        if (!TryBuildSimulationContext(recipe, executionContext, out var context))
        {
            assessment = CreateUnavailableAssessment(recipe.RowId, null, "이 레시피에 사용할 현재 능력치 또는 장비 세트 능력치가 없습니다.");
            return false;
        }

        assessment = Assess(context.RaphaelRequest, context.SimulationState);
        return true;
    }

    private static HashSet<uint> CollectDependentPrecraftRecipeIds(uint recipeId, CraftingListDefinition list)
    {
        var recipeIds = new HashSet<uint>();
        var visitedRecipeIds = new HashSet<uint>();
        CollectDependentPrecraftRecipeIds(recipeId, list, recipeIds, visitedRecipeIds);
        return recipeIds;
    }

    private static void CollectDependentPrecraftRecipeIds(uint recipeId, CraftingListDefinition list, HashSet<uint> recipeIds, HashSet<uint> visitedRecipeIds)
    {
        if (!visitedRecipeIds.Add(recipeId))
        {
            return;
        }

        var recipe = RecipeManager.GetRecipe(recipeId);
        if (!recipe.HasValue)
        {
            GatherBuddy.Log.Debug($"[RaphaelAssessment] Unable to resolve recipe {recipeId} while collecting dependent precraft warmups");
            return;
        }

        foreach (var (itemId, _) in RecipeManager.GetIngredients(recipe.Value))
        {
            var subRecipe = ResolveSubRecipe(itemId, list);
            if (!subRecipe.HasValue)
            {
                continue;
            }

            recipeIds.Add(subRecipe.Value.RowId);
            CollectDependentPrecraftRecipeIds(subRecipe.Value.RowId, list, recipeIds, visitedRecipeIds);
        }
    }

    private static Recipe? ResolveSubRecipe(uint itemId, CraftingListDefinition list)
    {
        if (list.PrecraftRecipeOverrides.TryGetValue(itemId, out var overrideRecipeId))
        {
            var overrideRecipe = RecipeManager.GetRecipe(overrideRecipeId);
            if (overrideRecipe.HasValue)
            {
                return overrideRecipe;
            }
        }

        return RecipeManager.GetRecipeForItem(itemId);
    }

    private static bool TryQueueWarmupForListContext(
        uint recipeId,
        CraftingListDefinition list,
        bool isOriginalRecipe,
        RecipeCraftSettings? settings,
        RaphaelSolvePriority priority)
    {
        if (!TryGetRecipe(recipeId, out var recipe, out _))
        {
            return false;
        }

        if (IsQualityAgnostic(recipe))
        {
            return false;
        }

        if (!CraftingContextResolver.TryResolveListExecutionContext(list, recipeId, isOriginalRecipe, settings, out var executionContext)
         || !CraftingContextResolver.UsesRaphaelSolver(executionContext))
        {
            return false;
        }

        return TryQueueWarmupForExecutionContext(recipe, executionContext, priority);
    }

    private static bool TryQueueWarmupForExecutionContext(
        Recipe recipe,
        CraftingExecutionContext executionContext,
        RaphaelSolvePriority priority)
    {
        if (!TryBuildSimulationContext(recipe, executionContext, out var context))
        {
            GatherBuddy.Log.Debug($"[RaphaelAssessment] Unable to queue Raphael warmup for recipe {recipe.RowId}: no usable stats");
            return false;
        }

        var request = context.RaphaelRequest;
        var queued = GatherBuddy.RaphaelSolveCoordinator.EnqueueOrPromoteRequest(request, priority);
        if (queued)
        {
            GatherBuddy.Log.Debug($"[RaphaelAssessment] Queueing Raphael warmup for recipe {recipe.RowId} with key {request.GetKey()} at {priority} priority");
        }

        return queued;
    }

    private static bool TryBuildSimulationContext(
        Recipe recipe,
        CraftingExecutionContext executionContext,
        out CraftingSimulationContext context)
    {
        if (!CraftingContextResolver.TryBuildSimulationContext(
                recipe,
                executionContext,
                CraftingStatsSource.AlwaysGearsetStats,
                CraftingSimulationIntent.ValidatorPreview,
                out context))
        {
            GatherBuddy.Log.Debug($"[RaphaelAssessment] Failed to build simulation context for recipe {recipe.RowId}");
            return false;
        }

        return true;
    }

    private static RaphaelAssessment Assess(RaphaelSolveRequest request, CraftState craft, CachedRaphaelSolution? cachedSolution = null)
    {
        if (cachedSolution == null)
        {
            if (GatherBuddy.RaphaelSolveCoordinator.TryGetSolution(request, out var resolved) && resolved != null)
            {
                cachedSolution = resolved;
            }
        }

        if (cachedSolution != null && !cachedSolution.IsFailed && cachedSolution.ActionIds.Count > 0)
        {
            return AssessReadySolution(request, craft, cachedSolution);
        }

        if (GatherBuddy.RaphaelSolveCoordinator.HasFailedSolution(request, out var failureReason))
        {
            return new RaphaelAssessment(
                RaphaelAssessmentState.Failed,
                RaphaelAssessmentOutcome.None,
                "Raphael 검증에 실패했습니다.",
                string.IsNullOrWhiteSpace(failureReason) ? "Raphael이 이 설정에 대한 해법을 생성하지 못했습니다." : failureReason!,
                request,
                failureReason);
        }

        if (GatherBuddy.RaphaelSolveCoordinator.IsKnown(request))
        {
            return new RaphaelAssessment(
                RaphaelAssessmentState.Generating,
                RaphaelAssessmentOutcome.None,
                "Raphael 검증 진행 중...",
                "현재 레시피, 능력치 및 품질 설정에 대한 해법 생성 요청이 진행 중입니다.",
                request);
        }

        return new RaphaelAssessment(
            RaphaelAssessmentState.NotGenerated,
            RaphaelAssessmentOutcome.None,
            "아직 Raphael 검증 결과가 없습니다.",
            "이 레시피 설정을 검증하려면 설정을 저장하거나 Raphael 검증을 대기열에 추가하세요.",
            request);
    }

    private static RaphaelAssessment AssessReadySolution(RaphaelSolveRequest request, CraftState craft, CachedRaphaelSolution solution)
    {
        var solver = new RaphaelMacroSolver(solution, craft);
        var finalStep = SolverUtils.SimulateSolverExecution(solver, craft, craft.InitialQuality);
        if (finalStep == null)
        {
            return new RaphaelAssessment(
                RaphaelAssessmentState.Ready,
                RaphaelAssessmentOutcome.SimulationFailed,
                "Raphael이 해법을 생성했지만 시뮬레이션으로 검증하지 못했습니다.",
                $"{solution.ActionIds.Count}단계 해법을 생성했지만 시뮬레이터가 제작 완료를 확인하지 못했습니다.",
                request,
                StepCount: solution.ActionIds.Count);
        }

        var outcome = ClassifyOutcome(craft, finalStep);
        var qualityTarget = ResolveQualityTarget(craft, outcome);
        var progressPercent = craft.CraftProgress <= 0 ? 0f : finalStep.Progress * 100f / craft.CraftProgress;
        var qualityPercent = craft.CraftQualityMax <= 0 ? 0f : finalStep.Quality * 100f / craft.CraftQualityMax;
        var hqChance = Calculations.GetHQChance(qualityPercent);
        var summary = BuildReadySummary(outcome, hqChance);
        var details = outcome == RaphaelAssessmentOutcome.PartialQuality
            ? $"진행도 {finalStep.Progress}/{craft.CraftProgress} ({progressPercent:F0}%), 품질 {finalStep.Quality}/{craft.CraftQualityMax}, HQ 확률 {hqChance}%, 단계 {solution.ActionIds.Count}."
            : $"진행도 {finalStep.Progress}/{craft.CraftProgress} ({progressPercent:F0}%), 품질 {finalStep.Quality}/{craft.CraftQualityMax} ({qualityPercent:F0}%), 단계 {solution.ActionIds.Count}.";

        return new RaphaelAssessment(
            RaphaelAssessmentState.Ready,
            outcome,
            summary,
            details,
            request,
            Progress: finalStep.Progress,
            RequiredProgress: craft.CraftProgress,
            Quality: finalStep.Quality,
            MaxQuality: craft.CraftQualityMax,
            QualityTarget: qualityTarget,
            StepCount: solution.ActionIds.Count);
    }

    private static RaphaelAssessmentOutcome ClassifyOutcome(CraftState craft, StepState step)
    {
        if (step.Progress < craft.CraftProgress)
        {
            return step.Durability > 0 ? RaphaelAssessmentOutcome.Incomplete : RaphaelAssessmentOutcome.FailedDurability;
        }

        if (craft.CraftCollectible || craft.CraftExpert)
        {
            if ((craft.IshgardExpert || craft.IsCosmic) && step.Quality >= craft.CraftQualityMax)
            {
                return RaphaelAssessmentOutcome.FullQuality;
            }

            if (step.Quality >= craft.CraftQualityMin3 && craft.CraftQualityMin3 > 0)
            {
                return RaphaelAssessmentOutcome.CollectibleTier3;
            }

            if (step.Quality >= craft.CraftQualityMin2 && craft.CraftQualityMin2 > 0 && craft.CraftQualityMin2 != craft.CraftQualityMin1)
            {
                return RaphaelAssessmentOutcome.CollectibleTier2;
            }

            if (step.Quality >= craft.CraftQualityMin1 && craft.CraftQualityMin1 > 0)
            {
                return RaphaelAssessmentOutcome.CollectibleTier1;
            }

            return RaphaelAssessmentOutcome.FailedQualityRequirement;
        }

        if (craft.CraftHQ)
        {
            return step.Quality >= craft.CraftQualityMax ? RaphaelAssessmentOutcome.FullQuality : RaphaelAssessmentOutcome.PartialQuality;
        }

        if (craft.CraftQualityMin1 > 0)
        {
            return step.Quality >= craft.CraftQualityMin1 ? RaphaelAssessmentOutcome.MinimumQualityMet : RaphaelAssessmentOutcome.FailedQualityRequirement;
        }

        return RaphaelAssessmentOutcome.NoQualityRequired;
    }

    private static int ResolveQualityTarget(CraftState craft, RaphaelAssessmentOutcome outcome)
        => outcome switch
        {
            RaphaelAssessmentOutcome.FullQuality => craft.CraftQualityMax,
            RaphaelAssessmentOutcome.CollectibleTier3 => craft.CraftQualityMin3,
            RaphaelAssessmentOutcome.CollectibleTier2 => craft.CraftQualityMin2,
            RaphaelAssessmentOutcome.CollectibleTier1 => craft.CraftQualityMin1,
            RaphaelAssessmentOutcome.MinimumQualityMet => craft.CraftQualityMin1,
            _ => 0,
        };

    private static string BuildReadySummary(RaphaelAssessmentOutcome outcome, int hqChance)
        => outcome switch
        {
            RaphaelAssessmentOutcome.FullQuality => "검증 완료 — 품질과 진행도를 모두 최대로 달성합니다.",
            RaphaelAssessmentOutcome.CollectibleTier3 => "검증 완료 — 소장품 가치 3단계를 달성합니다.",
            RaphaelAssessmentOutcome.CollectibleTier2 => "검증 완료 — 소장품 가치 2단계를 달성합니다.",
            RaphaelAssessmentOutcome.CollectibleTier1 => "검증 완료 — 소장품 가치 1단계를 달성합니다.",
            RaphaelAssessmentOutcome.MinimumQualityMet => "검증 완료 — 요구 품질을 충족합니다.",
            RaphaelAssessmentOutcome.NoQualityRequired => "검증 완료 — 제작 진행도를 완료합니다. 별도의 품질 목표는 없습니다.",
            RaphaelAssessmentOutcome.PartialQuality => $"검증 완료 — 진행도를 완료하며 HQ 확률은 {hqChance}%입니다.",
            RaphaelAssessmentOutcome.FailedDurability => "Raphael이 해법을 생성했지만 내구도 부족으로 시뮬레이션에 실패했습니다.",
            RaphaelAssessmentOutcome.FailedQualityRequirement => "Raphael이 해법을 생성했지만 시뮬레이션에서 품질 목표를 달성하지 못했습니다.",
            RaphaelAssessmentOutcome.Incomplete => "Raphael이 해법을 생성했지만 시뮬레이션에서 제작을 완료하지 못했습니다.",
            _ => "Raphael 검증을 완료했습니다.",
        };

    private static bool TryGetRecipe(uint recipeId, out Recipe recipe, out RaphaelAssessment assessment)
    {
        assessment = CreateUnavailableAssessment(recipeId, null, "레시피 데이터를 확인할 수 없습니다.");
        var resolved = RecipeManager.GetRecipe(recipeId);
        if (!resolved.HasValue)
        {
            GatherBuddy.Log.Debug($"[RaphaelAssessment] Recipe {recipeId} could not be resolved");
            recipe = default;
            return false;
        }

        recipe = resolved.Value;
        return true;
    }

    private static bool TryBuildCraftState(RaphaelSolveRequest request, Recipe recipe, out CraftState craft)
    {
        var stats = new GameStateBuilder.PlayerStats(
            request.Craftsmanship,
            request.Control,
            request.CP,
            request.Level,
            request.Manipulation,
            request.Specialist,
            false);

        craft = GameStateBuilder.BuildCraftState(CraftingStateBuilder.BuildRecipeInfo(recipe), stats);
        craft.InitialQuality = request.InitialQuality;
        return true;
    }

    private static bool IsQualityAgnostic(Recipe recipe)
        => !recipe.CanHq && !recipe.IsExpert && !recipe.ItemResult.Value.AlwaysCollectable && recipe.RequiredQuality == 0;

    private static RaphaelAssessment CreateNotApplicableAssessment(uint recipeId, RaphaelSolveRequest? request)
        => new(
            RaphaelAssessmentState.NotApplicable,
            RaphaelAssessmentOutcome.None,
            "이 레시피에는 Raphael 검증이 필요하지 않습니다.",
            "이 레시피에는 검증할 품질 기준점이 없습니다.",
            request ?? new RaphaelSolveRequest(recipeId, 0, 0, 0, 0, false, false, 0));

    private static RaphaelAssessment CreateUnavailableAssessment(uint recipeId, RaphaelSolveRequest? request, string details)
        => new(
            RaphaelAssessmentState.Unavailable,
            RaphaelAssessmentOutcome.None,
            "Raphael 검증을 사용할 수 없습니다.",
            details,
            request ?? new RaphaelSolveRequest(recipeId, 0, 0, 0, 0, false, false, 0));
}
