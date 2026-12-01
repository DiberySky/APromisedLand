using TreeGraph.Persistence.Auditing;
using TreeGraph.Shared.Identity;

namespace TreeGraph.Api.Infrastructure;

/// <summary>从当前 HTTP 请求提取删除审计上下文。</summary>
public sealed class HttpDeleteAuditContext : IDeleteAuditContext
{
    private readonly IHttpContextAccessor _accessor;
    private readonly ICurrentUser _currentUser;

    public HttpDeleteAuditContext(IHttpContextAccessor accessor, ICurrentUser currentUser)
    {
        _accessor = accessor;
        _currentUser = currentUser;
    }

    public string? Actor => _currentUser.UserName
        ?? (string.IsNullOrWhiteSpace(_currentUser.UserId) ? null : _currentUser.UserId);

    public string? ClientIp => _accessor.HttpContext?.Connection?.RemoteIpAddress?.ToString();

    public string? RequestPath => _accessor.HttpContext?.Request?.Path.Value;

    public string? TraceId => _accessor.HttpContext?.TraceIdentifier;
}
