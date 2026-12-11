using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Storage;
using MudBlazor;
using MudBlazor.Services;
#if ANDROID
using Microsoft.AspNetCore.Components.WebView.Maui;
#endif
using TreeGraph.Blazor.Maui;
using TreeGraph.Blazor.Maui.Infrastructure;
using TreeGraph.Blazor.Maui.MediaCapture;
using TreeGraph.Blazor.Maui.Infrastructure.Identity;
using TreeGraph.Blazor.Shared.NodeEavSky.Services;
using TreeGraph.Blazor.Shared.LineSky.Services;
using TreeGraph.Blazor.Shared.EdgeSky.Services;
using TreeGraph.Blazor.Shared.MafWfSky.Extensions;
using TreeGraph.Blazor.Shared.SpaceNodeSky.Services;
using TreeGraph.Blazor.Shared.SpaceSky.Services;
using TreeGraph.Blazor.Shared.Dialogs;
using TreeGraph.Blazor.Shared.Platform;
using TreeGraph.Blazor.Shared.FileStorageSky;
using TreeGraph.Blazor.Shared.FileStorageSky.Services;
using TreeGraph.Blazor.Shared.MediaCapture;
using TreeGraph.Blazor.Shared.TreeEavSky.Extensions;
using TreeGraph.Blazor.Shared.TreeEavSky.Services;
using TreeGraph.Shared.Identity;
using TreeGraph.Shared.Identity.Admin;
using TreeGraph.Shared.TreeEavSky.Entities;
using TreeGraph.Blazor.Infrastructure.Admin;
using TreeGraph.Blazor.Infrastructure.Identity;
#if DEBUG
using TreeGraph.Blazor.Shared.Common.Dev;
#endif

namespace TreeGraph.Blazor.Maui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts => { fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"); });
        
        builder.AddServiceDefaults();
        
        builder.Services.AddMauiBlazorWebView();

#if ANDROID
        // 替换 BlazorWebView 默认 WebChromeClient：支持 navigator.geolocation（定位授权）
        // 并保留文件选择（InputFile）能力
        builder.ConfigureMauiHandlers(handlers =>
        {
            handlers.AddHandler<IBlazorWebView, CustomBlazorWebViewHandler>();
        });
#endif

        builder.Services.AddMudServices(config =>
        {
            // 信息提示统一显示在左上角
            config.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.TopLeft;
        });

        // 用 MAUI 实现覆盖 Web 平台检测（TryAdd 语义）
        builder.Services.AddSingleton<IPlatformContext, MauiPlatformContext>();
        builder.Services.AddTreeGraphDialogs();
#if ANDROID
        // Android WebView 不处理 Blob / <a download> 下载，由宿主原生保存到公共 Downloads 目录
        builder.Services.AddSingleton<IPlatformFileDownloader, Platforms.Android.AndroidFileDownloader>();
#endif

        // ★ 身份认证（Keycloak 公共客户端 + PKCE）
        //   - authority 经 Aspire 服务发现注入（services:keycloak:http:0）；脱离 Aspire 时回退 localhost:8323。
        //   - 登录统一走应用内 WebView 承载 Keycloak 页，不跳转系统浏览器。
        var keycloakBase = builder.Configuration["services:keycloak:http:0"];
        builder.Services.AddSingleton(new MauiOidcOptions
        {
            Authority = string.IsNullOrWhiteSpace(keycloakBase)
                ? "https://localhost:8323/realms/apromisedland"
                : keycloakBase.TrimEnd('/') + "/realms/apromisedland"
        });
        builder.Services.AddSingleton(SecureStorage.Default);
        builder.Services.AddSingleton<IInteractiveBrowser, InAppWebViewBrowser>();
#if ANDROID
        // 调试构建放行 Aspire 开发证书，应用内登录页才能加载本机 Keycloak
        builder.ConfigureMauiHandlers(handlers =>
            handlers.AddHandler<Microsoft.Maui.Controls.WebView,
                TreeGraph.Blazor.Maui.Platforms.Android.DevWebViewHandler>());
#endif
        builder.Services.AddSingleton<MauiOidcSession>();
        builder.Services.AddTransient<MauiBearerHandler>();
        builder.Services.AddScoped<AuthenticationStateProvider, MauiAuthenticationStateProvider>();
        builder.Services.AddCascadingAuthenticationState();
        builder.Services.AddAuthorizationCore(options =>
        {
            options.AddPolicy(IdentityConstants.AdminOnlyPolicy, policy =>
                policy.RequireRole(IdentityRoles.Superuser, IdentityRoles.Admin, "app_admin"));
            options.AddPolicy(IdentityConstants.SuperuserOnlyPolicy, policy =>
                policy.RequireRole(IdentityRoles.Superuser));
        });
        builder.Services.AddHttpClient("oidc")
            .ConfigurePrimaryHttpMessageHandler(() =>
            {
#if DEBUG
                // Android 模拟器不信任 Aspire 开发证书；仅 Debug 放行，便于本地联调 Keycloak。
                if (OperatingSystem.IsAndroid())
                    return new HttpClientHandler
                    {
                        ServerCertificateCustomValidationCallback =
                            HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
                    };
#endif
                return new HttpClientHandler();
            });

