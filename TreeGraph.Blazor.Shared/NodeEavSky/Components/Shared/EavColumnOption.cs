namespace TreeGraph.Blazor.Shared.NodeEavSky.Components.Shared;

/// <summary>
/// 列设置 / 行明细共用的列模型。
/// Name = 字段标识（属性名 / 列名），DisplayName = 展示名，Visible = 是否在列表显示（可编辑）。
/// </summary>
public sealed class EavColumnOption(string name, string displayName, bool visible = true)
{
    public string Name { get; } = name;
    public string DisplayName { get; } = displayName;
    public bool Visible { get; set; } = visible;
}
