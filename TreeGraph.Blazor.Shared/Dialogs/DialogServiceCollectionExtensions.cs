using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace TreeGraph.Blazor.Shared.Dialogs;

public static class DialogServiceCollectionExtensions
{
    /// <summary>注册对话框编排层。外壳 <c>DialogShell</c> 无需注册（组件本身）。</summary>
    public static IServiceCollection AddTreeGraphDialogs(this IServiceCollection services)
    {
        services.TryAddScoped<IDialogLauncher, DialogLauncher>();
        services.TryAddSingleton<DialogBackRegistry>();
        return services;
    }
}