        // ★ TreeSky 树组件库（BlazorService/MessageService/TreeNodeDialogService/导航/泛型树 API 客户端 + MudExtensions）
        //   named HttpClient 指向 treegrapheavapi（Aspire 服务发现），写操作统一 NonIdempotentResilience。
        builder.Services.AddTreeEavSky(
            configureClient: client =>
            {
                client.BaseAddress = new Uri("https+http://treegrapheavapi");
            },
            configureClientBuilder: httpBuilder => httpBuilder
                .AddHttpMessageHandler<MauiBearerHandler>()
                .AddStandardResilienceHandler(NonIdempotentResilience.Configure));

        // ★ 泛型树组件读操作适配器（ITreeClientService<T>）：包装 TreeApiClient<T>，
        //   添加排序逻辑与 UI 属性，供 TreeEavSky.razor / TreeDialogPageSky.razor / TreeNodePickDialog.razor 注入。
        builder.Services.AddScoped<ITreeClientService<UnitTree>, UnitTreeClientService>();
        builder.Services.AddScoped<ITreeClientService<CategoryTree>, CategoryTreeClientService>();
        builder.Services.AddScoped<ITreeClientService<KnowledgeTree>, KnowledgeTreeClientService>();
        builder.Services.AddScoped<ITreeClientService<SpaceTree>, SpaceTreeClientService>();
        builder.Services.AddScoped<ITreeClientService<EavTree>, EavTreeClientService>();
        builder.Services.AddScoped<ITreeClientService<DeptTree>, DeptTreeClientService>();
        builder.Services.AddScoped<ITreeClientService<SpecModelTree>, SpecModelTreeClientService>();

        // ★ NodeEav 业务页面依赖
        //   通过 Aspire 服务发现访问 treegrapheavapi：
        //     - AppHost 端 WithReference(treegrapheavapi) 注入 services__treegrapheavapi__http__0
        //     - 客户端 AddServiceDefaults() 中的 AddServiceDiscovery() 识别该变量
        //     - BaseAddress 使用逻辑名 https+http://treegrapheavapi（非硬编码端口）
        //   弹性策略与 TreeSky 客户端保持一致（NonIdempotentResilience）。
        builder.Services.AddSingleton<IEavFieldValidator, EavFieldValidator>();
        builder.Services.AddScoped<EntityTypeDisplayService>();
        builder.Services
            .AddHttpClient("treegrapheavapi", client =>
            {
                client.BaseAddress = new Uri("https+http://treegrapheavapi");
            })
            .AddHttpMessageHandler<MauiBearerHandler>()
            .AddStandardResilienceHandler(NonIdempotentResilience.Configure);
        builder.Services
            .AddHttpClient("treegraphsyncservices", client =>
            {
                client.BaseAddress = new Uri("https+http://treegraphsyncservices");
            })
            .AddHttpMessageHandler<MauiBearerHandler>()
            .AddStandardResilienceHandler(NonIdempotentResilience.Configure);
        builder.Services.AddTransient(sp =>
        {
            var factory = sp.GetRequiredService<IHttpClientFactory>();
            return new EavApiClient(
                factory.CreateClient("treegrapheavapi"),
                factory.CreateClient("treegraphsyncservices"),
                sp.GetRequiredService<ILogger<EavApiClient>>());
        });

        // ★ LineSky 客户端：与 EavApiClient 同一后端、同款弹性策略。
        builder.Services
            .AddHttpClient<LineApiClient>(client =>
            {
                client.BaseAddress = new Uri("https+http://treegrapheavapi");
            })
            .AddHttpMessageHandler<MauiBearerHandler>()
            .AddStandardResilienceHandler(NonIdempotentResilience.Configure);

        // ★ LineSky 线路实体 CRUD 客户端（/api/Lines）：语义搜索 → 打开线路。
        builder.Services
            .AddHttpClient<LineManageApiClient>(client =>
            {
                client.BaseAddress = new Uri("https+http://treegrapheavapi");
            })
            .AddHttpMessageHandler<MauiBearerHandler>()
            .AddStandardResilienceHandler(NonIdempotentResilience.Configure);

