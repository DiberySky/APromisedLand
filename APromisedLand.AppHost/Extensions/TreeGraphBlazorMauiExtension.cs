using System.Diagnostics;
using System.Text.RegularExpressions;
using Aspire.Hosting.ApplicationModel;

namespace APromisedLand.AppHost.Extensions;

/// <summary>
/// TreeGraph MAUI 客户端的 Aspire 编排扩展。
///
/// 设计要点：
///   1. 按宿主平台选择默认设备：
///      - Windows 宿主 → AddWindowsDevice()（对应 csproj 中的 net10.0-windows10.0.19041.0 TFM）
///      - 非 Windows 宿主（macOS/Linux）→ AddAndroidEmulator()
///        （csproj 中 Windows TFM 仅在 Windows 主机上包含，macOS 上调用 AddWindowsDevice 会失败）
///
///   2. 注入服务发现引用：
///      WithReference(treegrapheavapi) 会让 Aspire 向 MAUI 进程注入
///        services__treegrapheavapi__http__0=http://127.0.0.1:<port>
///      客户端 AddServiceDefaults() 中的 AddServiceDiscovery() 识别该变量，
///      使 MauiProgram 里的 client.BaseAddress = http://treegrapheavapi 能正确解析。
///
///   3. OTLP 导出：WithOtlpExporter() 注入 OTEL_EXPORTER_OTLP_ENDPOINT，
///      由 APromisedLand.MauiServiceDefaults/Extensions.cs 中的 AddOpenTelemetryExporters 消费。
/// </summary>
public static class TreeGraphBlazorMauiExtension
{
    public static IDistributedApplicationBuilder AddTreeGraphBlazorMaui(
        this IDistributedApplicationBuilder builder,
        AppHostResourceContext resourceContext)
    {
        resourceContext.TreeGraphBlazorMauiSky = builder.AddMauiProject(
            "TreeGraphBlazorMaui",
            "../TreeGraph.Blazor.Maui/TreeGraph.Blazor.Maui.csproj");

        if (OperatingSystem.IsWindows())
        {
            // ── Windows 宿主：桌面 MAUI 目标 ──
            var winDevice = resourceContext.TreeGraphBlazorMauiSky.AddWindowsDevice();
            WireDevice(winDevice, resourceContext);

            // ── Windows 宿主同时挂 Android 模拟器，便于桌面/移动端并行联调 ──
            var androidDevice = resourceContext.TreeGraphBlazorMauiSky.AddAndroidEmulator();
            WireDevice(androidDevice, resourceContext);

            // AddAndroidEmulator 只设置 -p:AdbTarget，不会启动模拟器、也不建立 adb reverse。
            // 在用户点击 Start 后、部署前完成这两件事，避免资源在无设备时空跑。
            builder.Eventing.Subscribe<BeforeResourceStartedEvent>(
                androidDevice.Resource,
                (_, ct) => EnsureAndroidEmulatorReadyAsync(resourceContext, ct));
        }
        else
        {
            // ── macOS / Linux 宿主：Android 模拟器 ──
            // Windows TFM 未包含在 csproj（Condition="IsOSPlatform('windows')"），
            // 因此不能在此分支调用 AddWindowsDevice()。
            var androidDevice = resourceContext.TreeGraphBlazorMauiSky.AddAndroidEmulator();
            WireDevice(androidDevice, resourceContext);
        }

        return builder;

        // ★ 统一注入 EAV API 引用 + OTLP，避免 Windows / Android 分支重复；
        //   新增 iOS / MacCatalyst 分支时只需一行 WireDevice(...)。
        static void WireDevice<T>(
            IResourceBuilder<T> device,
            AppHostResourceContext ctx) where T : IResourceWithEnvironment
        {
            // ★ EAV API 服务发现引用
            //   WithReference(treegrapheavapi) 注入 services__treegrapheavapi__http__0；
            //   Android 模拟器内的 localhost 指向设备自身，需由 EnsureAndroidEmulatorReadyAsync
            //   建立 adb reverse（Aspire 不会自动做），服务发现变量才能在模拟器内生效。
            if (ctx.TreeGraphEavApi is not null)
                device.WithReference(ctx.TreeGraphEavApi);
            if (ctx.TreeGraphSyncServices is not null)
                device.WithReference(ctx.TreeGraphSyncServices);

            // ★ MAF 工作流 API 服务发现引用（智能体工作流菜单：Graph Agent / 语义搜索 / Writer-Critic）
            if (ctx.TreeGraphMafWfApi is not null)
                device.WithReference(ctx.TreeGraphMafWfApi);

            // ★ 文件存储 API 服务发现引用（EAV file 属性上传/下载）。
            if (ctx.TreeGraphFileStorageApi is not null)
                device.WithReference(ctx.TreeGraphFileStorageApi);

            // ★ 身份管理 API 服务发现引用（身份管理菜单：用户/角色/客户端/Realm 等）。
            if (ctx.TreeGraphIdentityAdminApi is not null)
                device.WithReference(ctx.TreeGraphIdentityAdminApi);

            // ★ Keycloak 服务发现引用：
            //   - Windows 直连 http://localhost:8323；
            //   - Android 模拟器经 adb reverse 同样以 localhost 访问，issuer 与 API 保持一致。
            //   - Development 下 realm 的 sslRequired 放宽为 none（见 IdentityAdmin 引导）。
            if (ctx.Keycloak is not null)
                device.WithReference(ctx.Keycloak);

            // ★ OTLP 导出
            //   默认 WithOtlpExporter() 会注入宿主的 OTLP endpoint（http://127.0.0.1:...），
            //   Android 模拟器同样经 adb reverse 可达；若模拟器跨设备不可达，
            //   可改用 WithOtlpDevTunnel()（需 PublicDevTunnel 资源）。
            device.WithOtlpExporter();
            // device.WithOtlpDevTunnel();

            // 身份认证（恢复时启用）
            // if (ctx.Keycloak is not null && ctx.PublicDevTunnel is not null)
            //     device.WithReference(ctx.Keycloak, ctx.PublicDevTunnel);
        }
    }

