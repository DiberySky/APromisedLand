namespace TreeGraph.Persistence.NodeEavSky.Entities;

/// <summary>选项集（一组互斥的单选值，可跨实体类型共享）</summary>
public class OptionSet
{
    public string OptionSetId { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string SetName { get; set; } = "";         // "gender"、"status"
    public string DisplayName { get; set; } = "";     // "性别"
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<OptionItem> Items { get; set; } = new();
}

/// <summary>选项项：Value 是存储的实际值，Label 是展示名</summary>
public class OptionItem
{
    public string OptionItemId { get; set; } = "";
    public string OptionSetId { get; set; } = "";
    public string Value { get; set; } = "";
    public string Label { get; set; } = "";
    public int DisplayOrder { get; set; }

    /// <summary>是否默认选项（同集内业务代码保证只有一个 true）</summary>
    public bool IsDefault { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public OptionSet OptionSet { get; set; } = null!;
}
