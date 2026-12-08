namespace TreeGraph.Blazor.Infrastructure.Identity;

/// <summary>
/// 与 WASM 侧保持一致：客户端不判断认证新鲜度，管理 API 对高危操作返回 428 时
/// 由 IdentityAdminApiClient 统一发起重新认证。此处仅为页面注入的占位实现。
/// </summary>
public sealed class StepUpGuard
{
    public Task<bool> EnsureFreshAsync(
        string action,
        string returnUrl,
        string? payload = null,
        CancellationToken ct = default)
        => Task.FromResult(true);
}
