using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using 채집Buddy.제작ing;
using 채집Buddy.Vulcan.상인s;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace 채집Buddy.Gui;

public class 제작ingTreeWindow : M3PanelWindow
{
    public const string WindowId = "제작 트리###제작ingTree";
    private const int MaxRecursionDepth = 24;
    private const int Max상인sShown = 6;

    private static readonly Vector2 DefaultSize = new(600f, 620f);

    private static readonly WindowSizeConstraints DefaultConstraints = new()
    {
        MinimumSize = new Vector2(400f, 280f),
        MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
    };

    private static readonly M3WindowAction[] TreeWindowActions =
    [
        new("##tree_materials", FontAwesomeIcon.Boxes, "이 목록의 재료 표시"),
        new("##tree_vulcan", FontAwesomeIcon.Hammer, "Vulcan 제작 목록 열기"),
    ];

    private static readonly Vector4 HueRoot = new(0.95f, 0.85f, 0.45f, 1f);
    private static readonly Vector4 HueSub제작 = new(0.45f, 0.90f, 0.95f, 1f);
    private static readonly Vector4 Hue채집 = new(0.55f, 1.00f, 0.55f, 1f);
    private static readonly Vector4 Hue낚시 = new(0.55f, 0.85f, 1.00f, 1f);
    private static readonly Vector4 Hue상인 = new(1.00f, 0.85f, 0.30f, 1f);
    private static readonly Vector4 Hue화폐 = new(0.85f, 0.55f, 1.00f, 1f);
    private static readonly Vector4 Hue드롭 = new(1.00f, 0.55f, 0.55f, 1f);

    private static readonly string[] TagLabels = ["최종 아이템", "제작", "채집", "낚시", "상인", "화폐", "화폐", "드롭", "기타"];

    private static float IndentPerLevel
        => VulcanUiScaling.Scaled(22f);

    private static float IconColumnPadding
        => VulcanUiScaling.Scaled(12f);

    private static float IconOverflowGap
        => VulcanUiScaling.Scaled(6f);

    private 제작ingListEditor? _editor;
    private string? _windowNameListName;

    private List<TreeNode> _cachedTree = [];
    private long _cachedVersion = -1;
    private 제작ingListEditor? _cachedEditor;
    private bool _cachedMob드롭InfoInitialized;
    private string _cachedSummary = string.Empty;

    private readonly List<bool> _ancestorHasMoreSiblings = [];
    private float _originX;
    private float _visibleWidth;
    private float _rowHeight;
    private float _iconSize;
    private float _gap;
    private Vector2 _tagSize;
    private float _iconColumnScreenX;
    private Vector2 _itemSpacing;

    public 제작ingTreeWindow()
        : base(WindowId, "제작ing Tree", DefaultSize, DefaultConstraints)
    {
        BlocksGameInput = false;
    }

    public void SetEditor(제작ingListEditor? editor)
    {
        if (!ReferenceEquals(_editor, editor))
        {
            InvalidateTree();
        }

        _editor = editor;
    }

    protected override bool BodyScrolls
        => false;

    protected override M3WindowAction[] WindowActions
        => TreeWindowActions;

    protected override void OnWindowAction(int index)
    {
        switch (index)
        {
            case 0:
                {
                    var materials = 채집Buddy.제작ingMaterialsWindow;
                    if (materials != null)
                    {
                        materials.SetEditor(_editor);
                        materials.OpenAndRestore();
                    }

                    break;
                }
            case 1:
                채집Buddy.VulcanWindow?.OpenTo제작ingLists();
                break;
        }
    }

    protected override (string Text, Vector4? Color) Status
    {
        get
        {
            if (_editor == null)
            {
                return ("열린 목록이 없습니다", null);
            }

            return _cachedSummary.Length == 0
                ? (_editor.ListName, null)
                : ($"{_editor.ListName} · {_cachedSummary}", null);
        }
    }

