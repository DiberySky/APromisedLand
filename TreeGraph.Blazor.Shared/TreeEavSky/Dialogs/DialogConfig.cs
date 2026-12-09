using MudBlazor;

namespace TreeGraph.Blazor.Shared.TreeEavSky.Dialogs;
/// <summary>
/// 对话框配置选项
/// </summary>
public class DialogConfig
{
    /// <summary>对话框最大宽度</summary>
    public MaxWidth MaxWidth { get; set; } = MaxWidth.Small;

    /// <summary>是否显示关闭按钮</summary>
    public bool CloseButton { get; set; } = false;

    /// <summary>点击背景是否关闭</summary>
    public bool BackdropClick { get; set; } = false;

    /// <summary>是否全屏</summary>
    public bool FullScreen { get; set; } = false;

    /// <summary>是否全宽</summary>
    public bool FullWidth { get; set; } = true;

    /// <summary>位置</summary>
    public DialogPosition Position { get; set; } = DialogPosition.TopCenter;

    /// <summary>
    /// 转换为 MudBlazor 原生 DialogOptions。
    /// 全屏时强制 MaxWidth = MaxWidth.False，否则对话框打开时顶部留空、需手动点最大化才铺满。
    /// </summary>
    public DialogOptions ToDialogOptions()
    {
        return new DialogOptions
        {
            MaxWidth = FullScreen ? MaxWidth.False : MaxWidth,
            CloseButton = CloseButton,
            BackdropClick = BackdropClick,
            FullScreen = FullScreen,
            FullWidth = FullWidth,
            Position = FullScreen ? DialogPosition.Center : Position,
        };
    }
}
