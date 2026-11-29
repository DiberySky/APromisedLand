namespace TreeGraph.Shared.AdminSky.Models;

/// <summary>
/// 系统初始化（企业名称）读写模型。
/// 企业名称写入部门树唯一根节点；空间与部门树相互独立，不再与空间名称联动。
/// </summary>
public class OrganizationSetupDto
{
    /// <summary>企业/组织名称（写入部门树唯一根节点）。</summary>
    public string EnterpriseName { get; set; } = "";

    /// <summary>当前部门树根 Id（null = 尚未创建）。</summary>
    public string? DeptRootId { get; set; }

    /// <summary>是否已完成初始化（部门树已存在根节点）。</summary>
    public bool Initialized { get; set; }
}