        // ★ LineSky 线路节点 CRUD 客户端（/api/LineNode）：语义搜索 → 打开节点内容。
        builder.Services
            .AddHttpClient<LineNodeManageApiClient>(client =>
            {
                client.BaseAddress = new Uri("https+http://treegrapheavapi");
            })
            .AddHttpMessageHandler<MauiBearerHandler>()
            .AddStandardResilienceHandler(NonIdempotentResilience.Configure);

        // ★ SpaceSky 空间 CRUD 客户端（/Space）：与 EavApiClient 同款服务发现与弹性策略。
        builder.Services
            .AddHttpClient<SpaceApiClient>(client =>
            {
                client.BaseAddress = new Uri("https+http://treegrapheavapi");
            })
            .AddHttpMessageHandler<MauiBearerHandler>()
            .AddStandardResilienceHandler(NonIdempotentResilience.Configure);

        // ★ SpaceNodeSky 空间节点 CRUD 客户端（api/spaces/{id}/nodes）：语义搜索 → 打开节点内容。
        builder.Services
            .AddHttpClient<SpaceNodeApiClient>(client =>
            {
                client.BaseAddress = new Uri("https+http://treegrapheavapi");
            })
            .AddHttpMessageHandler<MauiBearerHandler>()
            .AddStandardResilienceHandler(NonIdempotentResilience.Configure);

        // ★ EdgeSky 边/关系客户端（api/spaces/{spaceId}/edge/types）：
        //   NodeRelationBindingsSky、线路对话框等节点详情组件注入；与 EavApiClient 同款服务发现与弹性策略。
        builder.Services
            .AddHttpClient<EdgeApiClient>(client =>
            {
                client.BaseAddress = new Uri("https+http://treegrapheavapi");
            })
            .AddHttpMessageHandler<MauiBearerHandler>()
            .AddStandardResilienceHandler(NonIdempotentResilience.Configure);

        // ★ MafWfSky 智能体工作流客户端（Graph Agent 对话 / 语义搜索 / Writer-Critic）。
        builder.Services.AddMafWfSky(
            configureClientBuilder: http => http.AddHttpMessageHandler<MauiBearerHandler>());

        // ★ FileStorageSky 文件存储客户端（EAV file 属性上传/下载）。
        //   BaseAddress 走 Aspire 服务发现（treegraphfilestorageapi）；Android 经 adb reverse 可达。
        //   后端全局 RequireAuthorization，故挂 MauiBearerHandler 附带访问令牌。
        builder.Services.AddSingleton(new FileStorageSkyOptions { UploadsPath = "Uploads", FilesPath = "Files" });
        builder.Services.AddHttpClient<IFileStorageClient, FileStorageApiClient>(client =>
            {
                client.BaseAddress = new Uri("https+http://treegraphfilestorageapi");
            })
            .AddHttpMessageHandler<MauiBearerHandler>();

        // ★ 拍照/录像采集与待上传补传（Android/Windows 启用，iOS 本轮不配置）。
        builder.Services.AddSingleton<PendingMediaUploadStore>();
        builder.Services.AddScoped<IMediaCaptureService, MauiMediaCaptureService>();
        builder.Services.AddScoped<IPendingMediaUploadService, PendingMediaUploadService>();

        // ★ 身份管理（IdentityAdmin.Api）：admin 页面注入的 16 个 I*AdminService + actor 访问器 + step-up 守卫。
        //   BaseAddress 走 Aspire 服务发现（treegraphidentityadminapi，端口 5785）；Android 经 adb reverse 可达。
        builder.Services.AddHttpClient<IdentityAdminApiClient>(client =>
            {
                client.BaseAddress = new Uri("https+http://treegraphidentityadminapi");
            })
            .AddHttpMessageHandler<MauiBearerHandler>();
        builder.Services.AddScoped<IAdminActorAccessor, MauiAdminActorAccessor>();
        builder.Services.AddScoped<IAdminApiSession, MauiAdminApiSession>();
        builder.Services.AddScoped<IAccountCredentialService, MauiAccountCredentialService>();
        // 16 个 I*AdminService 接口映射 + StepUpGuard 统一由 Shared 扩展注册
        builder.Services.AddIdentityAdminServiceInterfaces();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();

        // 弹窗源文件定位（DEBUG 专用）：装饰 IDialogService，DialogSky 等对话框标题栏 DevDialogSourceButton 据此反查 .razor 文件
        builder.Services.AddDialogSourceTracker();
#endif

        return builder.Build();
    }
}