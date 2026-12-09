using Android.Net.Http;
using Android.Webkit;
using Microsoft.Maui.Handlers;

namespace TreeGraph.Blazor.Maui.Platforms.Android;

/// <summary>
/// Android WebView 处理器：在调试构建中放行 Aspire 开发证书，
/// 使应用内登录页可以加载本机 Keycloak（Release 构建保持系统默认校验）。
/// </summary>
public sealed class DevWebViewHandler : WebViewHandler
{
    protected override void ConnectHandler(global::Android.Webkit.WebView platformView)
    {
        base.ConnectHandler(platformView);

        // WebView.WebViewClient 属性自 API 26 起提供；更低版本保持系统默认客户端。
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
            return;

        // 保留 MAUI 的 WebViewClient（Navigating 等事件依赖它），仅在其外层拦截 SSL 错误
        platformView.SetWebViewClient(new DevWebViewClient(platformView.WebViewClient));
    }

    private sealed class DevWebViewClient : WebViewClient
    {
        private readonly WebViewClient? _inner;

        public DevWebViewClient(WebViewClient? inner) => _inner = inner;

        public override bool ShouldOverrideUrlLoading(
            global::Android.Webkit.WebView? view,
            IWebResourceRequest? request)
            => _inner?.ShouldOverrideUrlLoading(view, request) ?? false;

        public override void OnPageStarted(
            global::Android.Webkit.WebView? view,
            string? url,
            global::Android.Graphics.Bitmap? favicon)
            => _inner?.OnPageStarted(view, url, favicon);

        public override void OnPageFinished(global::Android.Webkit.WebView? view, string? url)
            => _inner?.OnPageFinished(view, url);

        public override void OnReceivedSslError(
            global::Android.Webkit.WebView? view,
            SslErrorHandler? handler,
            SslError? error)
        {
#if DEBUG
            handler?.Proceed();
#else
            base.OnReceivedSslError(view, handler, error);
#endif
        }
    }
}
