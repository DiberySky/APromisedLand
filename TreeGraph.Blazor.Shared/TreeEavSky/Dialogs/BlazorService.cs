using MudBlazor;

namespace TreeGraph.Blazor.Shared.TreeEavSky.Dialogs;
/// <summary>
/// TreeEavSky 对话框默认选项承载（精简自源 BlazorService，仅保留 TreeEavSky 闭包使用的成员）。
/// 树工作区已改为真实路由（见 <see cref="TreeRoutes"/>），本类不再负责弹出树页面。
/// </summary>
public class BlazorService
{
    public DialogOptions DialogOptions { get; set; } = new DialogOptions
    {
        CloseButton = false,
        FullWidth = true,
        MaxWidth = MaxWidth.Small,
        BackdropClick = false,
        Position = DialogPosition.TopCenter,
    };
}
