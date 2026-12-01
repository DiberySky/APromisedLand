# 移除软删除、全部改硬删除 — 实施计划

## Repository Research（调研结论）

### 元数据模块（NodeEavSky）：软删是端到端死代码
- **所有删除端点早已是硬删**：`EavMetadataController` / `EavEntityTypesController` / `OptionSetsController` / `OptionItemsController` 的删除动作全部调用 `_db.XXX.Remove(...)`，无一处赋值 `IsDeleted = true`。
- `TreeGraphDbContext` **无 SaveChanges 拦截器**，`.Remove()` 就是物理删除。
- 7 张表有 `is_deleted` 列但恒为 `false`：`entity_types`、`option_sets`、`composite_types`、`composite_fields`、`custom_table_definitions`、`custom_table_columns`、`option_items`。
- 2 个唯一索引带 `is_deleted = false` 过滤（`entity_types`、`option_sets`）——因列恒为 false，实际等同全量唯一索引。
- 前端 `includeDeleted` 参数**无任何调用方传 `true`**；文案已是「删除后不可恢复」。
- 已有测试 `OptionSetHardDeleteTests` 标题即「软删除已废除」，断言硬删语义；`DeletePrincipleTests` 在 DTO 上用 `!x.IsDeleted` 过滤（恒真）。

### TagProjection（SpaceNodeSky）：唯一仍在使用的软删，是图同步一致性的负载
`IsDeleted` 墓碑承担两个职责：
1. **给消费者提供「要 DROP 哪些空间/Tag」的清单**——`Deleted` 事件只带 `SourceAttributeId`+`Version`，消费者靠读 `IsDeleted=true` 的行拿到 (SpaceId, TagName) 列表；
2. **同名重建防护**——删除后图侧 DROP 未完成期间，`CheckRecreateConflictAsync` / `OnAttributeCreatedAsync` 检测墓碑返回 409，防止重建竞态。

完整生命周期：
`TombstoneAndPublishAsync`（标删+Version+++发事件）→ `SpaceNodeTagSyncConsumer`（读墓碑→DROP→版本匹配则发 `TagProjectionCleanupRequested`）→ `TagProjectionCleanupHandler`（按 space/source/tag/version+IsDeleted 物理删行）。崩溃兜底：`GraphSchemaInitializer` 启动对齐 + `SpaceNodeTagReconcileService` 遍历墓碑行 DROP。

此外 `SpaceNodeTagProjector.IsProjectable` / `ProjectSchema` 读 `CompositeFieldDefinition.IsDeleted`。

### 范围外（发现但不动，需确认）
- `FileTransService`（自有 `FileTransDbContext` + 独立迁移）与 `APromisedLand.Api/SeaweedFS/FileMetadata` 的 `IsDeleted`——属不同服务/边界，**不在本次范围**。如需包含请告知。

---

## Files and Modules（改动清单）

### A. 实体类 — 移除 `IsDeleted` 属性
- `TreeGraph.Persistence/NodeEavSky/Entities/EntityTypeDefinition.cs`
- `TreeGraph.Persistence/NodeEavSky/Entities/OptionSet.cs`（含 OptionItem）
- `TreeGraph.Persistence/NodeEavSky/Entities/CompositeTypeDefinition.cs`（含 CompositeFieldDefinition）
- `TreeGraph.Persistence/NodeEavSky/Entities/CustomTableDefinition.cs`（含 CustomTableColumn）
- `TreeGraph.Persistence/SpaceNodeSky/Entities/TagProjection.cs`（移除 `IsDeleted` + `DeletedAt`，更新类注释）

### B. EF 配置 — 移除列映射，2 个索引去掉 filter
- `Configurations/NodeEavSky/EntityTypeDefinitionConfiguration.cs`（删列映射；索引去 `HasFilter`）
- `Configurations/NodeEavSky/OptionSetConfiguration.cs`（删列映射；索引去 `HasFilter`）
- `Configurations/NodeEavSky/{CompositeTypeDefinition,CompositeFieldDefinition,CustomTableDefinition,CustomTableColumn,OptionItem}Configuration.cs`（删列映射）
- `Configurations/SpaceNodeSky/TagProjectionConfiguration.cs`（删 `is_deleted`、`deleted_at` 映射）

### C. EF 迁移 — 生成新迁移
- `dotnet ef migrations add RemoveIsDeletedColumns`（目标项目：TreeGraph.Api，迁移程序集在该项目）
- 生成后**人工核对**：DROP 8 张表的 `is_deleted` 列 + `tag_projections.deleted_at`；对 2 个唯一索引执行 DropIndex+CreateIndex（去 filter）。EF 自动生成若有偏差则手修迁移文件。
- `TreeGraphDbContextModelSnapshot.cs` 随迁移自动更新。

