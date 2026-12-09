using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace TreeGraph.Blazor.Shared.Dialogs;

/// <summary>
/// 对话框编排入口：调用方只声明「打开哪个组件、拿什么结果、属于哪类意图」，
/// 宽度/Sheet/全屏/结果解析/取消处理全部由实现负责。
/// </summary>
public interface IDialogLauncher
{
    /// <summary>打开对话框并返回强类型结果；用户取消时返回 default。</summary>
    Task<TResult?> ShowAsync<TDialog, TResult>(
        string title,
        DialogParameters? parameters = null,
        DialogIntent intent = DialogIntent.ShortForm)
        where TDialog : IComponent;

    /// <summary>打开对话框并等待关闭（无返回值）。</summary>
    Task ShowAsync<TDialog>(
        string title,
        DialogParameters? parameters = null,
        DialogIntent intent = DialogIntent.ShortForm)
        where TDialog : IComponent;
}
