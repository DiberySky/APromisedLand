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

        Assert.Equal(10, constants.Length);
        Assert.Equal(10, EavDataTypes.Catalog.Count);
        Assert.Equal(10, EavDataTypes.All.Count);
        foreach (var c in constants)
            Assert.True(EavDataTypes.Catalog.ContainsKey(c), $"目录缺少常量: {c}");
    }

    [Fact]
    public void SpecialEntityKinds_AreNotAttributeDataTypes()
    {
        Assert.DoesNotContain("table", EavDataTypes.All);
        Assert.DoesNotContain("composite", EavDataTypes.All);
        Assert.DoesNotContain("file", EavDataTypes.All);
        Assert.DoesNotContain("location", EavDataTypes.All);
        Assert.DoesNotContain("org_architecture", EavDataTypes.All);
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
        Assert.Equal(10, EavDataTypeLabels.Options.Count);
        foreach (var (value, label) in EavDataTypeLabels.Options)
            Assert.False(string.IsNullOrWhiteSpace(label), $"类型 {value} 缺少中文标签");
    }

    [Fact]
    public void EntityTypeKinds_CoverAllKinds()
    {
        Assert.Equal(7, EntityTypeKinds.All.Count);
        Assert.True(EntityTypeKinds.IsValid(EntityTypeKinds.Manual));
        Assert.True(EntityTypeKinds.IsValid(EntityTypeKinds.Table));
        Assert.True(EntityTypeKinds.IsValid(EntityTypeKinds.Composite));
        Assert.True(EntityTypeKinds.IsValid(EntityTypeKinds.File));
        Assert.True(EntityTypeKinds.IsValid(EntityTypeKinds.Location));
        Assert.True(EntityTypeKinds.IsValid(EntityTypeKinds.OrgArchitecture));
        Assert.True(EntityTypeKinds.IsValid(EntityTypeKinds.SpecModel));
        Assert.False(EntityTypeKinds.IsValid("unknown"));
        Assert.True(EntityTypeKinds.IsTable(EntityTypeKinds.Table));
        Assert.False(EntityTypeKinds.IsTable(EntityTypeKinds.Composite));
        Assert.True(EntityTypeKinds.IsPayload(EntityTypeKinds.File));
        Assert.True(EntityTypeKinds.IsPayload(EntityTypeKinds.Location));
        Assert.True(EntityTypeKinds.IsPayload(EntityTypeKinds.OrgArchitecture));
        Assert.True(EntityTypeKinds.IsPayload(EntityTypeKinds.SpecModel));
        Assert.False(EntityTypeKinds.IsPayload(EntityTypeKinds.Manual));
    }
}
