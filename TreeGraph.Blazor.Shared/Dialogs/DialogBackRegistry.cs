namespace TreeGraph.Blazor.Shared.Dialogs;

/// <summary>参与 Android 物理返回键处理的对话框或工作区路由页。</summary>
public interface IDialogBackHandler
{
    /// <summary>关闭自身；调用方已保证只触发栈顶。</summary>
    Task HandleBackAsync();
}

/// <summary>
/// 对话框与工作区路由页的返回栈（.NET 侧唯一真相）。
/// 不再依赖 WebView history 哨兵：注册/注销与关闭都在进程内完成，
/// 因此不会出现「关闭对话框后又多退一页」或嵌套对话框错乱。
/// 工作区路由页注册后，物理返回键按 BackPage 返回来源页，而不是直接退到桌面。
/// 线程安全：Blazor Hybrid 渲染线程与 Android UI 线程可能并发访问。
/// </summary>
public sealed class DialogBackRegistry
{
    private readonly List<IDialogBackHandler> _stack = [];
    private readonly object _gate = new();
    private IDialogBackHandler? _lastHandler;
    private long _lastTicks;

    public void Push(IDialogBackHandler handler)
    {
        lock (_gate)
        {
            _stack.Remove(handler);
            _stack.Add(handler);
        }
    }

    public void Remove(IDialogBackHandler handler)
    {
        lock (_gate)
        {
            _stack.Remove(handler);
        }
    }

    /// <summary>
    /// 触发栈顶返回处理器。返回 true 表示本次返回已被对话框或工作区页消费；
    /// 返回 false 表示无处理器，调用方应执行默认返回。
    /// </summary>
    public bool TryCloseTop()
    {
        IDialogBackHandler top;

        lock (_gate)
        {
            if (_stack.Count == 0)
            {
                return false;
            }

            top = _stack[^1];

            // 300ms 去抖：防止原生层与手势在同一帧重复触发
            var now = Environment.TickCount64;
            if (ReferenceEquals(top, _lastHandler) && now - _lastTicks < 300)
            {
                return true;
            }

            _lastHandler = top;
            _lastTicks = now;
        }

        _ = InvokeSafelyAsync(top);
        return true;
    }

    private static async Task InvokeSafelyAsync(IDialogBackHandler handler)
    {
        try
        {
            await handler.HandleBackAsync();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[DialogBackRegistry] 关闭对话框失败: {ex}");
        }
    }
}
