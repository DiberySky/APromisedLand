namespace TreeGraph.Persistence.Auditing;

/// <summary>
/// 删除审计所需的请求上下文（由宿主实现）。
/// 无 HTTP 上下文的后台任务返回空值即可，审计仍会落库（操作人记为 system）。
/// </summary>
public interface IDeleteAuditContext
{
    /// <summary>操作人（用户名或用户 Id）。</summary>
    string? Actor { get; }

    /// <summary>客户端 IP。</summary>
    string? ClientIp { get; }

    /// <summary>请求路径。</summary>
    string? RequestPath { get; }

    /// <summary>请求追踪标识。</summary>
    string? TraceId { get; }
}