    // ── Android 模拟器启动 + 端口反向映射 ─────────────────────────────
    // AddAndroidEmulator 只设置 -p:AdbTarget，不会启动 AVD，也不会建立 adb reverse。
    // 因此在该资源 Start 前：启动（或复用）模拟器、等待开机、为引用端口建立 reverse。
    private static async Task EnsureAndroidEmulatorReadyAsync(
        AppHostResourceContext ctx,
        CancellationToken cancellationToken)
    {
        var sdkRoot = new[]
            {
                Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
                Environment.GetEnvironmentVariable("ANDROID_HOME"),
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Android", "Sdk")
            }
            .FirstOrDefault(path =>
                !string.IsNullOrWhiteSpace(path) &&
                File.Exists(Path.Combine(path, "emulator", "emulator.exe")));

        var emulatorPath = sdkRoot is null
            ? null
            : Path.Combine(sdkRoot, "emulator", "emulator.exe");
        var adbPath = sdkRoot is not null && File.Exists(Path.Combine(sdkRoot, "platform-tools", "adb.exe"))
            ? Path.Combine(sdkRoot, "platform-tools", "adb.exe")
            : "adb";

        if (!await HasOnlineAndroidDeviceAsync(adbPath, cancellationToken))
        {
            if (emulatorPath is null)
            {
                throw new InvalidOperationException(
                    "未找到 Android 模拟器：ANDROID_SDK_ROOT/ANDROID_HOME 下均缺少 emulator\\emulator.exe。");
            }

            var avds = (await RunProcessAsync(emulatorPath, ["-list-avds"], cancellationToken) ?? string.Empty)
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (avds.Length == 0)
            {
                throw new InvalidOperationException("未找到可用的 AVD，请先在 Android Studio 中创建模拟器。");
            }

            var startInfo = new ProcessStartInfo(emulatorPath) { UseShellExecute = false };
            startInfo.ArgumentList.Add("-avd");
            startInfo.ArgumentList.Add(avds[0]);
            startInfo.ArgumentList.Add("-no-snapshot-save");
            Process.Start(startInfo);

            var booted = false;
            for (var i = 0; i < 60 && !cancellationToken.IsCancellationRequested; i++)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
                var boot = await RunProcessAsync(
                    adbPath, ["shell", "getprop", "sys.boot_completed"], cancellationToken);
                if (boot?.Trim() == "1")
                {
                    booted = true;
                    break;
                }
            }

            if (!booted)
            {
                throw new TimeoutException("等待 Android 模拟器启动超时（5 分钟）。");
            }
        }

        // 建立 adb reverse：设备 localhost:<port> → 宿主 <port>，覆盖服务发现引用的端点。
        foreach (var resource in new IResource?[]
                 {
                     ctx.TreeGraphEavApi?.Resource,
                     ctx.TreeGraphSyncServices?.Resource,
                     ctx.TreeGraphMafWfApi?.Resource,
                     ctx.TreeGraphFileStorageApi?.Resource,
                     ctx.TreeGraphIdentityAdminApi?.Resource,
                     ctx.Keycloak?.Resource
                 })
        {
            if (resource is not IResourceWithEndpoints withEndpoints)
            {
                continue;
            }

            foreach (var endpoint in withEndpoints.GetEndpoints())
            {
                if (endpoint.EndpointAnnotation.AllocatedEndpoint is not { } allocated)
                {
                    continue;
                }

                await RunProcessAsync(
                    adbPath,
                    ["reverse", $"tcp:{allocated.Port}", $"tcp:{allocated.Port}"],
                    cancellationToken);
            }
        }
    }

    private static async Task<bool> HasOnlineAndroidDeviceAsync(string adbPath, CancellationToken cancellationToken)
    {
        var output = await RunProcessAsync(adbPath, ["devices"], cancellationToken) ?? string.Empty;
        return output
            .Split('\n')
            .Any(line => Regex.IsMatch(line.Trim(), @"^\S+\s+device$"));
    }

    private static async Task<string?> RunProcessAsync(
        string fileName,
        string[] arguments,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo);
        if (process is null)
        {
            return null;
        }

        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        _ = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return await output;
    }
}