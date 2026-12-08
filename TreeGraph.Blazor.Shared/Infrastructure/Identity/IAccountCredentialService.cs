namespace TreeGraph.Blazor.Infrastructure.Identity;

/// <summary>
/// 修改当前登录用户密码的抽象（调 Keycloak Account REST API）。
/// 页面不直接依赖平台 session / runtime config，由各端实现提供 token 与 authority。
/// </summary>
public interface IAccountCredentialService
{
    Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default);
}
