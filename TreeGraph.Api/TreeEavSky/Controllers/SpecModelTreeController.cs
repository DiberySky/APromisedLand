using Microsoft.AspNetCore.Mvc;
using TreeGraph.Api.TreeEavSky.Services;
using TreeGraph.Shared.TreeEavSky.Entities;

namespace TreeGraph.Api.TreeEavSky.Controllers;

/// <summary>
/// 规格型号树 API：路由 /SpecModelTree
/// </summary>
[ApiController]
[Route("[controller]")]
public class SpecModelTreeController(
    ITreeService<SpecModelTree> treeService,
    ILogger<SpecModelTreeController> logger)
    : TreeControllerBase<SpecModelTree>(treeService, logger)
{
}
