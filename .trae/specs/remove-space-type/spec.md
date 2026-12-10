# 移除空间类型（Type）概念 - 产品需求文档

## Overview
- **Summary**: 移除 `Space` 实体的 `Type` 字段与 `spaces.type` 数据库列；物理删除「类型/单位/知识库」三条空间记录；单位树/分类树/知识树彻底停止图同步（PG edges + NebulaGraph），但树数据、前端页面与导航入口保留；向量同步保留三棵树，节点归属 `default`。
- **Purpose**: 简化空间模型——空间维护只剩动态空间（如「武汉供电段」），不再有类型区分；三棵全局参考树不再参与图/关系，仅作为可浏览、可语义搜索的参考数据存在。
- **Target Users**: TreeGraph 管理台（MAUI / Wasm）的空间维护使用者与后端图同步/向量同步链路。

## Goals
- 空间维护列表只出现动态空间；无「类型」列、无类型下拉、无按类型路由树的分支。
- 数据库 `spaces` 表不再有 `type` 列；三条全局树锚点空间记录被物理删除。
- 单位树/分类树/知识树不产生任何图数据（不写 PG `edges`、不同步 NebulaGraph），节点空间解析返回 null。
- 向量（语义搜索）同步仍覆盖三棵树，其节点 payload `spaceId` 归为 `default`。
- 全量构建通过，相关测试更新并通过。

## Non-Goals
- 不删除单位树/分类树/知识树的数据表（`unit_trees`/`category_trees`/`knowledge_trees`）及其前端页面。
- 不修改导航菜单「信息树」中单位/分类/知识树的入口。
- 不改变 EavTree / SpaceTree / Line / SpaceNode / 自由 Node 的图同步与向量同步行为。
- 不重构图同步管道的整体架构，仅移除三棵树的参与分支。

## Background & Context
- 当前 `Space.Type`（枚举 `SpaceType`：Dynamic/Type/Unit/Knowledge）驱动前端「打开树」路由与后端同步范围解析。
- 三条空间（`SeedSpaceIds.Type/Unit/Knowledge`）是全局树的「空间锚点」，被 `EfSpaceResolver`、`EdgeService`、`GraphSynchronizer`、`ParentEdgeBackfill`、三个树服务（`TreeParentEdgeWriter.SyncAsync`）硬编码引用，用于把全局树节点归属到图空间。
- 用户决策（已确认）：① 三条空间**彻底删除并解耦**而非仅隐藏；② 通过 EF 迁移**删除 `type` 列**；③ 三棵树**彻底停止图同步**（PG edges + Nebula 都不写）；④ 向量同步**保留**，节点归属 `default`。

## Functional Requirements
- **FR-1**: `spaces` 表删除 `type` 列；`Space` 实体删除 `Type` 属性与 `SpaceType` 枚举；EF 配置删除 `type` 列映射。
- **FR-2**: 物理删除 `spaces` 表中 id 为 `SeedSpaceIds.Type/Unit/Knowledge` 的三条记录（含迁移对其关联数据 edges/edge_types/tag_projections/space_trees 根/nodes 身份行的清理）；种子数据 `Space.SeedData()` 只保留动态空间。
- **FR-3**: 后端 `SpaceController.Create/Update` 不再读写 `Type`；前端 `SpaceDto` 删除 `Type` 属性；`SpaceApiClient` 不再按 Type 排序。
- **FR-4**: 前端「空间维护」(`SpaceManagePanel`) 与「空间管理」(`SpaceListPage`) 删除类型列、`SpaceTypeOptions`/`SpaceTypeLabel`、类型下拉（Create/Edit 对话框）、`OpenTree` 的类型分支——统一只打开空间树。
- **FR-5**: 三棵树不写 PG `edges` 的 `parent_of` 边：`UnitTreeService`/`CategoryTreeService`/`KnowledgeTreeService` 移除 `TreeParentEdgeWriter.SyncAsync` 调用；`ParentEdgeBackfill` 跳过三棵树。
- **FR-6**: 三棵树不同步 NebulaGraph：`GraphSynchronizer.ResolveNodeAsync` 对 UnitTree/CategoryTree/KnowledgeTree 返回 null；按空间同步段（`spaceId == SeedSpaceIds.*`）移除三棵树分支。
- **FR-7**: 三棵树节点空间解析返回 null：`EfSpaceResolver` 与 `EdgeService.ResolveNodeSpaceIdAsync` 移除三棵树 → `SeedSpaceIds.*` 映射；`EdgeService` 节点可见性过滤移除 `isUnit/isType/isKnowledge` 分支。
- **FR-8**: 向量同步保留三棵树且归属 default：`SourceTextBuilder.ResolveSpaceIdAsync` 对三棵树节点直接返回 `"default"`（不再查 `Space.Type`）；`VectorSyncService.ResolveScopeAsync` 删除 `SpaceType` 分支，仅处理动态空间的空间树子树范围（按已删空间触发时返回空）。
- **FR-9**: 清理已无引用的 `SeedSpaceIds` 常量；更新引用它的测试（`DeletePrincipleTests`、`SyncServicesHostIntegrationTests` 等）。
- **FR-10**: 全量构建（Wasm + MAUI Android + Api + SyncServices）0 错误；受影响测试通过。

## Non-Functional Requirements
- **NFR-1**: 迁移在 Api 启动时（`MigrateAsync`）自动应用，对已有 dev 库数据幂等安全。
- **NFR-2**: 不引入新的悬挂外键或孤儿数据。
- **NFR-3**: 改动范围最小化，不扩散到非三棵树/非 Type 的代码路径。

