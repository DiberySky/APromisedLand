using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;

namespace TreeGraph.Blazor.Maui.Infrastructure.Identity;

/// <summary>
/// 应用内登录：以模态页面承载 WebView 显示 Keycloak 授权页，
/// 拦截自定义 scheme 回调取回 code/state，不跳转系统浏览器。
/// </summary>
public sealed class InAppWebViewBrowser : IInteractiveBrowser
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    public async Task<IReadOnlyDictionary<string, string>> AuthenticateAsync(
        Uri authorizeUri,
        Uri callbackUri,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var completion = new TaskCompletionSource<IReadOnlyDictionary<string, string>>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var host = await MainThread.InvokeOnMainThreadAsync(
            () => Application.Current?.Windows.FirstOrDefault()?.Page
                  ?? throw new InvalidOperationException("未找到可用的应用根页面。"));

        var webView = new WebView { Source = authorizeUri.AbsoluteUri };
        var page = new LoginPage(webView, () => completion.TrySetCanceled(cancellationToken));

        webView.Navigating += (_, args) =>
        {
            if (!IsCallback(args.Url, callbackUri))
            {
                return;
            }

            // 拦截回调：不再加载自定义 scheme，直接把查询参数交给会话层
            args.Cancel = true;
            completion.TrySetResult(ParseQuery(args.Url));
        };

        await MainThread.InvokeOnMainThreadAsync(() => host.Navigation.PushModalAsync(page, false));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        using var timeoutRegistration = timeout.Token.Register(() =>
            completion.TrySetException(new InvalidOperationException("登录超时：未在 5 分钟内完成。")));

        try
        {
            return await completion.Task;
        }
        finally
        {
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                try
                {
                    if (host.Navigation.ModalStack.Contains(page))
                    {
                        await host.Navigation.PopModalAsync(false);
                    }
                }
                catch
                {
                    // 页面可能已随窗口关闭：忽略关闭失败
                }
            });
        }
    }

    public async Task EndSessionAsync(Uri logoutUri, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var host = await MainThread.InvokeOnMainThreadAsync(
            () => Application.Current?.Windows.FirstOrDefault()?.Page
                  ?? throw new InvalidOperationException("未找到可用的应用根页面。"));

        var webView = new WebView { Source = logoutUri.AbsoluteUri };
        var page = new LoginPage(webView, () => completion.TrySetResult(), "正在退出");

        // 登出页加载完成即完成远程会话清理；失败也不阻塞本地退出
        webView.Navigated += (_, _) => completion.TrySetResult();

        await MainThread.InvokeOnMainThreadAsync(() => host.Navigation.PushModalAsync(page, false));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        try
        {
            await completion.Task.WaitAsync(timeout.Token);
        }
        catch
        {
            // 网络或超时：本地令牌已清除，忽略远程登出异常
        }
        finally
        {
            ClearCookies(webView);
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                try
                {
                    if (host.Navigation.ModalStack.Contains(page))
                    {
                        await host.Navigation.PopModalAsync(false);
                    }
                }
                catch
                {
                    // 页面可能已随窗口关闭：忽略关闭失败
                }
            });
        }
    }

    /// <summary>清除 WebView 的 Cookie（Keycloak SSO 凭据），确保下次登录需要重新输入。</summary>
    private static void ClearCookies(WebView webView)
    {
#if WINDOWS
        if (webView.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.WebView2 { CoreWebView2: { } core })
        {
            core.CookieManager.DeleteAllCookies();
        }
#elif ANDROID
        var manager = global::Android.Webkit.CookieManager.Instance;
        manager?.RemoveAllCookies(null);
        manager?.Flush();
#endif
    }

    private static bool IsCallback(string url, Uri expected)
        => Uri.TryCreate(url, UriKind.Absolute, out var actual)
           && string.Equals(actual.Scheme, expected.Scheme, StringComparison.OrdinalIgnoreCase)
           && string.Equals(actual.Host, expected.Host, StringComparison.OrdinalIgnoreCase)
           && string.Equals(
               actual.AbsolutePath.TrimEnd('/'),
               expected.AbsolutePath.TrimEnd('/'),
               StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyDictionary<string, string> ParseQuery(string url)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Query))
        {
            return result;
        }

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            var key = Uri.UnescapeDataString(separator < 0 ? pair : pair[..separator]);
            var value = separator < 0 ? string.Empty : Uri.UnescapeDataString(pair[(separator + 1)..]);
            result[key] = value;
        }

        return result;
    }

    /// <summary>登录页容器：提供取消按钮与 Android 返回键退出能力。</summary>
    private sealed class LoginPage : ContentPage
    {
        private readonly Action _onCancel;

        public LoginPage(WebView webView, Action onCancel, string title = "登录")
        {
            _onCancel = onCancel;
            Title = title;

            var cancel = new Button
            {
                Text = "取消",
                HorizontalOptions = LayoutOptions.End,
                Margin = new Thickness(8, 4)
            };
            cancel.Clicked += (_, _) => _onCancel();

            var grid = new Grid
            {
                RowDefinitions =
                {
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(GridLength.Star)
                }
            };
            grid.Add(cancel, 0, 0);
            grid.Add(webView, 0, 1);
            Content = grid;
        }

        protected override bool OnBackButtonPressed()
        {
            _onCancel();
            return true;
        }
    }
}
