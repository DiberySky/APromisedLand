using TreeGraph.Shared.TreeEavSky.Entities;

namespace TreeGraph.Blazor.Shared.TreeEavSky;

/// <summary>
/// 树工作区路由映射：按节点类型给出路由，并用 rootId/back 查询参数定位。
/// 空间树的主入口仍为 /spaces/{SpaceId}/tree；/trees/space 用于按任意节点打开子树。
/// </summary>
public static class TreeRoutes
{
    /// <summary>类型对应的树工作区路由（不含查询参数）。</summary>
    public static string Of(Type itemType) => itemType switch
    {
        var t when t == typeof(UnitTree) => "/trees/unit",
        var t when t == typeof(CategoryTree) => "/trees/category",
        var t when t == typeof(KnowledgeTree) => "/trees/knowledge",
        var t when t == typeof(EavTree) => "/trees/eav",
        var t when t == typeof(SpaceTree) => "/trees/space",
        _ => throw new ArgumentOutOfRangeException(nameof(itemType), itemType, "未知树类型")
    };

    public static string Of<TItem>() where TItem : class => Of(typeof(TItem));

    /// <summary>拼接 rootId/back（空值不写入）。</summary>
    public static string Build<TItem>(string? rootId, string? back) where TItem : class
        => Build(Of<TItem>(), rootId, back);

    public static string Build(string path, string? rootId, string? back)
    {
        var query = new List<string>();
        if (!string.IsNullOrEmpty(rootId))
            query.Add($"rootId={Uri.EscapeDataString(rootId)}");
        if (!string.IsNullOrEmpty(back))
            query.Add($"back={Uri.EscapeDataString(back)}");

        return query.Count == 0 ? path : $"{path}?{string.Join('&', query)}";
    }

    /// <summary>返回地址只允许站内单斜杠绝对路径（拒绝 //外域、反斜杠与 URI scheme）。</summary>
    public static string? SafeBack(string? url) =>
        url is { Length: > 0 }
        && url.StartsWith('/')
        && !url.StartsWith("//", StringComparison.Ordinal)
        && !url.Contains('\\')
        && !url.Contains("://", StringComparison.Ordinal)
            ? url
            : null;
}
