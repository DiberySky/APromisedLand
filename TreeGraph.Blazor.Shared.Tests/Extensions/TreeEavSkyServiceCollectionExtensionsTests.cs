using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;
using TreeGraph.Blazor.Shared.TreeEavSky.Extensions;
using TreeGraph.Blazor.Shared.TreeEavSky.Services;
using TreeGraph.Shared.TreeEavSky.Abstractions;
using TreeGraph.Shared.TreeEavSky.Entities;
using Xunit;

namespace TreeGraph.Blazor.Shared.Tests.Extensions;

/// <summary>
/// AddTreeEavSky DI 注册冒烟测试：
/// 重点验证 #6 的开放泛型嵌套注册链
/// ITreeActionHandler&lt;T&gt; → DefaultTreeActionHandler&lt;T&gt; → TreeApiClient&lt;T&gt; → HttpClient
/// 对任意满足约束的 T 都能由容器构造，且宿主可在 AddTreeEavSky 之后覆盖默认 Handler。
/// </summary>
public class TreeEavSkyServiceCollectionExtensionsTests
{
    /// <summary>与 UnitTree 不同的第二个节点类型，用于证明开放泛型不依赖具体 T。</summary>
    private sealed class DiSmokeNode : ITreeNodeBase<DiSmokeNode>
    {
        public string Id { get; set; } = "";
        public string? ParentId { get; set; }
        public string? Description { get; set; }
        public bool CanHaveChildren { get; set; }
        public int SortOrder { get; set; }
        public bool HasChildren { get; set; }
        public DiSmokeNode? Parent { get; set; }
        public string? Name => Id;
    }

    /// <summary>宿主覆盖用的自定义 Handler（只验证可解析，方法不会被调用）。</summary>
    private sealed class CustomHandler<T> : ITreeActionHandler<T>
        where T : class, ITreeNodeBase<T>, new()
    {
        public Task<T?> CreateChildAsync(T parent, T newChild, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<T?> CreateRootAsync(T newRoot, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<T?> UpdateNodeAsync(T node, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<bool> DeleteNodeAsync(T node, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<bool> MoveNodeAsync(T node, T? newParent, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<bool> SortChildrenAsync(T parent, IReadOnlyList<T> orderedChildren, CancellationToken ct = default)
            => throw new NotSupportedException();
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        // 与真实宿主一致：AddTreeEavSky 依赖 MudBlazor 服务已注册（AddMudExtensions 扫描需要）
        services.AddMudServices();
        // 不配置 BaseAddress：本测试只验证容器解析链，不发起请求
        services.AddTreeEavSky();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    [Fact]
    public void AddTreeEavSky_ResolvesDefaultHandler_AndApiClient_ForUnitTree()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var sp = scope.ServiceProvider;

        var handler = sp.GetRequiredService<ITreeActionHandler<UnitTree>>();
        var apiClient = sp.GetRequiredService<TreeApiClient<UnitTree>>();

        Assert.IsType<DefaultTreeActionHandler<UnitTree>>(handler);
        Assert.NotNull(apiClient);
    }

    [Fact]
    public void AddTreeEavSky_OpenGenericRegistration_WorksForArbitraryNodeType()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        // 若开放泛型嵌套解析（Handler<T> → ApiClient<T> → HttpClient）断裂，此处即抛
        var handler = scope.ServiceProvider
            .GetRequiredService<ITreeActionHandler<DiSmokeNode>>();

        Assert.IsType<DefaultTreeActionHandler<DiSmokeNode>>(handler);
    }

    [Fact]
    public void AddTreeEavSky_HostRegistrationAfterCall_OverridesDefaultHandler()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMudServices();
        services.AddTreeEavSky();
        // 模拟宿主用自定义实现覆盖（AddTreeEavSky 用 AddScoped，后注册者胜）
        services.AddScoped<ITreeActionHandler<UnitTree>,
            CustomHandler<UnitTree>>();

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        var handler = scope.ServiceProvider
            .GetRequiredService<ITreeActionHandler<UnitTree>>();

        Assert.IsType<CustomHandler<UnitTree>>(handler);

        // 未被覆盖的另一个 T 仍走默认实现
        var otherHandler = scope.ServiceProvider
            .GetRequiredService<ITreeActionHandler<DiSmokeNode>>();
        Assert.IsType<DefaultTreeActionHandler<DiSmokeNode>>(otherHandler);
    }

    [Fact]
    public void AddTreeEavSky_DefaultHandler_IsScoped_SameInstanceWithinScope()
    {
        using var provider = BuildProvider();

        using var scopeA = provider.CreateScope();
        var a1 = scopeA.ServiceProvider.GetRequiredService<ITreeActionHandler<UnitTree>>();
        var a2 = scopeA.ServiceProvider.GetRequiredService<ITreeActionHandler<UnitTree>>();
        Assert.Same(a1, a2);

        using var scopeB = provider.CreateScope();
        var b = scopeB.ServiceProvider.GetRequiredService<ITreeActionHandler<UnitTree>>();
        Assert.NotSame(a1, b);
    }
}
