namespace TreeGraph.Persistence.SpaceSky.Entities;

/// <summary>
/// 空间（Space）：独立简单实体，spaces 表。
/// </summary>
public class Space
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>EF Core 种子数据：仅保留动态空间（类型/单位/知识库全局树锚点空间已移除）。</summary>
    public static List<Space> SeedData() => new()
    {
        new() { Id = "7a1e3f5d-9b2c-4a8e-1f0d-3c5b7e9a1c2d", Name = "武汉供电段", Description = "武汉供电段" },
    };
}