## Constraints
- **Technical**: 迁移删除空间记录前必须先清理其关联数据（edges/edge_types/tag_projections/space_trees/nodes），否则外键约束失败。
- **Business**: 三棵树仍可从导航菜单「信息树」浏览、可被语义搜索检索到（归属 default）。
- **Dependencies**: `TreeGraph.GraphSync`（`SeedSpaceIds` 定义处）、`TreeGraph.SyncServices`、`TreeGraph.Api`、`TreeGraph.Persistence`、`TreeGraph.Blazor.Shared`。

## Assumptions
- 三棵树的 `space_trees` 根行（id = 空间 id）无子节点（全局树节点在各自表，不在 space_trees），迁移清理仅删根行与对应 nodes 身份行。
- `SeedSpaceIds` 移除后无其他未发现的引用（实施前需全仓 grep 确认）。

## Acceptance Criteria

### AC-1: 数据库 type 列移除
- **Type**: `rule`
- **Given**: 已生成并应用迁移
- **When**: 查询 `spaces` 表结构
- **Then**: 不存在 `type` 列
- **Pass Condition**: 迁移文件包含 `DropColumn`/`DROP COLUMN type`，应用后 `information_schema.columns` 无 `spaces.type`
- **Evidence**: 迁移文件内容 + 应用后 schema 查询

### AC-2: 三条空间记录物理删除
- **Type**: `rule`
- **Given**: 迁移已应用
- **When**: 查询 `spaces` 表
- **Then**: 不存在 id 为 `SeedSpaceIds.Type/Unit/Knowledge` 的行，且无悬挂关联数据
- **Pass Condition**: `SELECT count(*) FROM spaces WHERE id IN (...)` = 0
- **Evidence**: 迁移文件清理语句 + 查询结果

### AC-3: 后端实体/DTO/CRUD 无 Type
- **Type**: `rule`
- **Given**: 代码改动完成
- **When**: 全仓搜索 `SpaceType`、`\.Type`（Space 上下文）、`type` 列映射
- **Then**: 无残留引用；构建通过
- **Pass Condition**: grep 无命中（除无关同名）+ `dotnet build` 0 错误
- **Evidence**: grep 输出 + 构建日志

### AC-4: 前端无类型列/下拉/分支
- **Type**: `rule`
- **Given**: 前端改动完成
- **When**: 打开空间维护与空间管理页
- **Then**: 无「类型」列、无类型下拉、打开树只进空间树
- **Pass Condition**: 源码无 `SpaceTypeOptions`/`SpaceTypeLabel`/`context.Type`/类型 `<MudTh>`；构建通过
- **Evidence**: 源码 grep + 构建日志

### AC-5: 三棵树不写 PG edges
- **Type**: `rule`
- **Given**: 改动完成
- **When**: 检查三棵树服务写路径与回填逻辑
- **Then**: 不再调用 `TreeParentEdgeWriter.SyncAsync` 传入 `SeedSpaceIds.*`；`ParentEdgeBackfill` 不收集三棵树
- **Pass Condition**: 源码 grep `SeedSpaceIds` 无业务命中；构建通过
- **Evidence**: 源码 grep + 构建日志

### AC-6: 三棵树不同步 Nebula
- **Type**: `rule`
- **Given**: 改动完成
- **When**: 检查 `GraphSynchronizer`
- **Then**: `ResolveNodeAsync` 三棵树分支 return null；按空间同步段无三棵树 `AddTree`
- **Pass Condition**: 源码无三棵树到 Nebula 的写入路径
- **Evidence**: 源码审查

### AC-7: 三棵树空间解析返回 null
- **Type**: `rule`
- **Given**: 改动完成
- **When**: 调用节点空间解析（三棵树节点）
- **Then**: 返回 null
- **Pass Condition**: `EfSpaceResolver`/`EdgeService` 无三棵树 → SeedSpaceIds 映射
- **Evidence**: 源码审查

### AC-8: 向量同步保留且归属 default
- **Type**: `rule`
- **Given**: 改动完成
- **When**: 全量向量对账包含三棵树节点
- **Then**: 节点 payload spaceId = `"default"`，仍被写入向量库
- **Pass Condition**: `SourceTextBuilder` 三棵树分支 return `"default"`；`VectorSyncService` 构建通过且无 SpaceType 引用
- **Evidence**: 源码审查 + 相关单元测试

### AC-9: 测试更新并通过
- **Type**: `rule`
- **Given**: 测试改动完成
- **When**: 运行受影响测试
- **Then**: 引用 `SpaceType`/`SeedSpaceIds`/`Space.Type` 的测试已更新，全部通过
- **Pass Condition**: `dotnet test` 受影响项目无失败（已知环境性失败除外）
- **Evidence**: 测试运行日志

### AC-10: 解耦彻底性
- **Type**: `rubric`
- **Dimension**: 三棵树与空间/图的解耦彻底程度，无残留耦合
- **Scale**: 1-5
- **Anchors**: 1 = 仍有多处业务代码引用 SeedSpaceIds/Type；3 = 主干解耦但有少量残留常量；5 = 全仓无业务引用，仅测试或注释合理残留
- **Pass Threshold**: >= 4
- **Evidence**: 全仓 grep `SeedSpaceIds`/`SpaceType`/`space.Type` 结果

## Open Questions
- [x] 三棵树是否物理删除：是（彻底删除并解耦）
- [x] 是否删除 type 列：是（EF 迁移）
- [x] 图同步范围：彻底停止（PG edges + Nebula）
- [x] 向量同步：保留，归属 default
