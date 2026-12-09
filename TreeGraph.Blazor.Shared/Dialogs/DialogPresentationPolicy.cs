using MudBlazor;
using TreeGraph.Blazor.Shared.Platform;

namespace TreeGraph.Blazor.Shared.Dialogs;

/// <summary>
/// 唯一形态决策点：把「业务意图 + 设备形态」映射为呈现方式与 MudBlazor 打开选项。
/// 外壳与编排层共用同一份策略，避免两处判断不一致。
/// </summary>
public static class DialogPresentationPolicy
{
    /// <summary>解析呈现形态。平台未知时按桌面处理（SSR 首帧/测试环境）。</summary>
    public static DialogPresentation Resolve(IPlatformContext? platform, DialogIntent intent)
    {
        var isMobile = platform?.IsMobile == true;
        var isCompact = platform?.IsCompact == true;

        return intent switch
        {
            DialogIntent.Workspace => DialogPresentation.Route,
            DialogIntent.LongForm => isCompact ? DialogPresentation.Route : DialogPresentation.Card,
            _ => isMobile ? DialogPresentation.Sheet : DialogPresentation.Card,
        };
    }

    /// <summary>按呈现形态生成 MudBlazor 原生 DialogOptions。</summary>
    public static DialogOptions BuildOptions(DialogPresentation presentation)
        => presentation switch
        {
            DialogPresentation.Sheet => new DialogOptions
            {
                FullWidth = true,
                MaxWidth = MaxWidth.False,
                Position = DialogPosition.BottomCenter,
                BackdropClick = false,
            },
            DialogPresentation.FullScreen => new DialogOptions
            {
                FullScreen = true,
                FullWidth = true,
                MaxWidth = MaxWidth.False,
                Position = DialogPosition.Center,
                BackdropClick = false,
            },
            _ => new DialogOptions
            {
                FullWidth = true,
                MaxWidth = MaxWidth.Small,
                Position = DialogPosition.TopCenter,
                BackdropClick = false,
            },
        };
}
