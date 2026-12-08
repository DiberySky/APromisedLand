using Microsoft.AspNetCore.Components;
using TreeGraph.Blazor.Maui.Infrastructure.Identity;

namespace TreeGraph.Blazor.Infrastructure.Admin;

/// <summary>
/// MAUI 端 <see cref="IAdminApiSession"/>：管理 API 返回 428（需要重新认证）时，
/// 委托 <see cref="MauiOidcSession"/> 在应用内 WebView 发起交互式重新认证，再跳回原页面。
/// </summary>
public sealed class MauiAdminApiSession(
    MauiOidcSession session,
    NavigationManager navigation) : IAdminApiSession
{
    public async Task BeginStepUpLoginAsync(string returnUrl, bool forceReauthentication = true)
    {
        var target = await session.LoginAsync(returnUrl, forceReauthentication);
        navigation.NavigateTo(target);
    }
}
