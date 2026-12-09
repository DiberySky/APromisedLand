using Android.App;
using Android.Content.PM;
using Android.OS;
using AndroidX.Activity;
using AndroidX.Core.View;
using Microsoft.Extensions.DependencyInjection;
using TreeGraph.Blazor.Shared.Dialogs;

namespace TreeGraph.Blazor.Maui;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true,
    WindowSoftInputMode = Android.Views.SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Activity 特性上的 WindowSoftInputMode 会被 MAUI 宿主运行时覆盖为 adjustPan
        // （dumpsys 实测 sim={adjust=pan}），软键盘弹出时 WebView 视口不收缩，
        // 位于屏幕下半部的输入框会被键盘遮挡。base.OnCreate 前后各设一次（MAUI 在
        // base.OnCreate 中会重写该模式），强制走 AdjustResize。
        Window!.SetSoftInputMode(Android.Views.SoftInput.AdjustResize);

        base.OnCreate(savedInstanceState);

        // 退出 .NET MAUI 默认 edge-to-edge：实测（Pixel 7 / API 33）BlazorWebView 会铺满
        // 整个窗口，而 WebView 内 CSS env(safe-area-inset-*) 取不到值（insets 被宿主根
        // 布局消费），导致全屏对话框（手机端 MudDialog 最大化形态）标题栏被不透明
        // 状态栏（@color/colorPrimaryDark）物理遮挡、标题按钮无法点按。
        // 退回经典 fitsSystemWindows：状态栏保留不透明占位，WebView 从状态栏下方开始
        // 布局，AdjustResize 也继续按经典路径工作。
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            // WindowCompat 内部按 API 级别分发，避免直接调用带平台注解的
            // Window.SetDecorFitsSystemWindows（API 30+ 且 API 35 起标记过时）。
            WindowCompat.SetDecorFitsSystemWindows(Window!, true);
        }

        Window!.SetSoftInputMode(Android.Views.SoftInput.AdjustResize);

        // 定位运行时权限（危险权限，Android 6+ 必须运行时申请）：
        // 位置字段「获取当前位置」/ 地图选点初始中心 / 导航起点依赖 WebView 定位，
        // WebView 侧授权由 GeolocationWebChromeClient 按 App 权限放行。
        if (CheckSelfPermission(Android.Manifest.Permission.AccessFineLocation!)
                != Permission.Granted)
        {
            RequestPermissions(
                new[]
                {
                    Android.Manifest.Permission.AccessFineLocation!,
                    Android.Manifest.Permission.AccessCoarseLocation!
                },
                requestCode: 1001);
        }

        // 物理返回键：当前 MAUI 版本默认直接 moveTaskToBack，不会自动走 BlazorWebView 的
        // 浏览器历史。经 OnBackPressedDispatcher 挂一个回调（API33+ 非过时路径），
        // 统一查询进程内 DialogBackRegistry：
        //   有对话框或工作区路由页 → 关闭栈顶对话框 / 返回工作区来源页；
        //   无返回处理器           → 禁用本回调后转发给调度器，执行系统默认（退到桌面）。
        OnBackPressedDispatcher.AddCallback(this, new DialogBackCallback(this));
    }

    /// <summary>
    /// 物理返回键最优先拦截。
    /// WebView 获得焦点时会自行消费 KEYCODE_BACK 做历史后退，跳过了 OnBackPressedDispatcher；
    /// 因此在 Activity 的按键分发入口先查询 .NET 返回栈，由栈顶处理器消费本次返回。
    /// 手势返回仍走 OnBackPressedDispatcher（见 OnCreate 注册的回调）。
    /// </summary>
    public override bool DispatchKeyEvent(Android.Views.KeyEvent? e)
    {
        if (e is { KeyCode: Android.Views.Keycode.Back }
            && e.Action == Android.Views.KeyEventActions.Up
            && TryHandleBack())
        {
            return true;
        }

        return base.DispatchKeyEvent(e);
    }

    /// <summary>由栈顶处理器消费返回；没有已注册的对话框或工作区页时返回 false。</summary>
    internal bool TryHandleBack()
    {
        var registry = Microsoft.Maui.IPlatformApplication.Current?.Services
            ?.GetService<DialogBackRegistry>();

        return registry?.TryCloseTop() == true;
    }

    private sealed class DialogBackCallback : OnBackPressedCallback
    {
        private readonly MainActivity _activity;

        public DialogBackCallback(MainActivity activity) : base(enabled: true)
        {
            _activity = activity;
        }

        public override void HandleOnBackPressed()
        {
            if (_activity.TryHandleBack())
            {
                return;
            }

            InvokeDefaultBack();
        }

        private void InvokeDefaultBack()
        {
            // 暂时禁用自身再转发，调度器才会继续走到系统默认（退到桌面等）
            Enabled = false;
            try
            {
                _activity.OnBackPressedDispatcher.OnBackPressed();
            }
            finally
            {
                Enabled = true;
            }
        }
    }
}
