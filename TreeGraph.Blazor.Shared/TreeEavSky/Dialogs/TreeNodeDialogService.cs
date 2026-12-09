using MudBlazor;
using TreeGraph.Blazor.Shared.TreeEavSky;
using TreeGraph.Blazor.Shared.TreeEavSky.Nodes;
using TreeGraph.Blazor.Shared.TreeEavSky.Contracts;
using TreeGraph.Shared.TreeEavSky.Models;
using TreeGraph.Shared.TreeEavSky.Abstractions;

namespace TreeGraph.Blazor.Shared.TreeEavSky.Dialogs;
/// <summary>
/// 树节点对话框服务（精简移植版：保留 TreeEavSky 组件自身使用的对话框，
/// 不含文件/图片/视频/位置附件页；节点属性通过 NodeAttributesDialog 桥接 NodeEavSky）。
/// </summary>
/// <typeparam name="TItem">节点类型，必须实现 ITreeNodeBase</typeparam>
public class TreeNodeDialogService<TItem>(
    IDialogService dialogService,
    BlazorService blazorService)
    where TItem : class, ITreeNodeBase<TItem>, new()
{
    public async Task<TItem?> ShowTreeSelectDialogAsync()
    {
        var parameters = new DialogParameters<TreeNodePickDialog<TItem>>
        {
            { x => x.TitleToolBar, "请选择 =>" },
            { x => x.Title, "" },
        };

        var options = blazorService.DialogOptions;

        var dialog = await dialogService.ShowAsync<TreeNodePickDialog<TItem>>("选择节点", parameters, options);

        var result = await dialog.Result;
        if (result?.Canceled != false || result.Data is not TItem actionResult)
            return null;

        return actionResult;
    }

    #region 操作选择对话框

    public async Task<NodeActionResult<TItem>?> ShowActionsDialogAsync(
        NodeTemplate<TItem> nodeTemplate,
        TItem? parentNode = null,
        bool isBoot = false,
        DialogConfig? config = null)
    {
        var parameters = new DialogParameters
        {
            { "NodeTemplate", nodeTemplate },
            { "ParentNode", parentNode },
            { "IsBoot", isBoot }
        };

        var options = (config ?? new DialogConfig
        {
            MaxWidth = MaxWidth.Small,
        }).ToDialogOptions();

        var dialog = await dialogService.ShowAsync<TreeNodeActionsDialog<TItem>>("节点内容", parameters, options);

        var result = await dialog.Result;
        if (result?.Canceled != false || result.Data is not NodeActionResult<TItem> actionResult)
            return null;

        return actionResult;
    }

    #endregion

    #region 查看详情对话框

    public async Task<bool> ShowViewDialogAsync(
        TItem node,
        TItem? parentNode = null,
        string? createdAt = null,
        DialogConfig? config = null)
    {
        var parameters = new DialogParameters
        {
            { "Node", node },
            { "ParentNode", parentNode },
            { "CreatedAt", createdAt }
        };

        var options = (config ?? new DialogConfig { MaxWidth = MaxWidth.Small }).ToDialogOptions();
        var dialog = await dialogService.ShowAsync<TreeNodeViewDialog<TItem>>("节点详情", parameters, options);

        var result = await dialog.Result;
        return result is { Canceled: false };
    }

    #endregion

    #region 编辑/创建对话框

    public async Task<TItem?> ShowCreateDialogAsync(
        NodeTemplate<TItem>? nodeTemplate = null,
        DialogConfig? config = null)
    {
        var parameters = new DialogParameters
        {
            { "NodeTemplate", nodeTemplate }
        };

        var options = (config ?? new DialogConfig { MaxWidth = MaxWidth.Small }).ToDialogOptions();
        var dialog = await dialogService.ShowAsync<TreeNodeCreateDialog<TItem>>("创建节点", parameters, options);

        var result = await dialog.Result;
        if (result?.Canceled != false || result.Data is not TItem formModel)
            return null;

        return formModel;
    }

    /// <summary>
    /// 编辑节点对话框。正常保存返回 Action=Edit（Node=表单模型）；
    /// 工具栏/左侧点移动/创建子项/子项排序/删除时返回对应动作（Node=原节点），由编排器分发执行。
    /// </summary>
    public async Task<NodeActionResult<TItem>?> ShowEditDialogAsync(
        NodeTemplate<TItem> nodeTemplate,
        DialogConfig? config = null,
        TItem? parentNode = null)
    {
        var parameters = new DialogParameters
        {
            { "NodeTemplate", nodeTemplate },
            { "ParentNode", parentNode }
        };

        var options = (config ?? new DialogConfig { MaxWidth = MaxWidth.Small }).ToDialogOptions();
        var dialog = await dialogService.ShowAsync<TreeNodeEditDialog<TItem>>("编辑节点", parameters, options);

        var result = await dialog.Result;
        if (result?.Canceled != false)
            return null;

        return result.Data switch
        {
            NodeActionResult<TItem> action => action,
            TItem formModel => new NodeActionResult<TItem>
            {
                Action = NodeAction.Edit,
                Node = formModel
            },
            _ => null
        };
    }

    #endregion

    #region 父节点选择对话框

    /// <summary>
    /// 选父节点（移动场景）。<paramref name="rootId"/> 限定候选范围为同一棵树根，
    /// 避免 SpaceTree 等多根类型把节点移入别的空间/树。
    /// </summary>
    public async Task<TItem?> ShowParentSelectDialogAsync(
        TreeNodeItem<TItem>? node = null,
        string? rootId = null)
    {
        var parameters = new DialogParameters<TreeNodeParentSelectDialog<TItem>>
        {
            { x => x.Node, node },
            { x => x.RootId, rootId },
            { x => x.TitleToolBar, node?.Value?.Parent?.Name + " =>" },
            { x => x.Title, node?.Value?.Name },
        };

        var options = blazorService.DialogOptions;
        var dialog = await dialogService.ShowAsync<TreeNodeParentSelectDialog<TItem>>("选择上级节点", parameters, options);

        var result = await dialog.Result;
        if (result?.Canceled != false || result.Data is not TItem actionResult)
            return null;

        if (actionResult.Id == node?.Value?.ParentId) return null;

        return actionResult;
    }

    #endregion

    #region 拖拽排序对话框

    public async Task<List<TItem>?> ShowSortDialogAsync(
        TreeNodeItem<TItem> node,
        DialogConfig? config = null)
    {
        var parameters = new DialogParameters
        {
            { "Node", node },
        };

        var options = (config ?? new DialogConfig
        {
            MaxWidth = MaxWidth.Small,
            CloseButton = false,
            BackdropClick = false
        }).ToDialogOptions();

        var dialog = await dialogService.ShowAsync<TreeNodeSortDialog<TItem>>(
            "拖拽排序", parameters, options);

        var result = await dialog.Result;
        if (result?.Canceled != false || result.Data is not List<TItem> sortResult)
            return null;

        return sortResult;
    }

    #endregion

    #region 节点属性管理对话框

    #endregion

    #region 便捷方法

    public async Task<NodeOperationOutcome<TItem>?> ExecuteNodeOperationAsync(
        NodeTemplate<TItem> nodeTemplate,
        TItem? parentNode = null,
        bool isLeaf = false)
    {
        var actionResult = await ShowActionsDialogAsync(nodeTemplate, parentNode, isLeaf);
        if (actionResult == null)
            return null;

        return new NodeOperationOutcome<TItem>
        {
            Action = actionResult.Action,
            Node = actionResult.Node
        };
    }

    #endregion

}