### D. Controller — 移除查询过滤 / includeDeleted / IsDeleted 检查 / DTO 透出
- `NodeEavSky/Controllers/EavMetadataController.cs`（49 处）
- `NodeEavSky/Controllers/EavEntityTypesController.cs`（含唯一性校验去 `&& !t.IsDeleted`）
- `NodeEavSky/Controllers/OptionSetsController.cs`
- `NodeEavSky/Controllers/OptionItemsController.cs`
- `NodeEavSky/Controllers/EavController.cs`（2 处）
- `NodeEavSky/Controllers/InodeController.cs`

### E. Service — 移除查询过滤
- `NodeEavSky/Services/OptionSetCache.cs`（includeDeleted 参数 + `.Where(!IsDeleted)` + `.Include(Items.Where(!IsDeleted))`）
- `NodeEavSky/Services/CustomTableCache.cs`（含 `RemoveAll(c => c.IsDeleted)`）
- `NodeEavSky/Services/CompositeValueService.cs`（3 处）
- `NodeEavSky/Services/SubtreeService.cs`（2 处）
- `NodeEavSky/Services/EavQueryService.cs`（1 处）

### F. TagProjection 硬删重设计（核心风险点）
- `Contracts/Messaging/SpaceNodeTagProjectionChangedEvent.cs`：新增 `List<TagProjectionDeletionTarget> DeletedTargets`（仅 Deleted 时填充，每项 {SpaceId, TagName}）；更新文档注释。
- `Api/SpaceNodeSky/Services/TagProjectionService.cs`：
  - `TombstoneAndPublishAsync` → 改名 `DeleteAndPublishAsync`：先读活动行、算 Version=max+1、捕获 (SpaceId,TagName) 清单 → `RemoveRange` + SaveChanges → 发带 `DeletedTargets` 的 Deleted 事件。
  - 移除 `CheckRecreateConflictAsync` 与 `OnAttributeCreatedAsync` 中的墓碑 409 检测。
  - `GetProjectionPlanAsync` 移除 `tombstoned` 分支；`BackfillAsync` / `OnAttributeUpdatedAsync` / `OnCompositeFieldsChangedAsync` / `AllTakenTagNamesAsync` 去掉 `!IsDeleted` 过滤与相关注释。
- `GraphSync/SpaceNode/SpaceNodeTagProjector.cs`：`IsProjectable` / `ProjectSchema` 去掉 `!field.IsDeleted`。
- `SyncServices/GraphSync/SpaceNode/SpaceNodeTagSyncConsumers.cs`：Deleted 分支不再读 DB，直接遍历 `msg.DeletedTargets` 执行 `DROP TAG IF EXISTS`（幂等），不再发 `TagProjectionCleanupRequested`。
- `SyncServices/GraphSync/SpaceNode/SpaceNodeTagReconcileService.cs`：移除墓碑清理循环（L79-99）；保留活动行 schema 对齐与节点值对齐。
- `SyncServices/GraphSync/GraphSchemaInitializer.cs`：`AlignSpaceNodeTagProjectionsAsync` 移除 `if (row.IsDeleted)` 分支。
- `Api/MessagingSky/TagProjectionCleanupHandler.cs`：**删除**（无调用方）。
- `Contracts/Messaging/TagProjectionCleanupRequested.cs`：删除（确认无其他引用后）。
- 消息路由注册：`Api/MessagingSky/MessagingExtensions.cs`、`SyncServices/Messaging/SyncServicesMessagingExtensions.cs` 移除 Cleanup 路由。
- `SyncServices/GraphSync/SpaceNode/SpaceNodeVertexTagSyncer.cs`：核对其中 IsDeleted 引用并更新。

### G. 共享 DTO — 移除 `IsDeleted` 字段
- `TreeGraph.Shared/NodeEavSky/Dtos/EntityTypeDtos.cs`
- `TreeGraph.Shared/NodeEavSky/Dtos/MetadataDtos.cs`
- `TreeGraph.Shared/NodeEavSky/Dtos/OptionSetDtos.cs`

### H. Blazor.Shared 前端
- `NodeEavSky/Services/EavApiClient.cs`：5 个方法移除 `includeDeleted` 参数。
- 对话框/面板/页面移除 `IsDeleted` 显示与过滤：`Components/Dialogs/{CompositeTypeFieldsDialog,CustomTableColumnsDialog,OptionSetItemsDialog,TableRowEditDialog,TableRowManageDialog}.razor`、`Components/{CompositeTypeFieldsPanel,CustomTableColumnsPanel,OptionSetItemsPanel}.razor`、`Pages/Metadata/{CompositeTypes,CustomTables,OptionSets}.razor`。

