using Microsoft.AspNetCore.Mvc;
using TreeGraph.Api.TreeEavSky.Services;
using TreeGraph.Shared.TreeEavSky.Entities;

namespace TreeGraph.Api.TreeEavSky.Controllers;

/// <summary>
/// 信息树 API：路由 /InfoTree（多根独立树，根节点列表由用户维护）
/// </summary>
[ApiController]
[Route("[controller]")]
public class InfoTreeController(
    ITreeService<InfoTree> treeService,
    ILogger<InfoTreeController> logger)
    : TreeControllerBase<InfoTree>(treeService, logger)
{
}
