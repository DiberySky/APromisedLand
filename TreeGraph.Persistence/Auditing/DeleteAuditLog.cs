namespace TreeGraph.Persistence.Auditing;

/// <summary>
/// 通用删除审计（与业务删除同事务提交）。
/// 只记录实体类型与主键，不记录字段内容，避免审计表泄露业务数据。
/// </summary>
public class DeleteAuditLog
{
    public string AuditId { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string EntityKey { get; set; } = "";
    public string DeletedBy { get; set; } = "";
    public DateTimeOffset DeletedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? ClientIp { get; set; }
    public string? RequestPath { get; set; }
    public string? TraceId { get; set; }
}