### I. 测试同步更新
- `TreeGraph.Api.Tests/Tests/DeletePrincipleTests.cs`：去掉 `!c.IsDeleted` / `Assert.False(type.IsDeleted)` 等（恒真，简化为 `Single()` / 直接断言存在）。
- `TreeGraph.Api.Tests/Tests/OptionSetHardDeleteTests.cs`：`DeleteAllItemsAsync` 去掉 `if (item.IsDeleted) continue;`；`HardDelete_IncludeDeletedGet_AlsoReturns404` 保留（控制器不再声明 includeDeleted，多余 query 参数被忽略，仍返回 404——需实测确认）。
- `TreeGraph.Api.Tests/Tests/RecordTableTests.cs`、`Fixtures/InMemoryCaches.cs`：核对并更新 IsDeleted 引用。
- `TreeGraph.SyncServices.Tests/Tests/SyncServicesHostIntegrationTests.cs`：重写墓碑场景为硬删模型（seed 活动行→发 Deleted 携带 targets→断言图 DROP）。
- `TreeGraph.Blazor.Shared.Tests/NodeEavSky/NodeEavDialogSmokeTests.cs`：核对更新。
- `TreeGraph.Api.Tests/Tests/MessagingOutboxIntegrationTests.cs`：核对是否引用 Cleanup 消息。

---

## Implementation Steps（依赖顺序）
1. **实体 + 配置**（A、B）：先改模型层，这是迁移的输入。
2. **生成迁移**（C）：`Add-Migration` → 人工核对 DROP COLUMN / DROP+CREATE INDEX → 编译。
3. **DTO**（G）：移除字段，引发编译错误即暴露所有引用点。
4. **Controller + Service**（D、E）：清理过滤/参数/投影，编译通过。
5. **TagProjection 重设计**（F）：契约 → 服务 → 消费者 → 对账 → 清理 Handler 删除 → 路由。
6. **前端**（H）：随 DTO 编译错误清理。
7. **测试**（I）：逐个修复。
8. **编译验证**：`dotnet build TreeGraph.Api\TreeGraph.Api.csproj` 与 `dotnet build TreeGraph.Blazor.Wasm\TreeGraph.Blazor.Wasm.csproj -v q --nologo` 均 0 错误。
9. **全仓零残留校验**：`Grep IsDeleted|includeDeleted` 在 TreeGraph.* 源码（排除 bin/obj/artifacts 与 FileTransService/SeaweedFS）应无匹配。
10. 交用户重启 Aspire 应用迁移 + 硬刷新验证；用户确认通过后 commit/push。

## Dependencies and Considerations
- 迁移在 dev 由 Aspire 启动时自动应用（需确认 Program 是否调用 `MigrateAsync`）；若未自动应用，用户需手动 `dotnet ef database update`。
- 唯一索引去 filter 后行为**不变**（列恒 false，原本就是全量唯一），不影响现有 `Create_WhenActiveNameExists_ReturnsConflict` 与 `Create_AfterHardDelete_SameName_Allowed`。
- TagProjection 硬删后，删除→图 DROP 期间同名重建不再 409；`AllTakenTagNamesAsync` 不再含墓碑名，同名立即可重用。存在快速删后重建的竞态窗口，依赖对账收敛。
- 删除 `TagProjectionCleanupRequested` 前需全仓确认无其他发布/订阅方。

## Validation
- 编译：Api + Wasm 0 错误。
- 静态：TreeGraph.* 源码无 `IsDeleted`/`includeDeleted` 残留（排除范围外服务）。
- 测试：`dotnet test TreeGraph.Api.Tests` 与 `TreeGraph.SyncServices.Tests` 通过（至少硬删相关用例）。
- 运行时：用户重启 Aspire 后，①元数据 CRUD 正常；②删除后 GET 404、同名可重建；③组合属性删除后图侧 Tag 被 DROP（查 Nebula）；④启动对账无异常日志。

## Risks
- **TagProjection 竞态**（中）：删后立即重建同名 Tag 可能与在途 DROP 乱序。缓解：dev 可接受；如需强保证，后续补一个短生命周期「删除中」标记表（不叫 IsDeleted）。
- **迁移自动生成偏差**（低）：EF 对去 filter 的索引可能生成不完整的 DROP/CREATE，必须人工核对生成的迁移文件。
- **DTO 删字段牵连面广**（中）：编译错误驱动清理，确保无遗漏；前端 Razor 若有 `dto.IsDeleted` 绑定会编译失败，逐一修复。
- **测试用例语义变化**（低）：`DeletePrincipleTests` 去 IsDeleted 过滤后断言等价（恒真），但需确认 `Single()` 在无软删行时仍成立。