    protected override void PreDrawFold()
    {
        var listName = _editor?.ListName;
        if (listName == _windowNameListName)
        {
            return;
        }

        _windowNameListName = listName;
        WindowName = listName == null ? WindowId : $"제작ing Tree — {listName}###제작ingTree";
    }

    protected override void DrawContents()
    {
        if (_editor == null)
        {
            if (M3Widgets.EmptyState("##tree_no_list", "열린 목록이 없습니다", "Vulcan에서 제작 목록을 열면 레시피의 재료 구성을 확인할 수 있습니다.",
                    FontAwesomeIcon.Sitemap, "Vulcan 열기"))
            {
                채집Buddy.VulcanWindow?.OpenTo제작ingLists();
            }

            return;
        }

        Mob드롭InfoCache.EnsureInitializeStarted();

        if (ShouldRebuild())
        {
            RebuildTree();
        }

        if (_cachedTree.Count == 0)
        {
            M3Widgets.EmptyState("##tree_empty", "표시할 내용이 없습니다", "목록이 비어 있거나 레시피 정보를 확인할 수 없습니다.",
                FontAwesomeIcon.Sitemap);
            return;
        }

        DrawToolbar();
        DrawTree();
    }

    private void DrawToolbar()
    {
        const string expandLabel = "모두 펼치기";
        const string collapseLabel = "모두 접기";
        var flow = new M3Flow();
        flow.Next(M3Widgets.ChipWidth(expandLabel, FontAwesomeIcon.AngleDoubleDown));
        if (M3Widgets.Chip("##tree_expand", expandLabel, false, FontAwesomeIcon.AngleDoubleDown, "모든 재료 표시"))
        {
            SetExpandedAll(true);
        }

        flow.Next(M3Widgets.ChipWidth(collapseLabel, FontAwesomeIcon.AngleDoubleUp));
        if (M3Widgets.Chip("##tree_collapse", collapseLabel, false, FontAwesomeIcon.AngleDoubleUp, "최종 아이템만 표시"))
        {
            SetExpandedAll(false);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
    }

    private void DrawTree()
    {
        using var body = ImRaii.Child("##craftingTreeBody", Vector2.Zero, false, ImGuiWindowFlags.HorizontalScrollbar);
        if (!body)
        {
            return;
        }

        _itemSpacing = ImGui.GetStyle().ItemSpacing;
        using var spacing = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, _itemSpacing with { Y = 0f });
        var scale = M3.Scale;
        var lineHeight = ImGui.GetTextLineHeight();
        _rowHeight = M3.FitText(28f, 3f);
        _iconSize = MathF.Min(_rowHeight - 4f * scale, lineHeight + 2f * scale);
        _gap = 6f * scale;
        _tagSize = Vector2.Zero;
        foreach (var label in TagLabels)
        {
            _tagSize = Vector2.Max(_tagSize, M3Badge.Size(label));
        }

        _originX = ImGui.GetCursorScreenPos().X;
        _visibleWidth = ImGui.GetContentRegionAvail().X;
        _iconColumnScreenX = _originX + ComputeMaxLabelEnd() + IconColumnPadding;
        _ancestorHasMoreSiblings.Clear();
        for (var i = 0; i < _cachedTree.Count; i++)
        {
            DrawTreeNode(_cachedTree[i], 0, i == _cachedTree.Count - 1);
        }
    }

    private float LabelOffset
        => IndentPerLevel + _iconSize + _gap + _tagSize.X + _gap;

    private static float LabelWidth(TreeNode node)
        => ImGui.CalcTextSize(node.ItemName).X + (node.QuantityText.Length > 0 ? ImGui.CalcTextSize(node.QuantityText).X : 0f);

    private float ComputeMaxLabelEnd()
    {
        var max = 0f;
        foreach (var root in _cachedTree)
        {
            WalkForMaxLabelEnd(root, 0, ref max);
        }

        return max;
    }

