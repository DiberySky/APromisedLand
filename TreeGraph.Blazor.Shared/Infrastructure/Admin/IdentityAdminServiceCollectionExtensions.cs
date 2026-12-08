using Microsoft.Extensions.DependencyInjection;
using TreeGraph.Blazor.Infrastructure.Identity;
using TreeGraph.Shared.Identity.Admin;

namespace TreeGraph.Blazor.Infrastructure.Admin;

/// <summary>
/// 身份管理相关服务的共享注册。HttpClient 的 BaseAddress 与 Bearer 处理器由各端自行配置
/// （<c>AddHttpClient&lt;IdentityAdminApiClient&gt;(...)</c>），本扩展只负责把 17 个 admin 服务
/// 接口映射到同一个 <see cref="IdentityAdminApiClient"/> 单例解析，并注册 <see cref="StepUpGuard"/>。
/// </summary>
public static class IdentityAdminServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityAdminServiceInterfaces(this IServiceCollection services)
    {
        // IdentityAdminApiClient 由各端通过 AddHttpClient<IdentityAdminApiClient>(...) 注册为 transient
        // typed client，这里不再重复注册它本身（否则自引用 factory 会覆盖 typed client 导致递归解析卡死）。
        services.AddScoped<IUsersAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IDashboardAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IGroupsAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IRolesAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IClientsAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IClientScopesAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IIdentityProvidersAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IFederationAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IAuthFlowsAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IRealmSettingsAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IRealmKeysAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IOrganizationsAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IEventsAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<ISessionsAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IClientLogoutAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IExportAdminService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<IAdminAuditQueryService>(sp => sp.GetRequiredService<IdentityAdminApiClient>());
        services.AddScoped<StepUpGuard>();
        return services;
    }
}
