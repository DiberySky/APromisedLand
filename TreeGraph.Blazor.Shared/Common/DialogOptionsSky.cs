using MudBlazor;

namespace TreeGraph.Blazor.Shared.Common;

/// <summary>
/// 对话框选项工厂：封装常用打开参数，避免各调用点重复手写并踩坑。
/// </summary>
public static class DialogOptionsSky
{
    /// <summary>
    /// 全屏对话框选项（对齐 FilePreviewDialog 的全屏打开参数）。
    /// 关键点：MaxWidth = MaxWidth.False 解除最大宽度约束，否则打开时顶部会留空。
    /// </summary>
    public static DialogOptions FullScreen()
        => new()
        {
            FullScreen = true,
            FullWidth = true,
            MaxWidth = MaxWidth.False,
            Position = DialogPosition.Center,
            BackdropClick = false
        };
}
