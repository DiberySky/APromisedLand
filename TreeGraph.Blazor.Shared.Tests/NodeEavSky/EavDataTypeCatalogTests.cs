using TreeGraph.Blazor.Shared.NodeEavSky;
using TreeGraph.Shared.NodeEavSky;
using Xunit;

namespace TreeGraph.Blazor.Shared.Tests.NodeEavSky;

/// <summary>
/// EavDataTypes 目录不变量：属性只能是值类型。
/// 表格 / 组合由实体类型 Kind 表达，不再是属性数据类型。
/// </summary>
public class EavDataTypeCatalogTests
{
    [Fact]
    public void Catalog_CoversAllConstants()
    {
        var constants = typeof(EavDataTypes)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetValue(null)!)
            .ToArray();

        Assert.Equal(13, constants.Length);
        Assert.Equal(13, EavDataTypes.Catalog.Count);
        Assert.Equal(13, EavDataTypes.All.Count);
        foreach (var c in constants)
            Assert.True(EavDataTypes.Catalog.ContainsKey(c), $"目录缺少常量: {c}");
    }

    [Fact]
    public void TableAndComposite_AreNotAttributeDataTypes()
    {
        Assert.DoesNotContain("table", EavDataTypes.All);
        Assert.DoesNotContain("composite", EavDataTypes.All);
    }

    [Fact]
    public void SingleChoice_IsRefLeaf_RequiresOptionSet()
    {
        var info = EavDataTypes.InfoOf(EavDataTypes.SingleChoice);
        Assert.Equal(EavTypeLayer.RefLeaf, info.Layer);
        Assert.Equal(EavRefKind.OptionSet, info.Ref);
    }

    [Fact]
    public void IsContainer_OnlyPropertyTree()
    {
        Assert.True(EavDataTypes.IsContainer(EavDataTypes.PropertyTree));
        Assert.False(EavDataTypes.IsContainer(EavDataTypes.String));
        Assert.False(EavDataTypes.IsContainer("nonexistent"));
    }

    [Fact]
    public void Options_HasLabelsForEveryType()
    {
        Assert.Equal(13, EavDataTypeLabels.Options.Count);
        foreach (var (value, label) in EavDataTypeLabels.Options)
            Assert.False(string.IsNullOrWhiteSpace(label), $"类型 {value} 缺少中文标签");
    }

    [Fact]
    public void EntityTypeKinds_CoverThreeKinds()
    {
        Assert.Equal(3, EntityTypeKinds.All.Count);
        Assert.True(EntityTypeKinds.IsValid(EntityTypeKinds.Manual));
        Assert.True(EntityTypeKinds.IsValid(EntityTypeKinds.Table));
        Assert.True(EntityTypeKinds.IsValid(EntityTypeKinds.Composite));
        Assert.False(EntityTypeKinds.IsValid("unknown"));
        Assert.True(EntityTypeKinds.AllowsMultipleInstances(EntityTypeKinds.Table));
        Assert.False(EntityTypeKinds.AllowsMultipleInstances(EntityTypeKinds.Composite));
    }
}
