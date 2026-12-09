using Microsoft.Extensions.DependencyInjection;
using TreeGraph.Blazor.Shared.Dialogs;
using TreeGraph.Blazor.Shared.Platform;
using Xunit;

namespace TreeGraph.Blazor.Shared.Tests;

/// <summary>
/// bUnit 测试基类：解决 BunitContext + MudBlazor 9 的 Dispose 兼容问题。
/// BunitContext 实现了 IAsyncDisposable，但 xUnit 2.x 只调用 IDisposable.Dispose()，
/// 导致 MudBlazor.PointerEventsNoneService 的同步 Dispose 抛 InvalidOperationException。
/// 通过 IAsyncLifetime 让 xUnit 走异步清理路径。
///
/// 同时统一注册 DialogShell 的公共依赖（平台形态 + 返回键注册表），
/// 业务测试无需逐个重复注册。
/// </summary>
public abstract class BunitTestBase : Bunit.BunitContext, IAsyncLifetime
{
    protected BunitTestBase()
    {
        Services.AddSingleton<FakePlatformContext>();
        Services.AddSingleton<IPlatformContext>(
            sp => sp.GetRequiredService<FakePlatformContext>());
        Services.AddSingleton<DialogBackRegistry>();
    }

    public virtual Task InitializeAsync() => Task.CompletedTask;

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
    }
}
