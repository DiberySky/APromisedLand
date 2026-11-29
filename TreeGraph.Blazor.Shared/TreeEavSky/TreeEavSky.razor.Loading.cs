using MudBlazor;
using TreeGraph.Shared.TreeEavSky.Models;
using TreeGraph.Shared.TreeEavSky.Abstractions;

namespace TreeGraph.Blazor.Shared.TreeEavSky;

public partial class TreeEavSky<TItem>
{
    // ========== 数据加载 ==========
    private async Task<List<TreeNodeItem<TItem>>> LoadInitialDataAsync(
        CancellationToken ct = default)
    {
        try
        {
            _loading = true;
            _loadFailed = false;

            var items = await ClientService.LoadInitialDataAsync(RootId, ct);
            ct.ThrowIfCancellationRequested();

            _loading = false;

            return items.Select(i => i.ToTreeNodeItem<TItem>()).ToList();
        }
        catch (OperationCanceledException)
        {
            _loading = false;
            throw;
        }
        catch (Exception e)
        {
            _loadFailed = true;
            Message.Details("加载初始数据失败。", e.Message);
            return [];
        }
    }

    private async Task<IReadOnlyCollection<TreeNodeItem<TItem>>> LoadChildrenAsync(
        TItem? parent, CancellationToken ct = default)
    {
        if (parent == null)
        {
            var roots = await ClientService.LoadChildrenAsync(null, ct);
            return roots.Select(i => i.ToTreeNodeItem<TItem>()).ToList();
        }
        else
        {
            var children = await ClientService.LoadChildrenAsync(parent, ct);
            return children.Select(i => i.ToTreeNodeItem<TItem>()).ToList();
        }
    }

    // ========== 刷新 ==========
    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var rootItems = await ClientService.LoadChildrenAsync(null, ct);
        ct.ThrowIfCancellationRequested();

        _items = rootItems?.Select(x => x.ToTreeNodeItem<TItem>()).ToList() ?? [];
        StateHasChanged();
    }

    private async Task RefreshNodeChildrenAsync(
        TreeNodeItem<TItem> node, CancellationToken ct = default)
    {
        SelectedValue = null;
        _ = SelectedValueChanged.InvokeAsync(null);

        StateHasChanged();

        var children = await ClientService.LoadChildrenAsync(node.Value, ct);
        ct.ThrowIfCancellationRequested();

        node.Children = children.Select(c => new TreeNodeItem<TItem>
        {
            Value = c.Value,
            Text = c.Text,
            Icon = TreeHelper.TreeItemIcons,
            Expandable = c.HasChildren,
            Expanded = false,
            Children = c.Children?.Select(x => x.ToTreeNodeItem<TItem>()).ToList()
        }).ToList();

        node.Expanded = true;
        SelectedValue = node.Value;
        _ = SelectedValueChanged.InvokeAsync(node.Value);

        StateHasChanged();
    }

    private async Task ReLoadingAsync(
        TreeNodeItem<TItem> node, CancellationToken ct = default)
    {
        _items = await LoadInitialDataAsync(ct);

        await ExpandToNodeAsync(node.Value!.Id, ct: ct);

        StateHasChanged();
    }
}