    private void WalkForMaxLabelEnd(TreeNode node, int depth, ref float max)
    {
        max = MathF.Max(max, depth * IndentPerLevel + LabelOffset + LabelWidth(node));
        if (!node.Expanded)
        {
            return;
        }

        foreach (var child in node.Children)
        {
            WalkForMaxLabelEnd(child, depth + 1, ref max);
        }
    }

    private void SetExpandedAll(bool expanded)
    {
        foreach (var root in _cachedTree)
        {
            SetExpandedRecursive(root, expanded);
        }
    }

    private static void SetExpandedRecursive(TreeNode node, bool expanded)
    {
        node.Expanded = expanded;
        foreach (var child in node.Children)
        {
            SetExpandedRecursive(child, expanded);
        }
    }

    private static int Sum제작s(IEnumerable<TreeNode> nodes)
    {
        var total = 0;
        foreach (var node in nodes)
        {
            if (node.Is제작 && !node.IsRoot)
            {
                total++;
            }

            total += Sum제작s(node.Children);
        }
        return total;
    }

    private static int SumLeaves(IEnumerable<TreeNode> nodes, params MaterialSource[] sources)
    {
        var total = 0;
        foreach (var node in nodes)
        {
            if (!node.Is제작 && node.MaterialSource is { } src && Array.IndexOf(sources, src) >= 0)
            {
                total++;
            }

            total += SumLeaves(node.Children, sources);
        }
        return total;
    }

    private static string BuildSummary(List<TreeNode> tree)
    {
        var crafts = Sum제작s(tree);
        var gather = SumLeaves(tree, MaterialSource.채집able, MaterialSource.낚시);
        var vendor = SumLeaves(tree, MaterialSource.Gil상인, MaterialSource.Special화폐, MaterialSource.화폐);
        return $"{tree.Count} final · {crafts} {(crafts == 1 ? "sub-craft" : "sub-crafts")} · {gather} gather · {vendor} vendor/scrip";
    }

