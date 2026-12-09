using MudBlazor;
using TreeGraph.Blazor.Shared.TreeEavSky.Dialogs;
using Xunit;

namespace TreeGraph.Blazor.Shared.Tests.TreeEavSky;

/// <summary>
/// DialogConfig.ToDialogOptions 位置传递回归测试。
///
/// 背景：DialogConfig.Position 需正确映射到 MudBlazor 原生 DialogOptions.Position，
/// 否则对话框会按默认方式居中/顶部显示。
/// </summary>
public class DialogConfigPositionTests
{
    [Fact]
    public void ToDialogOptions_Position_ReachesMudBlazorOptions()
    {
        var options = new DialogConfig { MaxWidth = MaxWidth.Medium }.ToDialogOptions();

        Assert.Equal(DialogPosition.TopCenter, options.Position);
    }

    [Fact]
    public void ToDialogOptions_CustomPosition_ReachesMudBlazorOptions()
    {
        var options = new DialogConfig
        {
            Position = DialogPosition.BottomRight
        }.ToDialogOptions();

        Assert.Equal(DialogPosition.BottomRight, options.Position);
    }
}
