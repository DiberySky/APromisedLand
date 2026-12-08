using Microsoft.AspNetCore.Components.Authorization;

namespace TreeGraph.Blazor.Maui.Infrastructure.Identity;

public sealed class MauiAuthenticationStateProvider : AuthenticationStateProvider, IDisposable
{
    private readonly MauiOidcSession _session;

    public MauiAuthenticationStateProvider(MauiOidcSession session)
    {
        _session = session;
        _session.AuthenticationChanged += OnAuthenticationChanged;
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync()
        => Task.FromResult(_session.CurrentAuthenticationState);

    private void OnAuthenticationChanged()
        => NotifyAuthenticationStateChanged(Task.FromResult(_session.CurrentAuthenticationState));

    public void Dispose() => _session.AuthenticationChanged -= OnAuthenticationChanged;
}