    private void DrawTreeNode(TreeNode node, int depth, bool isLast)
    {
        var s = M3.Scheme;
        var scale = M3.Scale;
        var indent = IndentPerLevel;
        var drawList = ImGui.GetWindowDrawList();
        var connector = M3.U32(s.OutlineVariant, 0.9f);
        var thickness = MathF.Max(1f, 1.25f * scale);
        var hasChildren = node.Children.Count > 0;

        var rowTop = ImGui.GetCursorScreenPos().Y;
        var rowBottom = rowTop + _rowHeight;
        var rowCenter = rowTop + _rowHeight * 0.5f;
        var x0 = _originX + depth * indent;
        var slotCenterX = x0 + indent * 0.5f;

        for (var d = 0; d < depth; d++)
        {
            if (d < _ancestorHasMoreSiblings.Count && _ancestorHasMoreSiblings[d])
            {
                var x = _originX + d * indent + indent * 0.5f;
                drawList.AddLine(new Vector2(x, rowTop), new Vector2(x, rowBottom), connector, thickness);
            }
        }

        if (depth > 0)
        {
            var parentX = slotCenterX - indent;
            var elbowEnd = slotCenterX - (hasChildren ? 6f : 4f) * scale;
            drawList.AddLine(new Vector2(parentX, rowTop), new Vector2(parentX, rowCenter), connector, thickness);
            drawList.AddLine(new Vector2(parentX, rowCenter), new Vector2(elbowEnd, rowCenter), connector, thickness);
            if (!isLast)
            {
                drawList.AddLine(new Vector2(parentX, rowCenter), new Vector2(parentX, rowBottom), connector, thickness);
            }
        }

        if (hasChildren && node.Expanded)
        {
            drawList.AddLine(new Vector2(slotCenterX, rowCenter + 6f * scale), new Vector2(slotCenterX, rowBottom), connector, thickness);
        }

        var labelWidth = LabelWidth(node);
        var rowWidth = MathF.Max(_visibleWidth - depth * indent, LabelOffset + labelWidth + 8f * scale);
        var (tag, tone) = NodeTag(node);
        var accessoryIcons = 제작ingRowIcons.GetMaterialIcons(node.ItemId, node.Is제작);

        using (ImRaii.PushId(node.NodeId))
        {
            ImGui.SetCursorScreenPos(new Vector2(x0, rowTop));
            ImGui.BeginGroup();

            var clicked = ImGui.InvisibleButton("##row", new Vector2(rowWidth, _rowHeight));
            ImGui.SetItemAllowOverlap();
            var hovered = ImGui.IsItemHovered();
            var held = ImGui.IsItemActive();
            if (clicked && hasChildren)
            {
                node.Expanded = !node.Expanded;
            }

            if (hovered || held)
            {
                drawList.AddRectFilled(new Vector2(x0, rowTop), new Vector2(x0 + rowWidth, rowBottom),
                    M3.U32(s.OnSurface, held && hasChildren ? M3.StatePressed : M3.StateHover), M3.ShapeSmall);
                if (hasChildren)
                {
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                }
            }

            if (hasChildren)
            {
                M3Draw.Chevron(drawList, new Vector2(slotCenterX, rowCenter), node.Expanded ? 1f : 0f,
                    M3.Alpha(s.OnSurfaceVariant, hovered ? 1f : 0.85f), indent * 0.8f * 0.22f);
            }
            else
            {
                drawList.AddCircleFilled(new Vector2(slotCenterX, rowCenter), MathF.Max(1.5f, 2.5f * scale), connector, 12);
            }

            var x = x0 + indent;
            var icon = M3ActionIcon.GameIcon(node.IconId);
            if (icon != null)
            {
                M3Draw.Texture(drawList, icon, new Vector2(x, rowTop + (_rowHeight - _iconSize) * 0.5f), _iconSize);
            }

            x += _iconSize + _gap;
            M3Badge.Paint(drawList, new Vector2(x, rowTop + (_rowHeight - _tagSize.Y) * 0.5f), tag, tone);
            x += _tagSize.X + _gap;

            var textY = rowTop + (_rowHeight - ImGui.GetTextLineHeight()) * 0.5f;
            drawList.AddText(new Vector2(x, textY), M3.U32(s.OnSurface), node.ItemName);
            if (node.QuantityText.Length > 0)
            {
                drawList.AddText(new Vector2(x + ImGui.CalcTextSize(node.ItemName).X, textY), M3.U32(s.OnSurfaceVariant), node.QuantityText);
            }

            var labelEnd = x + labelWidth;
            if (accessoryIcons.Count > 0)
            {
                var accessorySize = MathF.Min(_iconSize, VulcanUiScaling.Scaled(16f));
                ImGui.SetCursorScreenPos(new Vector2(MathF.Max(_iconColumnScreenX, labelEnd + IconOverflowGap),
                    rowTop + (_rowHeight - accessorySize) * 0.5f));
                제작ingRowIcons.DrawIconsRightAligned(accessoryIcons, accessorySize);
            }

            ImGui.EndGroup();

            var mouseX = ImGui.GetMousePos().X;
            if (hovered && mouseX >= x0 + indent && mouseX <= labelEnd + _gap)
            {
                using var tooltipSpacing = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, _itemSpacing);
                DrawNodeTooltip(node, tone);
            }
        }

        if (!node.Expanded || !hasChildren)
        {
            return;
        }

        if (_ancestorHasMoreSiblings.Count <= depth)
        {
            _ancestorHasMoreSiblings.Add(false);
        }

