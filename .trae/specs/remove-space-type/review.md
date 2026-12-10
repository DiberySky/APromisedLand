# 移除空间类型（Type）- 审查记录

> 日期：2026-12-10 ｜ 结论：通过（独立代理完成初审、两轮复审与最终确认）

## 审查范围

- `spaces.type` 列及「类型 / 单位 / 知识库」三条空间的 EF 迁移与关联数据清理。
- UnitTree / CategoryTree / KnowledgeTree 的 PG `edges`、启动回填及 NebulaGraph 同步解耦。
- SpaceTree / EavTree / Line / SpaceNode / 自由 Node 的既有同步路径。
- 三棵树向量同步保留及 payload `spaceId = default`。
- SpaceDto、空间列表/维护页、创建/编辑对话框、NodeSemanticSearch 的空间 Type 清理。
- 受影响的 Api、SyncServices、Blazor.Shared 测试。

## 审查发现与处理

### 1. 存量线路及绑定的 Restrict 外键阻断

初审确认原迁移未先清理 `line_terminals`，且 `eav_tree_roots.binding_id` 可能阻止删除 `inode_entity`。

处理：迁移新增 `doomed_lines` / `doomed_nodes` 临时集合；先删除线路端子，并将引用待删绑定的 EAV 根 `binding_id` 置空，再删除实体挂载、线路和节点。该列允许空值，独立 EAV 树及其节点保留。

### 2. 非根节点的共享身份与实体挂载遗漏

初审确认原迁移只处理三个空间根 ID，会遗漏 SpaceNode、Line、LineNode 的 `nodes` 行及其 `inode_entity`。

处理：完整收集空间根、递归空间树、空间节点、线路及线路节点；`edges` 和 `line_terminals` 按完整集合清理；线路节点先于线路身份节点删除，满足 `nodes.line_id` 的 Restrict。

### 3. 空间树父子行的自引用 Restrict

复审确认单语句删除递归空间树父子行仍可能被 PostgreSQL Restrict 阻断。

处理：改为 LOOP 逐层从叶到根删除，直到目标空间树清空。

独立代理最终确认：上述问题均已关闭，当前迁移未发现仍可由代码证实的阻断问题或目标数据清理遗漏。

## 验证结果

### 构建

- `TreeGraph.Api`：0 警告，0 错误。
- `TreeGraph.SyncServices`：0 警告，0 错误。
- `TreeGraph.Blazor.Wasm`：0 警告，0 错误。
- `TreeGraph.Blazor.Maui`（net11.0-android）：0 警告，0 错误。

### 测试

- `TreeGraph.Api.Tests`：全量 279/279 通过；删除原则测试简化后定向复验 4/4 通过。
- `TreeGraph.Blazor.Shared.Tests`：256/256 通过。
- `TreeGraph.SyncServices.Tests`：排除交接报告已列出的两个已知失败项后 35/35 通过，包含新增的 UnitTree / CategoryTree / KnowledgeTree 向量归属 `default` 用例。
- SyncServices 全量运行中的已知失败项：`SourceTextBuilderTests.Build_节点不在树中且无实体_返回null` 的 DeleteAuditLog 重复键，以及真实传输测试健康检查返回 503。

### 静态检查

业务代码与 Razor 中无 `SeedSpaceIds`、`SpaceType`、`space.Type`、`spaceType` 残留；仅新迁移名称 `RemoveSpaceTypeAndSeedSpaces` 含相关字样。历史 InitialCreate 迁移保留旧模型数据，不作改写。

### PostgreSQL 迁移实测

在一次性 PostgreSQL 16 容器中，先应用 InitialCreate，再写入空间树父子、Line/LineNode、线路端子、SpaceNode、边/边类型/属性、实体绑定及 EAV 根绑定，最后应用新迁移。执行成功，查询结果：

| 检查项 | 结果 |
|---|---:|
| 三条目标空间 | 0 |
| `spaces.type` 列 | 0 |
| 目标 `nodes` 身份行 | 0 |
| 目标空间树 / 线路 / 端子 / 空间节点 / 边 / 绑定 | 均为 0 |
| 保留的「武汉供电段」 | 1 |
| 独立 EAV 根（binding_id 已置空） | 1 |
| 独立 EAV 树及其 nodes 身份 | 均为 1 |

未通过 SyncServices 真实传输用例验证 RabbitMQ / Qdrant / NebulaGraph 的外部运行行为；该用例仍止于健康检查 503。
