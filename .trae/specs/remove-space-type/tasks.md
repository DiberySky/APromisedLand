# 移除空间类型（Type）- 实现任务队列

> 工件映射：每条任务标注 `Covers AC`，每条任务含本地 Test Requirements（TR），类型仅限 `rule`/`rubric`。

## Task 1: 全仓确认 Type / SeedSpaceIds 命中点（实施前终检）
- **Priority**: high
- **Status**: pending
- **Depends on**: —
- **Covers AC**: AC-3, AC-5, AC-10（前置）
- **Description**: 在开始改代码前，全仓 grep `SpaceType`、`SeedSpaceIds`、`\.Type`（Space 上下文）、`type` 列映射，输出完整命中清单，确保不遗漏隐藏分支（尤其测试、迁移快照、文档注释）。
- **Read-first paths**: 全仓 `.cs`/`.razor`；`TreeGraph.Api/Migrations/`。
- **TR 1.1**: 命中清单覆盖 Persistence / Api / SyncServices / GraphSync / Blazor.Shared / Tests 全部项目。
  - **Type**: `rule`
  - **Pass Condition**: grep 输出按项目分组完整列出
  - **Evidence**: grep 命令输出
- **Completion Evidence**: 命中清单写入本任务备注，后续任务逐项勾销。

## Task 2: 数据层 - 移除 SpaceType 枚举与 Space.Type 属性及 EF 映射
- **Priority**: high
- **Status**: pending
- **Depends on**: Task 1
- **Covers AC**: AC-1（模型侧）, AC-3
- **Description**:
  1. `TreeGraph.Persistence/SpaceSky/Entities/Space.cs`：删除 `SpaceType` 枚举、`Type` 属性；`SeedData()` 只保留动态空间「武汉供电段」，删除 类型/单位/知识库 三条。
  2. `TreeGraph.Persistence/Data/Configurations/SpaceSky/SpaceConfiguration.cs`：删除 `.Property(x => x.Type)` 映射。
- **TR 2.1**: `Space.cs` 无 `SpaceType`、无 `Type` 属性、种子数据仅 1 条。
  - **Type**: `rule`
  - **Pass Condition**: 源码无残留
  - **Evidence**: 源码审查
- **TR 2.2**: `SpaceConfiguration.cs` 无 `type` 列映射。
  - **Type**: `rule`
  - **Pass Condition**: 源码无 `.Property(x => x.Type)`
  - **Evidence**: 源码审查

## Task 3: 生成 EF 迁移（删 type 列 + 删三条空间记录及关联清理）
- **Priority**: high
- **Status**: pending
- **Depends on**: Task 2
- **Covers AC**: AC-1, AC-2
- **Description**:
  1. 在 `TreeGraph.Api` 项目执行 `dotnet ef migrations add RemoveSpaceTypeAndSeedSpaces`（或同等），生成迁移。
  2. 在迁移 `Up` 中：先按 id 清理三条空间的关联数据（`edges`/`edge_types`/`tag_projections` where space_id；`space_trees` where id；`nodes` where id），再 `DELETE FROM spaces WHERE id IN (...)`，最后 `DROP COLUMN type`。
  3. `Down` 中恢复（加回 type 列 + 三条记录，幂等）。
  4. 确认 `TreeGraphDbContextModelSnapshot` 同步移除 type 列。
- **Read-first paths**: `TreeGraph.Api/Migrations/20261203084950_InitialCreate.cs`（spaces 表定义）、`Program.cs`（MigrateAsync 调用）。
- **TR 3.1**: 迁移 `Up` 包含清理关联数据 → 删空间行 → 删 type 列的顺序。
  - **Type**: `rule`
  - **Pass Condition**: 迁移源码审查顺序正确，无外键悬挂风险
  - **Evidence**: 迁移文件内容
- **TR 3.2**: 应用后 `spaces` 无 type 列、无三条记录。
  - **Type**: `rule`
  - **Pass Condition**: schema 查询 `count=0`
  - **Evidence**: 应用后查询结果（启动 Api 或手动 `dotnet ef database update`）
- **Completion Evidence**: 迁移文件路径 + 应用日志。

## Task 4: 后端 SpaceController CRUD 去 Type
- **Priority**: high
- **Status**: pending
- **Depends on**: Task 2
- **Covers AC**: AC-3
- **Description**: `TreeGraph.Api/SpaceSky/Controllers/SpaceController.cs` 的 `Update` 移除 `space.Type = input.Type`；`Create`/`Update` 入参因 `Space.Type` 已删自动不接收，确认无编译残留。
- **TR 4.1**: `SpaceController` 无 `.Type` 读写。
  - **Type**: `rule`
  - **Pass Condition**: 源码无命中
  - **Evidence**: 源码审查

## Task 5: 后端图同步解耦 - GraphSynchronizer 跳过三棵树
- **Priority**: high
- **Status**: pending
- **Depends on**: Task 2
- **Covers AC**: AC-6
- **Description**:
  1. `ResolveNodeAsync`：`unit is not null`/`category`/`knowledge` 分支改为 `return null`（不解析、不同步到 Nebula）。
  2. 按空间同步段：移除 `if (spaceId == SeedSpaceIds.Unit/Type/Knowledge) AddTree(...)` 三分支。
