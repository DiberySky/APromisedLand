using Microsoft.AspNetCore.Mvc;
using TreeGraph.Api.TreeEavSky.Services;
using TreeGraph.Shared.TreeEavSky.Entities;

namespace TreeGraph.Api.TreeEavSky.Controllers;

/// <summary>
/// 部门树 API：路由 /DeptTree
/// </summary>
[ApiController]
[Route("[controller]")]
public class DeptTreeController(
    ITreeService<DeptTree> treeService,
    ILogger<DeptTreeController> logger)
    : TreeControllerBase<DeptTree>(treeService, logger)
{
}