        for (var i = 0; i < node.Children.Count; i++)
        {
            _ancestorHasMoreSiblings[depth] = i < node.Children.Count - 1;
            DrawTreeNode(node.Children[i], depth + 1, i == node.Children.Count - 1);
        }
        if (_ancestorHasMoreSiblings.Count > depth)
        {
            _ancestorHasMoreSiblings.RemoveAt(_ancestorHasMoreSiblings.Count - 1);
        }
    }

    private static Vector4 Tone(Vector4 hue)
        => M3.CustomColor(hue).Color;

    private static (string Label, Vector4 Tone) NodeTag(TreeNode node)
    {
        if (node.IsRoot)
        {
            return ("최종 아이템", Tone(HueRoot));
        }

        if (node.Is제작)
        {
            return ("제작", Tone(HueSub제작));
        }

        return node.MaterialSource switch
        {
            MaterialSource.채집able => ("채집", Tone(Hue채집)),
            MaterialSource.낚시 => ("낚시", Tone(Hue낚시)),
            MaterialSource.Gil상인 => ("상인", Tone(Hue상인)),
            MaterialSource.Special화폐 => ("화폐", Tone(Hue화폐)),
            MaterialSource.화폐 => ("화폐", Tone(Hue화폐)),
            MaterialSource.드롭 => ("드롭", Tone(Hue드롭)),
            _ => ("기타", M3.Scheme.OnSurfaceVariant),
        };
    }

    private static void DrawNodeTooltip(TreeNode node, Vector4 tone)
    {
        ImGui.BeginTooltip();
        using (ImRaii.PushFont(M3.TitleMedium))
        {
            ImGui.TextUnformatted(node.ItemName);
        }

        M3Text.Draw($"필요 수량: {node.Quantity:N0}", M3TextStyle.Muted);
        if (node.Is제작 && node.RecipeYield > 1 && node.제작Count > 0)
        {
            M3Text.Draw($"제작s: {node.제작Count:N0} (yields {node.RecipeYield} each)", M3TextStyle.Muted);
        }

        if (node.Is제작 && node.제작erClassName is { Length: > 0 })
        {
            TextColored($"제작er: {node.제작erClassName}", tone);
        }

        if (node.채집Territory is { Length: > 0 })
        {
            TextColored($"Best location: {node.채집Territory}", tone);
        }

        if (node.상인Options is { Count: > 0 })
        {
            ImGui.Dummy(new Vector2(0f, 2f * M3.Scale));
            TextColored("상인s", tone);
            var shown = Math.Min(node.상인Options.Count, Max상인sShown);
            for (var i = 0; i < shown; ++i)
            {
                var option = node.상인Options[i];
                M3Text.Bullet($"{option.NpcName}: {option.Cost:N0} {option.화폐Name}", wrap: false, dot: tone);
            }

            if (node.상인Options.Count > Max상인sShown)
            {
                M3Text.Draw($"and {node.상인Options.Count - Max상인sShown} more", M3TextStyle.Faint);
            }
        }

        ImGui.EndTooltip();
    }

    private static void TextColored(string text, Vector4 color)
    {
        using var textColor = ImRaii.PushColor(ImGuiCol.Text, color);
        ImGui.TextUnformatted(text);
    }

    private bool ShouldRebuild()
    {
        if (_editor == null)
        {
            return false;
        }

        if (!ReferenceEquals(_cachedEditor, _editor))
        {
            return true;
        }

        if (_cachedVersion != _editor.MaterialCacheVersion)
        {
            return true;
        }

        return _cachedMob드롭InfoInitialized != Mob드롭InfoCache.IsInitialized;
    }

    private void InvalidateTree()
    {
        _cachedTree = [];
        _cachedVersion = -1;
        _cachedEditor = null;
        _cachedMob드롭InfoInitialized = false;
        _cachedSummary = string.Empty;
    }

    private void RebuildTree()
    {
        _cachedTree = [];
        if (_editor == null)
        {
            return;
        }

        try
        {
            var list = _editor.PlanningList;
            var plan = list.CreatePlan();

            var itemSheet = Dalamud.GameData.GetExcelSheet<Item>();
            if (itemSheet == null)
            {
                return;
            }

            var nextId = 0;
            foreach (var original in plan.OriginalRecipes)
            {
                if (original.Quantity <= 0)
                {
                    continue;
                }

                var recipe = RecipeManager.GetRecipe(original.RecipeId);
                if (!recipe.HasValue)
                {
                    continue;
                }

                var resultItemId = recipe.Value.ItemResult.RowId;
                if (!itemSheet.TryGetRow(resultItemId, out var resultItem))
                {
                    continue;
                }

                var craftCount = original.Quantity;
                var totalItems = craftCount * (int)recipe.Value.AmountResult;

                var rootNode = new TreeNode
                {
                    NodeId = nextId++,
                    ItemId = resultItemId,
                    IconId = resultItem.Icon,
                    ItemName = resultItem.Name.ExtractText(),
                    Quantity = totalItems,
                    QuantityText = FormatQuantity(totalItems),
                    제작Count = craftCount,
                    RecipeYield = (int)recipe.Value.AmountResult,
                    Is제작 = true,
                    IsRoot = true,
                    Expanded = true,
                    제작erClassName = Resolve제작erName(recipe.Value),
                };
                BuildChildren(rootNode, recipe.Value, craftCount, list, itemSheet, ref nextId, depth: 0);
                _cachedTree.Add(rootNode);
            }
        }
        catch (Exception ex)
        {
            채집Buddy.Log.Error($"[제작ingTreeWindow] Failed to rebuild tree for list '{_editor?.ListName}': {ex.Message}");
            _cachedTree = [];
        }

        _cachedEditor = _editor;
        _cachedVersion = _editor?.MaterialCacheVersion ?? -1;
        _cachedMob드롭InfoInitialized = Mob드롭InfoCache.IsInitialized;
        _cachedSummary = _cachedTree.Count > 0 ? BuildSummary(_cachedTree) : string.Empty;
    }

    private static string FormatQuantity(int quantity)
        => quantity > 0 ? $" × {quantity}" : string.Empty;

    private static void BuildChildren(
        TreeNode parent,
        Recipe recipe,
        int craftCount,
        제작ingListDefinition list,
        ExcelSheet<Item> itemSheet,
        ref int nextId,
        int depth)
    {
        if (depth >= MaxRecursionDepth)
        {
            return;
        }

        foreach (var (ingredientItemId, ingredientPer제작) in RecipeManager.GetIngredients(recipe))
        {
            if (!itemSheet.TryGetRow(ingredientItemId, out var ingItem))
            {
                continue;
            }

            var totalNeeded = ingredientPer제작 * craftCount;
            var subRecipe = ResolveSubRecipe(list, ingredientItemId);
            if (subRecipe.HasValue)
            {
                var subRecipeYield = (int)subRecipe.Value.AmountResult;
                var sub제작Count = subRecipeYield > 0
                    ? (int)Math.Ceiling((double)totalNeeded / subRecipeYield)
                    : totalNeeded;
                var child = new TreeNode
                {
                    NodeId = nextId++,
                    ItemId = ingredientItemId,
                    IconId = ingItem.Icon,
                    ItemName = ingItem.Name.ExtractText(),
                    Quantity = totalNeeded,
                    QuantityText = FormatQuantity(totalNeeded),
                    제작Count = sub제작Count,
                    RecipeYield = subRecipeYield,
                    Is제작 = true,
                    Expanded = depth < 1,
                    제작erClassName = Resolve제작erName(subRecipe.Value),
                };
                BuildChildren(child, subRecipe.Value, sub제작Count, list, itemSheet, ref nextId, depth + 1);
                parent.Children.Add(child);
            }
            else
            {
                var classification = MaterialSourceClassifier.Classify(ingredientItemId);
                var leaf = new TreeNode
                {
                    NodeId = nextId++,
                    ItemId = ingredientItemId,
                    IconId = ingItem.Icon,
                    ItemName = ingItem.Name.ExtractText(),
                    Quantity = totalNeeded,
                    QuantityText = FormatQuantity(totalNeeded),
                    Is제작 = false,
                    Expanded = false,
                    MaterialSource = classification,
                    채집Territory = Resolve채집Territory(ingredientItemId, classification),
                    상인Options = Resolve상인Options(ingredientItemId, classification),
                };
                parent.Children.Add(leaf);
            }
        }
    }

    private static Recipe? ResolveSubRecipe(제작ingListDefinition list, uint itemId)
    {
        if (list.PrecraftRecipeOverrides.TryGetValue(itemId, out var overrideId))
        {
            var overrideRecipe = RecipeManager.GetRecipe(overrideId);
            if (overrideRecipe.HasValue)
            {
                return overrideRecipe;
            }
        }
        return RecipeManager.GetRecipeForItem(itemId);
    }

    private static string Resolve제작erName(Recipe recipe)
    {
        var sheet = Dalamud.GameData.GetExcelSheet<ClassJob>();
        if (sheet == null)
        {
            return string.Empty;
        }

        var jobId = recipe.제작Type.RowId + 8;
        return sheet.TryGetRow(jobId, out var job) ? job.Name.ExtractText() : string.Empty;
    }

    private static string Resolve채집Territory(uint itemId, MaterialSource source)
    {
        if (source != MaterialSource.채집able && source != MaterialSource.낚시)
        {
            return string.Empty;
        }

        try
        {
            if (채집Buddy.GameData.채집ables.TryGetValue(itemId, out var gatherable))
            {
                if (gatherable.NodeList.Count > 0)
                {
                    return gatherable.NodeList[0].Territory.Name;
                }
            }
            if (채집Buddy.GameData.낚시es.TryGetValue(itemId, out var fish))
            {
                if (fish.낚시ingSpots.Count > 0)
                {
                    return fish.낚시ingSpots[0].Territory.Name;
                }
            }
        }
        catch (Exception ex)
        {
            채집Buddy.Log.Verbose($"[제작ingTreeWindow] Could not resolve gather territory for {itemId}: {ex.Message}");
        }
        return string.Empty;
    }

    private static List<상인Option> Resolve상인Options(uint itemId, MaterialSource source)
    {
        if (source != MaterialSource.Gil상인
         && source != MaterialSource.Special화폐
         && source != MaterialSource.화폐)
        {
            return [];
        }

        var options = new List<상인Option>();
        try
        {
            foreach (var entry in 상인ShopResolver.GilShopEntries)
            {
                if (entry.ItemId != itemId)
                {
                    continue;
                }

                Add상인Entry(options, entry);
            }
            foreach (var entry in 상인ShopResolver.GcShopEntries)
            {
                if (entry.ItemId != itemId)
                {
                    continue;
                }

                Add상인Entry(options, entry);
            }
            foreach (var entry in 상인ShopResolver.SpecialShopEntries)
            {
                if (entry.ItemId != itemId)
                {
                    continue;
                }

                Add상인Entry(options, entry);
            }
        }
        catch (Exception ex)
        {
            채집Buddy.Log.Verbose($"[제작ingTreeWindow] Could not resolve vendor options for {itemId}: {ex.Message}");
        }
        return options;
    }

    private static void Add상인Entry(List<상인Option> options, 상인ShopEntry entry)
    {
        if (entry.Npcs == null || entry.Npcs.Count == 0)
        {
            options.Add(new 상인Option("(Unknown vendor)", entry.Cost, entry.화폐Name));
            return;
        }
        foreach (var npc in entry.Npcs)
        {
            options.Add(new 상인Option(npc.Name, entry.Cost, entry.화폐Name));
        }
    }

    private sealed class TreeNode
    {
        public int NodeId;
        public uint ItemId;
        public ushort IconId;
        public string ItemName = string.Empty;
        public string QuantityText = string.Empty;
        public int Quantity;
        public int 제작Count;
        public int RecipeYield;
        public bool Is제작;
        public bool IsRoot;
        public bool Expanded;
        public MaterialSource? MaterialSource;
        public string? 제작erClassName;
        public string? 채집Territory;
        public List<상인Option>? 상인Options;
        public List<TreeNode> Children { get; } = [];
    }

    private readonly record struct 상인Option(string NpcName, uint Cost, string 화폐Name);
}