- **Read-first paths**: `TreeGraph.SyncServices/GraphSync/GraphSynchronizer.cs` L210-230, L709-724。
- **TR 5.1**: `GraphSynchronizer` 无三棵树到 Nebula 的写入路径。
  - **Type**: `rule`
  - **Pass Condition**: 源码审查无对应分支
  - **Evidence**: 源码审查
- **TR 5.2**: EavTree/SpaceTree/Line/SpaceNode/Node 同步路径不受影响。
  - **Type**: `rule`
  - **Pass Condition**: 这些分支保持原样
  - **Evidence**: 源码审查

## Task 6: 后端图同步解耦 - 移除 TreeParentEdgeWriter 调用与 ParentEdgeBackfill 三棵树收集
- **Priority**: high
- **Status**: pending
- **Depends on**: Task 2
- **Covers AC**: AC-5
- **Description**:
  1. 三个树服务（`UnitTreeService`/`CategoryTreeService`/`KnowledgeTreeService`）中移除 `await TreeParentEdgeWriter.SyncAsync(db, SeedSpaceIds.X, ...)` 调用及不再使用的 `using`/参数。
  2. `ParentEdgeBackfill.ExecuteAsync` 移除 `units`/`categories`/`knowledges` 的 `Collect` 与对应 `spaceId` 处理。
- **Read-first paths**: 三个树服务写路径方法；`TreeGraph.Api/Data/Seeding/ParentEdgeBackfill.cs`。
- **TR 6.1**: 三棵树服务不再调用 `TreeParentEdgeWriter.SyncAsync`。
  - **Type**: `rule`
  - **Pass Condition**: grep `TreeParentEdgeWriter.SyncAsync` 仅余动态树服务
  - **Evidence**: grep 输出
- **TR 6.2**: `ParentEdgeBackfill` 不收集三棵树。
  - **Type**: `rule`
  - **Pass Condition**: 源码无对应 Collect
  - **Evidence**: 源码审查

## Task 7: 后端空间解析 - 三棵树返回 null
- **Priority**: high
- **Status**: pending
- **Depends on**: Task 2
- **Covers AC**: AC-7
- **Description**:
  1. `EfSpaceResolver.ResolveSpaceIdAsync`：移除 UnitTree/CategoryTree/KnowledgeTree → `SeedSpaceIds.*` 映射（返回 null）。
  2. `EdgeService.ResolveNodeSpaceIdAsync`：移除三棵树 → SeedSpaceIds 映射。
  3. `EdgeService` 节点可见性过滤（约 L348-356）：移除 `isUnit`/`isType`/`isKnowledge` 分支，仅保留动态空间逻辑。
- **Read-first paths**: `TreeGraph.Api/Infrastructure/EfSpaceResolver.cs`；`TreeGraph.Api/EdgeSky/Services/EdgeService.cs` L335-390。
- **TR 7.1**: 三棵树节点空间解析返回 null。
  - **Type**: `rule`
  - **Pass Condition**: 源码无三棵树 → SeedSpaceIds 映射
  - **Evidence**: 源码审查
- **TR 7.2**: `EdgeService` 无 `isUnit/isType/isKnowledge` 残留分支。
  - **Type**: `rule`
  - **Pass Condition**: 源码无命中
  - **Evidence**: 源码审查

## Task 8: 后端向量同步 - 三棵树归属 default
- **Priority**: high
- **Status**: pending
- **Depends on**: Task 2
- **Covers AC**: AC-8
- **Description**:
  1. `SourceTextBuilder.ResolveSpaceIdAsync`：删除 `SpaceType` 推断与 `WHERE s.Type == ...` 查询；三棵树节点（unit/category/knowledge 非空）直接 `return "default"`。
  2. `VectorSyncService.ResolveScopeAsync`：删除 `SpaceType` 枚举分支；`space` 查不到时返回空；查到的空间只返回 `SpaceTree` 子树（`RootSpaceId == spaceId`）范围。
- **Read-first paths**: `TreeGraph.SyncServices/SemanticSearch/SourceTextBuilder.cs` L296-307；`TreeGraph.SyncServices/SemanticSearch/VectorSyncService.cs` L585-603。
- **TR 8.1**: `SourceTextBuilder` 三棵树分支 return `"default"`。
  - **Type**: `rule`
  - **Pass Condition**: 源码审查
  - **Evidence**: 源码审查
- **TR 8.2**: `VectorSyncService` 无 `SpaceType` 引用，构建通过。
  - **Type**: `rule`
  - **Pass Condition**: grep 无命中 + 构建 0 错误
  - **Evidence**: grep + 构建日志

