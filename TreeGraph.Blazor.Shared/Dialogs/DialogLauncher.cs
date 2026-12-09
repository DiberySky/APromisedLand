using Microsoft.AspNetCore.Components;
using MudBlazor;
using TreeGraph.Blazor.Shared.Platform;

namespace TreeGraph.Blazor.Shared.Dialogs;

/// <inheritdoc />
public sealed class DialogLauncher(IDialogService dialogs, IPlatformContext platform) : IDialogLauncher
{
    public async Task<TResult?> ShowAsync<TDialog, TResult>(
        string title,
        DialogParameters? parameters = null,
        DialogIntent intent = DialogIntent.ShortForm)
        where TDialog : IComponent
    {
        var options = BuildOptions(intent);
        var reference = await dialogs.ShowAsync<TDialog>(title, parameters ?? new DialogParameters(), options);
        var result = await reference.Result;

        return result is { Canceled: false, Data: TResult value } ? value : default;
    }

    public async Task ShowAsync<TDialog>(
        string title,
        DialogParameters? parameters = null,
        DialogIntent intent = DialogIntent.ShortForm)
        where TDialog : IComponent
    {
        var options = BuildOptions(intent);
        var reference = await dialogs.ShowAsync<TDialog>(title, parameters ?? new DialogParameters(), options);
        await reference.Result;
    }

    private DialogOptions BuildOptions(DialogIntent intent)
    {
        var presentation = DialogPresentationPolicy.Resolve(platform, intent);

        return presentation == DialogPresentation.Route
            ? throw new InvalidOperationException(
                $"意图 {intent} 应通过路由打开（NavigationManager.NavigateTo），不应使用对话框。")
            : DialogPresentationPolicy.BuildOptions(presentation);
    }
}
