using Microsoft.AspNetCore.Components;

namespace TreeGraph.Blazor.Shared.Common;

/// <summary>
/// 页面顶栏状态：PageSky 把标题、返回与右侧动作登记到宿主布局的唯一顶栏，
/// 由 MainLayout 统一渲染，避免「全局栏 + 页面栏」两层叠加。
/// 仅当标题/返回/动作有无发生变化时才通知宿主，防止渲染循环。
/// </summary>
public sealed class PageChromeState
{
    /// <summary>当前登记页面的实例，用于避免旧页面销毁时清掉新页面的标题。</summary>
    public object? Owner { get; private set; }

    public string? Title { get; private set; }

    public RenderFragment? Actions { get; private set; }

    public bool ShowBack { get; private set; }

    public Func<Task>? BackHandler { get; private set; }

    public event Action? Changed;

    public void Update(
        object owner,
        string title,
        bool showBack,
        Func<Task>? backHandler,
        RenderFragment? actions)
    {
        var changed =
            !ReferenceEquals(Owner, owner)
            || Title != title
            || ShowBack != showBack
            || (Actions is null) != (actions is null);

        Owner = owner;
        Title = title;
        ShowBack = showBack;
        BackHandler = backHandler;
        Actions = actions;

        if (changed)
        {
            Changed?.Invoke();
        }
    }

    public void Clear(object owner)
    {
        if (!ReferenceEquals(Owner, owner))
        {
            return;
        }

        Owner = null;
        Title = null;
        Actions = null;
        ShowBack = false;
        BackHandler = null;

        Changed?.Invoke();
    }

    public Task BackAsync() => BackHandler?.Invoke() ?? Task.CompletedTask;
}