## Task 9: 清理 SeedSpaceIds 常量
- **Priority**: medium
- **Status**: pending
- **Depends on**: Task 5, Task 6, Task 7
- **Covers AC**: AC-5, AC-9, AC-10
- **Description**: 全仓确认 `SeedSpaceIds` 仅剩测试/无引用后，删除 `TreeGraph.GraphSync/GraphSyncOptions.cs` 中的 `SeedSpaceIds` 类（及文件），或保留文件但删常量（视文件是否还有其他内容）。同步移除相关 `using`。
- **TR 9.1**: 业务代码无 `SeedSpaceIds` 引用。
  - **Type**: `rule`
  - **Pass Condition**: grep 仅测试命中（待 Task 12 处理）或零命中
  - **Evidence**: grep 输出
- **Completion Evidence**: 删除路径 + 构建通过。

## Task 10: 前端 SpaceDto + SpaceApiClient 去 Type
- **Priority**: high
- **Status**: pending
- **Depends on**: —（与后端并行，但构建需后端就绪）
- **Covers AC**: AC-3, AC-4
- **Description**:
  1. `TreeGraph.Blazor.Shared/SpaceSky/SpaceDto.cs`：删除 `Type` 属性。
  2. `SpaceApiClient.GetAllAsync`：删除按 `s.Type` 排序，仅按名称排序。
- **TR 10.1**: `SpaceDto` 无 `Type` 属性。
  - **Type**: `rule`
  - **Pass Condition**: 源码审查
  - **Evidence**: 源码审查
- **TR 10.2**: `SpaceApiClient` 无 `Type` 排序。
  - **Type**: `rule`
  - **Pass Condition**: 源码审查
  - **Evidence**: 源码审查

## Task 11: 前端页面去类型（列/下拉/路由分支）
- **Priority**: high
- **Status**: pending
- **Depends on**: Task 10
- **Covers AC**: AC-4
- **Description**:
  1. `SpaceManagePanel.razor`：删除「类型」`<MudTh>`/`<MudTd>`（含先前加的 `IsCompact` 包裹，直接整列移除）、`SpaceTypeOptions` 静态数组、`SpaceTypeLabel` 方法；`OpenTree` 简化为只 `Nav.NavigateTo($"/spaces/{space.Id}/tree")`；展开行树标签不再按类型显示（仅显示空间树入口或移除）。
  2. `SpaceListPage.razor`：删除 `TreeLabel` 对 `SpaceTypeOptions` 的依赖与 `OpenTree` 类型分支，统一开空间树；展开行类型标签移除。
  3. `SpaceCreateDialog.razor` / `SpaceEditDialog.razor`：删除「类型」下拉 `<MudSelect>` 及 `_form.Type` 绑定与赋值。
- **Read-first paths**: 上述 4 个 razor 文件。
- **TR 11.1**: 前端无 `SpaceTypeOptions`/`SpaceTypeLabel`/`context.Type`/类型列。
  - **Type**: `rule`
  - **Pass Condition**: grep 无命中
  - **Evidence**: grep 输出
- **TR 11.2**: `OpenTree` 仅导航空间树。
  - **Type**: `rule`
  - **Pass Condition**: 源码审查
  - **Evidence**: 源码审查

## Task 12: 更新测试
- **Priority**: medium
- **Status**: pending
- **Depends on**: Task 2-9
- **Covers AC**: AC-9
- **Description**: 更新引用 `SpaceType`/`SeedSpaceIds`/`Space.Type` 的测试：`TreeGraph.Api.Tests/DeletePrincipleTests.cs`、`TreeGraph.SyncServices.Tests` 等。断言改为：三棵树不进图、向量归属 default、无 Type 字段。
- **Read-first paths**: 命中清单中测试文件。
- **TR 12.1**: 受影响测试编译通过且运行通过（已知环境性失败除外）。
  - **Type**: `rule`
  - **Pass Condition**: `dotnet test` 无新增失败
  - **Evidence**: 测试日志

## Task 13: 全量构建 + 测试验证
- **Priority**: high
- **Status**: pending
- **Depends on**: Task 2-12
- **Covers AC**: AC-3, AC-4, AC-5, AC-6, AC-7, AC-8, AC-9, AC-10
- **Description**: 构建 Wasm / MAUI Android / Api / SyncServices；运行受影响测试。确认 0 错误，解耦彻底（AC-10 rubric ≥4）。
- **TR 13.1**: 四端构建 0 错误。
  - **Type**: `rule`
  - **Pass Condition**: 构建日志
  - **Evidence**: 构建日志
- **TR 13.2**: 解耦彻底性 rubric ≥ 4。
  - **Type**: `rubric`
  - **Dimension**: 全仓无 `SeedSpaceIds`/`SpaceType`/`space.Type` 业务残留
  - **Scale**: 1-5；Pass Threshold: ≥ 4
  - **Evidence**: 最终 grep 结果

## Dependencies Summary
- Task 1 → Task 2 → Task 3 / Task 4 / Task 5 / Task 6 / Task 7 / Task 8
- Task 5,6,7 → Task 9
- Task 10 → Task 11
- Task 2-9 → Task 12
- Task 2-12 → Task 13
