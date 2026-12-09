namespace TreeGraph.Blazor.Shared.Dialogs;

/// <summary>
/// 对话框业务意图。只表达「这是什么类型的交互」，由 <see cref="DialogPresentationPolicy"/>
/// 结合设备形态决定实际呈现方式，调用方不再手写宽度/全屏参数。
/// </summary>
public enum DialogIntent
{
    /// <summary>短表单：≤6 个简单字段，无表格/树/嵌套列表。手机=底部 Sheet，桌面=居中卡片。</summary>
    ShortForm,

    /// <summary>长表单/管理列表：多字段、表格、树、批量操作。平板与手机=路由，桌面=居中卡片。</summary>
    LongForm,

    /// <summary>工作区：预览、属性维护等需要完整屏幕与独立 URL 的界面。一律路由。</summary>
    Workspace,
}

/// <summary>实际呈现形态（由策略层解析，业务代码不直接使用）。</summary>
public enum DialogPresentation
{
    /// <summary>居中卡片（桌面/平板短表单）。</summary>
    Card,

    /// <summary>底部 Sheet（手机短表单）。</summary>
    Sheet,

    /// <summary>全屏弹窗（仅显式指定时使用，如文件预览）。</summary>
    FullScreen,

    /// <summary>真实路由页（不使用弹窗）。</summary>
    Route,
}
