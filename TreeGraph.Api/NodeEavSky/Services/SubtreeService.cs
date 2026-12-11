using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TreeGraph.Api.EdgeSky.Services;
using TreeGraph.Persistence.Data;
using TreeGraph.Persistence.NodeEavSky.Entities;
using TreeGraph.Shared.EdgeSky.Dtos;
using TreeGraph.Shared.NodeEavSky;
using TreeGraph.Shared.NodeEavSky.Dtos;

namespace TreeGraph.Api.NodeEavSky.Services;

/// <summary>
/// 加载单节点子树并渲染 EAV 文本。供 MafWfApi 的 NodeExpandService 调用。
/// </summary>
public sealed class SubtreeService
{
    private const int MaxAttrValueLen = 200;
    private const int MaxEdges = 50;
    private const int MaxChildEdges = 10;

    private readonly TreeGraphDbContext _db;
    private readonly EdgeService _edgeService;
    private readonly IAttributeCache _attrCache;
    private readonly IOptionSetCache _optionSetCache;
    private readonly ILogger<SubtreeService> _logger;

    public SubtreeService(
        TreeGraphDbContext db,
        EdgeService edgeService,
        IAttributeCache attrCache,
        IOptionSetCache optionSetCache,
        ILogger<SubtreeService> logger)
    {
        _db = db;
        _edgeService = edgeService;
        _attrCache = attrCache;
        _optionSetCache = optionSetCache;
        _logger = logger;
    }

    public async Task<SubtreeLoadResult> LoadAsync(
        string hostType, string rootId, int maxDepth, int maxNodes,
        CancellationToken ct)
    {
        var raw = hostType switch
        {
            "SpaceTree" => await LoadRawSpaceTreeAsync(rootId, maxDepth, maxNodes, ct),
            "UnitTree" => await LoadRawUnitTreeAsync(rootId, maxDepth, maxNodes, ct),
            "CategoryTree" => await LoadRawCategoryTreeAsync(rootId, maxDepth, maxNodes, ct),
            "KnowledgeTree" => await LoadRawKnowledgeTreeAsync(rootId, maxDepth, maxNodes, ct),
            "EavTree" => await LoadRawEavTreeAsync(rootId, maxDepth, maxNodes, ct),
            // 平面宿主兜底：Line / LineNode / SpaceNode 无树形父子关系，只加载节点自身
            "Line" => await LoadRawFlatNodeAsync(rootId, "Line", ct),
            "LineNode" => await LoadRawFlatNodeAsync(rootId, "LineNode", ct),
            "SpaceNode" => await LoadRawFlatNodeAsync(rootId, "SpaceNode", ct),
            _ => new List<RawNode>()
        };

        if (raw.Count == 0)
            return new SubtreeLoadResult(null, 0, false);

        var truncated = raw.Count >= maxNodes;

        // 批量加载 EAV（避免逐节点查询）
        var nodeIds = raw.Select(n => n.Id).ToList();
        var eavMap = await LoadEavBatchAsync(nodeIds, ct);

        // 批量加载关系（根节点最多 50 条、子节点最多 10 条）
        var relationsMap = await LoadRelationsForSubtreeAsync(rootId, raw, ct);

        // 树形组装
        var nodeMap = raw.ToDictionary(
            n => n.Id,
            n => new SubtreeNodeDto(
                Id: n.Id,
                Name: n.Name,
                Path: null,
                EavRendered: eavMap.GetValueOrDefault(n.Id),
                Children: new List<SubtreeNodeDto>(),
                RelationsRendered: relationsMap.GetValueOrDefault(n.Id)));

        if (!nodeMap.TryGetValue(rootId, out var root))
            return new SubtreeLoadResult(null, raw.Count, truncated);

        foreach (var n in raw)
        {
            if (n.ParentId is null || n.Id == rootId) continue;
            if (nodeMap.TryGetValue(n.ParentId, out var parent)
                && nodeMap.TryGetValue(n.Id, out var child))
            {
                parent.Children.Add(child);
            }
        }

        // 根节点补 Path（关系已在组装时统一填充）
        var path = await BuildPathAsync(hostType, rootId, ct);
        root = root with { Path = path };

        return new SubtreeLoadResult(root, raw.Count, truncated);
    }

    // ═══════════════════════════════════════════════════════
    // 关系渲染（出入边 + 边类型 + 对端节点名 + 边属性）
    // ═══════════════════════════════════════════════════════

    /// <summary>
    /// 为子树内全部节点渲染关系文本（第二步：子节点也带关系）。
    /// 整棵子树归属同一图空间，空间与边类型显示名只解析一次；
    /// 根节点最多 <see cref="MaxEdges"/> 条，子节点最多 <see cref="MaxChildEdges"/> 条，控制提示词长度。
    /// </summary>
    private async Task<Dictionary<string, string?>> LoadRelationsForSubtreeAsync(
        string rootId, List<RawNode> raw, CancellationToken ct)
    {
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);

        var space = await _edgeService.GetNodeSpaceAsync(rootId, ct);
        if (space is null) return result;

        var (typeNames, propDisplay) = await LoadEdgeDisplayAsync(space.SpaceId, ct);

        foreach (var n in raw)
        {
            var text = await LoadRelationsInSpaceAsync(
                n.Id, space.SpaceId, typeNames, propDisplay,
                n.Id == rootId ? MaxEdges : MaxChildEdges, ct);
            if (text is not null) result[n.Id] = text;
        }

        return result;
    }

    /// <summary>加载某空间内的边类型/边属性中文显示名。</summary>
    private async Task<(
        Dictionary<string, string?> TypeNames,
        Dictionary<(string EdgeTypeName, string PropName), string?> PropDisplay)>
        LoadEdgeDisplayAsync(string spaceId, CancellationToken ct)
    {
        var typeNames = await _db.EdgeTypes.AsNoTracking()
            .Where(t => t.SpaceId == spaceId)
            .Select(t => new { t.Name, t.DisplayName })
            .ToDictionaryAsync(t => t.Name, t => t.DisplayName, ct);

        var propNames = await _db.EdgeTypeProps.AsNoTracking()
            .Where(p => p.SpaceId == spaceId)
            .Select(p => new { p.EdgeTypeName, p.PropName, p.DisplayName })
            .ToListAsync(ct);
        var propDisplay = propNames.ToDictionary(
            p => (p.EdgeTypeName, p.PropName), p => p.DisplayName);

        return (typeNames, propDisplay);
    }

    private async Task<string?> LoadRelationsInSpaceAsync(
        string nodeId, string spaceId,
        Dictionary<string, string?> typeNames,
        Dictionary<(string EdgeTypeName, string PropName), string?> propDisplay,
        int maxEdges, CancellationToken ct)
    {
        var edges = await _edgeService.QueryAsync(
            spaceId, edgeType: null, srcVid: null, dstVid: null,
            nodeId, direction: "either", limit: maxEdges, offset: 0, ct);
        if (edges.Count == 0) return null;

        var sb = new StringBuilder();
        sb.AppendLine("  关系：");

        foreach (var e in edges)
        {
            var typeText = Truncate(typeNames.GetValueOrDefault(e.EdgeType), MaxAttrValueLen);
            if (string.IsNullOrWhiteSpace(typeText)) typeText = e.EdgeType;

            var propsText = FormatEdgeProps(e, propDisplay);

            if (e.SrcVid == nodeId)
                sb.Append("    - 出：").Append(typeText).Append(" → ")
                  .Append(e.DstName ?? e.DstVid).AppendLine(propsText);
            else
                sb.Append("    - 入：").Append(e.SrcName ?? e.SrcVid)
                  .Append(" -[").Append(typeText).Append("]-> 本节点").AppendLine(propsText);
        }

        if (edges.Count >= maxEdges)
            sb.Append("    （仅列出前 ").Append(maxEdges).AppendLine(" 条关系）");

        return sb.ToString().TrimEnd();
    }

    private static string FormatEdgeProps(
        EdgeDto edge, Dictionary<(string EdgeTypeName, string PropName), string?> displayMap)
    {
        if (edge.Props is not { Count: > 0 }) return "";

        var parts = new List<string>();
        foreach (var (key, value) in edge.Props)
        {
            var text = FormatJsonElement(value);
            if (string.IsNullOrWhiteSpace(text)) continue;

            var name = displayMap.GetValueOrDefault((edge.EdgeType, key));
            if (string.IsNullOrWhiteSpace(name)) name = key;
            parts.Add($"{name}={Truncate(text, MaxAttrValueLen)}");
        }

        return parts.Count == 0 ? "" : $"（{string.Join("；", parts)}）";
    }

    // ═══════════════════════════════════════════════════════
    // 递归 CTE
    // ═══════════════════════════════════════════════════════

    private Task<List<RawNode>> LoadRawSpaceTreeAsync(
        string rootId, int maxDepth, int maxNodes, CancellationToken ct)
        => _db.Database.SqlQueryRaw<RawNode>("""
            WITH RECURSIVE subtree AS (
                SELECT t.id, t.parent_id, 0 AS depth
                FROM space_trees t WHERE t.id = {0}
                UNION ALL
                SELECT c.id, c.parent_id, s.depth + 1
                FROM space_trees c
                JOIN subtree s ON c.parent_id = s.id
                WHERE s.depth < {1}
            )
            SELECT s.id AS "Id", COALESCE(n.name, '') AS "Name", s.parent_id AS "ParentId", s.depth AS "Depth"
            FROM subtree s LEFT JOIN nodes n ON n.id = s.id
            ORDER BY s.depth, n.name LIMIT {2}
            """, rootId, maxDepth, maxNodes)
            .ToListAsync(ct);

    private Task<List<RawNode>> LoadRawUnitTreeAsync(
        string rootId, int maxDepth, int maxNodes, CancellationToken ct)
        => _db.Database.SqlQueryRaw<RawNode>("""
            WITH RECURSIVE subtree AS (
                SELECT t.id, t.parent_id, 0 AS depth
                FROM unit_trees t WHERE t.id = {0}
                UNION ALL
                SELECT c.id, c.parent_id, s.depth + 1
                FROM unit_trees c
                JOIN subtree s ON c.parent_id = s.id
                WHERE s.depth < {1}
            )
            SELECT s.id AS "Id", COALESCE(n.name, '') AS "Name", s.parent_id AS "ParentId", s.depth AS "Depth"
            FROM subtree s LEFT JOIN nodes n ON n.id = s.id
            ORDER BY s.depth, n.name LIMIT {2}
            """, rootId, maxDepth, maxNodes)
            .ToListAsync(ct);

    private Task<List<RawNode>> LoadRawCategoryTreeAsync(
        string rootId, int maxDepth, int maxNodes, CancellationToken ct)
        => _db.Database.SqlQueryRaw<RawNode>("""
            WITH RECURSIVE subtree AS (
                SELECT t.id, t.parent_id, 0 AS depth
                FROM category_trees t WHERE t.id = {0}
                UNION ALL
                SELECT c.id, c.parent_id, s.depth + 1
                FROM category_trees c
                JOIN subtree s ON c.parent_id = s.id
                WHERE s.depth < {1}
            )
            SELECT s.id AS "Id", COALESCE(n.name, '') AS "Name", s.parent_id AS "ParentId", s.depth AS "Depth"
            FROM subtree s LEFT JOIN nodes n ON n.id = s.id
            ORDER BY s.depth, n.name LIMIT {2}
            """, rootId, maxDepth, maxNodes)
            .ToListAsync(ct);

    private Task<List<RawNode>> LoadRawKnowledgeTreeAsync(
        string rootId, int maxDepth, int maxNodes, CancellationToken ct)
        => _db.Database.SqlQueryRaw<RawNode>("""
            WITH RECURSIVE subtree AS (
                SELECT t.id, t.parent_id, 0 AS depth
                FROM knowledge_trees t WHERE t.id = {0}
                UNION ALL
                SELECT c.id, c.parent_id, s.depth + 1
                FROM knowledge_trees c
                JOIN subtree s ON c.parent_id = s.id
                WHERE s.depth < {1}
            )
            SELECT s.id AS "Id", COALESCE(n.name, '') AS "Name", s.parent_id AS "ParentId", s.depth AS "Depth"
            FROM subtree s LEFT JOIN nodes n ON n.id = s.id
            ORDER BY s.depth, n.name LIMIT {2}
            """, rootId, maxDepth, maxNodes)
            .ToListAsync(ct);

    private Task<List<RawNode>> LoadRawEavTreeAsync(
        string rootId, int maxDepth, int maxNodes, CancellationToken ct)
        => _db.Database.SqlQueryRaw<RawNode>("""
            WITH RECURSIVE subtree AS (
                SELECT t.id, t.parent_id, 0 AS depth
                FROM eav_trees t WHERE t.id = {0}
                UNION ALL
                SELECT c.id, c.parent_id, s.depth + 1
                FROM eav_trees c
                JOIN subtree s ON c.parent_id = s.id
                WHERE s.depth < {1}
            )
            SELECT s.id AS "Id", COALESCE(n.name, '') AS "Name", s.parent_id AS "ParentId", s.depth AS "Depth"
            FROM subtree s LEFT JOIN nodes n ON n.id = s.id
            ORDER BY s.depth, n.name LIMIT {2}
            """, rootId, maxDepth, maxNodes)
            .ToListAsync(ct);

    /// <summary>
    /// 兜底：非树宿主（LineNode / SpaceNode）只加载节点自身，不展开子树。
    /// 节点身份在 nodes 表，名称读穿 nodes.name；节点不存在时返回空列表。
    /// </summary>
    private async Task<List<RawNode>> LoadRawFlatNodeAsync(
        string rootId, string hostType, CancellationToken ct)
    {
        var node = await _db.Nodes.AsNoTracking()
            .Where(n => n.Id == rootId && n.HostType == hostType)
            .Select(n => new { n.Id, n.Name })
            .FirstOrDefaultAsync(ct);

        if (node is null) return new List<RawNode>();

        return new List<RawNode> { new(node.Id, node.Name ?? "", null, 0) };
    }

    // ═══════════════════════════════════════════════════════
    // 批量加载 EAV（返回 nodeId → 渲染文本）
    // ═══════════════════════════════════════════════════════
    private async Task<Dictionary<string, string>> LoadEavBatchAsync(
        List<string> nodeIds, CancellationToken ct)
    {
        var result = new Dictionary<string, string>();
        if (nodeIds.Count == 0) return result;

        // 1. 批量查 inode_entity（类型绑定）与 inode_attribute（变量引用）
        var mappings = await _db.InodeEntities
            .Where(m => nodeIds.Contains(m.InodeId))
            .OrderBy(m => m.InodeId).ThenBy(m => m.EntityType)
            .AsNoTracking()
            .ToListAsync(ct);

        var attributeMappings = await _db.InodeAttributes
            .Where(m => nodeIds.Contains(m.InodeId))
            .OrderBy(m => m.InodeId).ThenBy(m => m.DisplayOrder)
            .AsNoTracking()
            .ToListAsync(ct);

        if (mappings.Count == 0 && attributeMappings.Count == 0) return result;

        // 2. 按 inodeId 分组
        var byInode = mappings.GroupBy(m => m.InodeId).ToDictionary(g => g.Key, g => g.ToList());

        // 3. 批量查 entityType 显示名
        var entityTypes = mappings.Select(m => m.EntityType).Distinct().ToList();
        var typeDisplayMap = await _db.EntityTypes
            .Where(t => entityTypes.Contains(t.EntityType))
            .AsNoTracking()
            .Select(t => new { t.EntityType, t.DisplayName })
            .ToDictionaryAsync(t => t.EntityType, t => t.DisplayName, ct);

        foreach (var (inodeId, entities) in byInode)
        {
            var sb = new StringBuilder();

            foreach (var m in entities)
            {
                var typeDisplay = HostTypeCatalog.DisplayNameOrSelf(m.EntityType,
                    typeDisplayMap.GetValueOrDefault(m.EntityType));
                var lines = await RenderEntityAsync(
                    m.EntityId, m.EntityType, ct);

                if (lines.Count > 0)
                {
                    sb.Append("  【").Append(typeDisplay).AppendLine("】");
                    foreach (var line in lines)
                        sb.Append("    ").AppendLine(line);
                }
            }

            if (sb.Length > 0)
                result[inodeId] = sb.ToString().TrimEnd();
        }

        // 4. 变量引用：按节点追加单属性文本（显示名优先取引用覆盖名）
        if (attributeMappings.Count > 0)
        {
            var attributeIds = attributeMappings
                .Select(m => m.AttributeId).Distinct().ToList();
            var attributeDefs = await _db.AttributeCatalog
                .Where(a => attributeIds.Contains(a.AttributeId))
                .AsNoTracking()
                .ToDictionaryAsync(a => a.AttributeId, ct);

            foreach (var group in attributeMappings.GroupBy(m => m.InodeId))
            {
                var sb = new StringBuilder();

                foreach (var m in group.OrderBy(x => x.DisplayOrder))
                {
                    if (!attributeDefs.TryGetValue(m.AttributeId, out var def)) continue;

                    var lines = await RenderEntityAsync(
                        m.EntityId, StandaloneAttributes.EntityType, ct);
                    if (lines.Count == 0) continue;

                    var label = string.IsNullOrWhiteSpace(m.NameOverride)
                        ? def.DisplayName : m.NameOverride!;

                    sb.Append("  【").Append(label).AppendLine("】");
                    foreach (var line in lines)
                        sb.Append("    ").AppendLine(line);
                }

                if (sb.Length == 0) continue;

                var text = sb.ToString().TrimEnd();
                if (result.TryGetValue(group.Key, out var existing)
                    && !string.IsNullOrEmpty(existing))
                {
                    result[group.Key] = existing + Environment.NewLine + text;
                }
                else
                {
                    result[group.Key] = text;
                }
            }
        }

        return result;
    }

    private async Task<List<string>> RenderEntityAsync(
        string entityId, string entityType, CancellationToken ct)
    {
        var defs = _attrCache.GetDefinitions(entityType)
            .OrderBy(d => d.DisplayOrder)
            .ThenBy(d => d.AttributeName, StringComparer.Ordinal)
            .ToList();

        if (defs.Count == 0) return new List<string>();

        var values = await _db.AttributeValues
            .Where(v => v.EntityId == entityId)
            .AsNoTracking()
            .ToDictionaryAsync(v => v.AttributeId, ct);

        // property_tree：挂载关系走 eav_tree_roots 映射表（attributeId → 根节点名，join nodes）
        var treeRootRows = await _db.EavTreeRoots
            .Where(x => x.EntityId == entityId)
            .AsNoTracking()
            .Select(x => new { x.AttributeId, x.Id })
            .ToListAsync(ct);
        var treeRootIds = treeRootRows.Select(r => r.Id).ToList();
        var treeRootNames = await _db.Nodes
            .Where(n => treeRootIds.Contains(n.Id))
            .AsNoTracking()
            .ToDictionaryAsync(n => n.Id, n => n.Name, ct);
        var treeRoots = treeRootRows.ToDictionary(
            r => r.AttributeId,
            r => treeRootNames.GetValueOrDefault(r.Id) ?? "属性树");

        var lines = new List<string>();

        foreach (var def in defs)
        {
            var text = await FormatAttributeAsync(
                def, values, treeRoots,
                entityId, entityType, ct);

            if (!string.IsNullOrWhiteSpace(text))
                lines.Add($"{def.DisplayName}：{text}");
        }

        return lines;
    }

    // ═══════════════════════════════════════════════════════
    // 属性渲染（覆盖值类型）
    // ═══════════════════════════════════════════════════════

    private async Task<string?> FormatAttributeAsync(
        AttributeDefinition def,
        Dictionary<string, AttributeValue> values,
        Dictionary<string, string> treeRoots,
        string entityId, string entityType,
        CancellationToken ct)
    {
        // property_tree：映射表，已挂载则显示根节点名（截断）
        if (def.DataType == EavDataTypes.PropertyTree)
            return treeRoots.TryGetValue(def.AttributeId, out var rootName)
                ? Truncate(rootName, MaxAttrValueLen) : null;

        // 其余走 AttributeValue
        if (!values.TryGetValue(def.AttributeId, out var v)) return null;

        return def.DataType switch
        {
            EavDataTypes.String => Truncate(v.ValueString, MaxAttrValueLen),
            EavDataTypes.SingleChoice => await FormatSingleChoiceAsync(v.ValueString, def, ct),

            EavDataTypes.Int => v.ValueInt?.ToString(),
            EavDataTypes.Decimal => v.ValueDecimal?.ToString(),

            EavDataTypes.Bool => v.ValueBool == true ? "是" : "否",
            EavDataTypes.Datetime => v.ValueDatetime?.ToString("yyyy-MM-dd HH:mm"),
            EavDataTypes.Date => v.ValueDateOnly?.ToString("yyyy-MM-dd"),
            EavDataTypes.Time => v.ValueTime?.ToString("HH:mm:ss"),

            EavDataTypes.Json => FormatJson(v.ValueJsonb, 300),

            _ => null
        };
    }

    private async Task<string?> FormatSingleChoiceAsync(
        string? value, AttributeDefinition def, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(value)) return null;
        if (def.RefOptionSetId is null) return value;

        try
        {
            var set = _optionSetCache.GetSet(def.RefOptionSetId);
            var item = set.Items.FirstOrDefault(i => i.Value == value);
            return item?.Label ?? value;
        }
        catch (KeyNotFoundException) { return value; }
    }

    private static string FormatFile(JsonDocument? fileMeta)
    {
        if (fileMeta is null) return "";
        var root = fileMeta.RootElement;
        var name = root.TryGetProperty("fileName", out var n) ? n.GetString() : null;
        var ver = root.TryGetProperty("version", out var v) && v.TryGetInt32(out var vi)
            ? vi : (int?)null;
        return ver is null ? name ?? "" : $"{name}（v{ver}）";
    }

    private static string FormatJson(JsonDocument? json, int maxLen)
        => json is null ? "" : Truncate(json.RootElement.GetRawText(), maxLen) ?? "";

    private static string FormatJsonElement(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.String => el.GetString() ?? "",
        JsonValueKind.Number => el.GetRawText(),
        JsonValueKind.True => "是",
        JsonValueKind.False => "否",
        JsonValueKind.Array => string.Join("、", el.EnumerateArray().Select(x => x.ToString())),
        JsonValueKind.Object => el.GetRawText(),
        _ => ""
    };

    private async Task<string> BuildPathAsync(
        string hostType, string nodeId, CancellationToken ct)
    {
        var parts = new List<string>();
        var current = nodeId;
        var depth = 0;

        while (!string.IsNullOrEmpty(current) && depth++ < 20)
        {
            string? name = null;
            string? parentId = null;

            switch (hostType)
            {
                case "SpaceTree":
                    var st = await _db.SpaceTrees.AsNoTracking()
                        .Include(x => x.Node)
                        .FirstOrDefaultAsync(x => x.Id == current, ct);
                    name = st?.Name; parentId = st?.ParentId; break;
                case "UnitTree":
                    var ut = await _db.UnitTrees.AsNoTracking()
                        .Include(x => x.Node)
                        .FirstOrDefaultAsync(x => x.Id == current, ct);
                    name = ut?.Name; parentId = ut?.ParentId; break;
                case "CategoryTree":
                    var ct2 = await _db.CategoryTrees.AsNoTracking()
                        .Include(x => x.Node)
                        .FirstOrDefaultAsync(x => x.Id == current, ct);
                    name = ct2?.Name; parentId = ct2?.ParentId; break;
                case "KnowledgeTree":
                    var kt = await _db.KnowledgeTrees.AsNoTracking()
                        .Include(x => x.Node)
                        .FirstOrDefaultAsync(x => x.Id == current, ct);
                    name = kt?.Name; parentId = kt?.ParentId; break;
                case "EavTree":
                    var et = await _db.EavTrees.AsNoTracking()
                        .Include(x => x.Node)
                        .FirstOrDefaultAsync(x => x.Id == current, ct);
                    name = et?.Name; parentId = et?.ParentId; break;
            }

            if (name is null) break;
            parts.Insert(0, name);
            current = parentId;
        }

        return string.Join(" / ", parts);
    }

    private static string? Truncate(string? s, int max)
        => string.IsNullOrEmpty(s) || s.Length <= max ? s : s[..max] + "…";

    private sealed record RawNode(string Id, string Name, string? ParentId, int Depth);
}
