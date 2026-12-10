# 实时拍摄、后期补传与宿主关联媒体实现计划

## 1. 需求与范围收敛

目标：为当前项目提供可复用的拍照/录像能力，并将生成文件上传到项目已有 `TreeGraph.FileStorageApi` 文件服务，同时把文件与宿主 Id 关联起来。

本轮明确范围：

1. 支持实时拍摄：
   - 拍照；
   - 录像；
   - 拍摄完成后立即上传文件服务。
2. 支持后期补传：
   - 拍摄后可先进入本地待上传队列；
   - 后续在“待上传媒体”中重试上传；
   - 上传成功后回填业务侧或从待上传队列移除。
3. 宿主关联：
   - 每次上传携带 `HostType / HostId / Usage`；
   - 文件服务保存这些字段；
   - 提供按宿主查询媒体的接口。
4. 优先接入 EAV 文件属性：
   - 在 EAV 文件字段中直接调用拍照/录像；
   - 上传成功后写入现有 EAV 文件列表 JSON。
5. iOS 暂不考虑：
   - 不修改 iOS `Info.plist`；
   - 不做 iOS 专项适配和验收；
   - 实现仍尽量保持 MAUI 共用代码，但本轮只验证 Android/Windows 可行路径。
6. 项目处于开发阶段，无数据兼容要求：
   - 文件服务迁移按“drop db + initial”处理；
   - 可直接调整初始迁移与模型快照，不新增增量迁移。

## 2. Repository Research

### 2.1 现有文件上传链路

项目已有完整文件上传/下载能力：

- 客户端接口：`TreeGraph.Blazor.Shared/FileStorageSky/Services/IFileStorageClient.cs`
- HTTP 客户端：`TreeGraph.Blazor.Shared/FileStorageSky/Services/FileStorageApiClient.cs`
- 上传对话框：`TreeGraph.Blazor.Shared/Common/UploadProgressDialog.razor`
- 文件服务控制器：`TreeGraph.FileStorageApi/Controllers/UploadsController.cs`、`TreeGraph.FileStorageApi/Controllers/FilesController.cs`
- 文件服务上传服务：`TreeGraph.FileStorageApi/Uploads/FileUploadService.cs`
- 文件服务元数据服务：`TreeGraph.FileStorageApi/Files/FileMetadataService.cs`

`UploadProgressDialog` 已实现 `Initiate → UploadChunk → Complete → GetFileByDocId`，但当前只接受 `IBrowserFile`。需要抽象为任意文件流来源，才能接 MAUI `MediaPicker` 结果和本地待上传文件。

### 2.2 现有 EAV 文件字段

- EAV 文件字段组件：`TreeGraph.Blazor.Shared/NodeEavSky/Components/FieldRenderers/FileField.razor`
- 文件管理对话框：`TreeGraph.Blazor.Shared/NodeEavSky/Components/Dialogs/FileManageDialog.razor`

EAV 文件值当前保存 7 字段：

```json
{
  "docId": "...",
  "fileName": "...",
  "contentType": "...",
  "size": 123,
  "sha256": "...",
  "version": 1,
  "status": "active"
}
```

因此 EAV 场景不需要新增业务表：文件上传成功后把元数据追加到现有列表即可。

### 2.3 文件服务元数据现状

`TreeGraph.FileStorageApi/Entities/DocumentMetadataEntity.cs` 已有：

- `DocId`
- `Version`
- `Tenant`
- `FileName`
- `ContentType`
- `Size`
- `ObjectKey`
- `Sha256`
- `Status`
- `TagsJson`
- `MetadataJson`
- `CreatedAt / UpdatedAt`

`CompleteUploadRequest` 当前支持 `DocId / TagsJson / MetadataJson / Sha256`。可以扩展宿主字段，不破坏现有调用。

`FileMetadataDto` 当前不返回 `MetadataJson`，也没有宿主结构化字段。为支持按宿主查询与前端展示，本轮直接扩展 DTO。

### 2.4 MAUI 现状

- MAUI 项目：`TreeGraph.Blazor.Maui/TreeGraph.Blazor.Maui.csproj`
- 已注册 `IFileStorageClient`：`TreeGraph.Blazor.Maui/MauiProgram.cs`
- Android 清单：`TreeGraph.Blazor.Maui/Platforms/Android/AndroidManifest.xml`
- 当前 Android 只有网络、定位权限，缺少相机/麦克风权限。

MAUI 可使用 `MediaPicker.Default.CapturePhotoAsync()` / `CaptureVideoAsync()` 获取 `FileResult`，再转成统一上传源。

### 2.5 迁移策略

用户确认当前项目处于开发阶段，没有数据兼容问题，允许从初始状态重构，迁移采用 `drop db + initial`。

因此本轮不新增 `AddHostAssociation` 增量迁移，而是直接修改文件服务的初始迁移与模型快照，让首次建库就包含宿主字段。

## 3. 目标行为

### 3.1 实时拍摄并上传

业务组件调用统一采集入口：

1. 用户选择“拍照”或“录像”；
2. 调起系统相机/摄像机；
3. 拍摄成功后生成 `CapturedMedia`；
4. 立即打开上传对话框；
5. 上传成功后返回 `UploadedFileMeta`；
6. 调用方回填 EAV 文件列表或自己的业务宿主记录。

### 3.2 后期补传

当用户选择“先拍摄，稍后上传”或立即上传失败时：

1. 媒体文件复制到 MAUI 应用数据目录；
2. 写入本地待上传队列；
3. 待上传队列保存：
   - 本地文件路径；
   - 文件名；
   - 内容类型；
   - 文件大小；
   - 宿主上下文；
   - 用途；
   - 来源（photo/video/file）；
   - 拍摄时间；
   - 失败次数/最后错误；
4. 提供“待上传媒体”列表；
5. 支持单条重试和全部重试；
6. 上传成功后删除本地待上传记录和临时文件；
7. 对 EAV 场景，补传成功后不自动写回 EAV，避免不知道应回填到哪个字段；只提供上传结果，由用户从待上传列表复制/选择后回填。若后续确认宿主字段足够稳定，可再扩展自动回填。

### 3.3 宿主关联

上传时写入：

- `HostType`
- `HostId`
- `Usage`
- `MediaSource`：`photo` / `video` / `file`

EAV 场景建议：

```text
HostType = eav-entity
HostId   = 当前实体 Id
Usage    = 现场照片 / 操作说明 / 实体文件
```

文件服务新增按宿主查询：

```http
GET /Files/by-host?hostType=...&hostId=...&skip=0&take=50
```

## 4. Files and Modules

### 4.1 Shared：媒体采集与上传源抽象

新增：

- `TreeGraph.Blazor.Shared/MediaCapture/IMediaCaptureService.cs`
- `TreeGraph.Blazor.Shared/MediaCapture/CapturedMedia.cs`
- `TreeGraph.Blazor.Shared/MediaCapture/MediaCaptureOptions.cs`
- `TreeGraph.Blazor.Shared/MediaCapture/MediaHostContext.cs`
- `TreeGraph.Blazor.Shared/MediaCapture/UploadedFileMeta.cs`
- `TreeGraph.Blazor.Shared/MediaCapture/MediaSourceNames.cs`
- `TreeGraph.Blazor.Shared/Common/IUploadSource.cs`
- `TreeGraph.Blazor.Shared/Common/BrowserFileUploadSource.cs`
- `TreeGraph.Blazor.Shared/Common/StreamUploadSource.cs`
- `TreeGraph.Blazor.Shared/Common/MediaCaptureActions.razor`
- `TreeGraph.Blazor.Shared/Common/PendingMediaUploadDialog.razor`

修改：

- `TreeGraph.Blazor.Shared/Common/UploadProgressDialog.razor`
  - 从接收 `IBrowserFile` 改为接收 `IUploadSource`；
  - 支持 `MediaHostContext` 与附加元数据；
  - `CompleteUploadAsync` 时写入宿主字段和 `MetadataJson`。
- `TreeGraph.Blazor.Shared/NodeEavSky/Components/FieldRenderers/FileField.razor`
  - 新增拍照/录像按钮；
  - 新增 `HostContext` 参数；
  - 拍摄成功后追加到当前文件列表。
- `TreeGraph.Blazor.Shared/NodeEavSky/Components/Dialogs/FileManageDialog.razor`
  - 增加拍照/录像入口；
  - 向 `FileField` 透传宿主上下文。

### 4.2 Shared 文件服务契约

修改：

- `TreeGraph.Shared/FileStorageSky/Contracts/CompleteUploadRequest.cs`
  - 新增 `HostType`、`HostId`、`Usage`、`MediaSource`。
- `TreeGraph.Shared/FileStorageSky/Contracts/FileMetadataDto.cs`
  - 新增 `HostType`、`HostId`、`Usage`、`MediaSource`、`MetadataJson`。
- `TreeGraph.Blazor.Shared/FileStorageSky/Services/IFileStorageClient.cs`
  - 新增 `ListByHostAsync(...)`。
- `TreeGraph.Blazor.Shared/FileStorageSky/Services/FileStorageApiClient.cs`
  - 实现 `ListByHostAsync(...)`。

### 4.3 FileStorageApi：结构化宿主字段与查询

修改：

- `TreeGraph.FileStorageApi/Entities/DocumentMetadataEntity.cs`
  - 新增 `HostType`、`HostId`、`Usage`、`MediaSource`。
- `TreeGraph.FileStorageApi/Data/FileStorageContext.cs`
  - 为宿主字段设置长度；
  - 增加索引 `(Tenant, HostType, HostId, CreatedAt)`。
- `TreeGraph.FileStorageApi/Uploads/FileUploadService.cs`
  - 完成上传时把请求中的宿主字段写入 `DocumentMetadataEntity`。
- `TreeGraph.FileStorageApi/Files/IFileMetadataService.cs`
  - 新增 `ListByHostAsync(...)`。
- `TreeGraph.FileStorageApi/Files/FileMetadataService.cs`
  - 实现按宿主查询；
  - `ToDto` 映射新增字段。
- `TreeGraph.FileStorageApi/Controllers/FilesController.cs`
  - 新增 `GET /Files/by-host`。

迁移：

- 直接修改 `TreeGraph.FileStorageApi/Data/Migrations/20260915052930_Initial.cs`
- 直接修改 `TreeGraph.FileStorageApi/Data/Migrations/20260915052930_Initial.Designer.cs`
- 直接修改 `TreeGraph.FileStorageApi/Data/Migrations/FileStorageContextModelSnapshot.cs`

不新增迁移文件。部署/验证前执行 drop db，再由应用启动或 EF 迁移应用 initial。

### 4.4 MAUI：采集与本地待上传队列

新增：

- `TreeGraph.Blazor.Maui/MediaCapture/MauiMediaCaptureService.cs`
- `TreeGraph.Blazor.Maui/MediaCapture/PendingMediaUploadStore.cs`
- `TreeGraph.Blazor.Maui/MediaCapture/PendingMediaUploadItem.cs`
- `TreeGraph.Blazor.Maui/MediaCapture/PendingMediaUploadService.cs`

修改：

- `TreeGraph.Blazor.Maui/MauiProgram.cs`
  - 注册 `IMediaCaptureService`；
  - 注册待上传存储与待上传服务；
  - 如共享组件需要，注册默认宿主上下文访问器。
- `TreeGraph.Blazor.Maui/Platforms/Android/AndroidManifest.xml`
  - 增加 `CAMERA`、`RECORD_AUDIO`。

不修改 iOS 配置。

### 4.5 测试

新增/修改：

- `TreeGraph.Blazor.Shared.Tests/Common/UploadProgressDialogTests.cs`
  - 验证 `IUploadSource` 上传、宿主元数据写入、取消、失败。
- `TreeGraph.Blazor.Shared.Tests/NodeEavSky/FileFieldTests.cs`
  - 验证拍照/录像后文件列表追加。
- `TreeGraph.FileStorageApi.Tests`
  - 验证 `by-host` 查询与 DTO 映射；
  - 验证初始迁移可应用且模型无 pending changes。

## 5. Implementation Steps

1. **扩展文件服务契约**
   - 修改 `CompleteUploadRequest`、`FileMetadataDto`。
   - 增加 `ListByHostAsync` 客户端接口和 HTTP 实现。

2. **扩展文件服务端模型与查询**
   - 实体、DbContext、上传服务、元数据服务、控制器。
   - 修改初始迁移和快照，加入宿主字段和索引。
   - drop db 后验证 initial 可正常创建。

3. **抽象上传源**
   - 新增 `IUploadSource` 及两个实现。
   - 改 `UploadProgressDialog` 支持流来源、宿主上下文、完成上传请求扩展字段。

4. **抽象媒体采集能力**
   - Shared 定义 `IMediaCaptureService`、`CapturedMedia`、`MediaHostContext`。
   - 保持 Shared 不直接依赖 MAUI `FileResult`。

5. **实现 MAUI 实时拍摄**
   - 使用 `MediaPicker.Default.CapturePhotoAsync/CaptureVideoAsync`。
   - 权限申请：Android 相机、麦克风。
   - 捕获后转 `CapturedMedia`。

6. **实现本地后期补传队列**
   - 拍摄后保存到 `FileSystem.AppDataDirectory`。
   - 待上传元数据保存到本地 JSON/Preferences。
   - 提供待上传列表、单条重试、全部重试、删除。

7. **新增通用采集 UI**
   - `MediaCaptureActions.razor`：拍照/录像/立即上传；
   - `PendingMediaUploadDialog.razor`：查看和重试待上传媒体。

8. **接入 EAV 文件字段**
   - `FileField` 增加拍照/录像按钮；
   - `FileManageDialog` 透传宿主上下文；
   - 上传成功后立即回填现有文件 JSON 列表。

9. **编译、迁移、测试**
   - drop 文件服务数据库；
   - 启动/迁移 initial；
   - 运行 FileStorageApi 与 Blazor.Shared 相关测试；
   - Android 上手动验证拍照/录像/上传/补传。

## 6. Dependencies and Considerations

- MAUI `MediaPicker` 依赖系统相机应用，不提供应用内取景预览；本轮接受系统相机页。
- `MediaPicker.CapturePhotoAsync/CaptureVideoAsync` 拍摄结果通常是临时文件；后期补传前必须复制到应用自有目录，防止临时文件被系统清理。
- `UploadProgressDialog` 当前依赖 `IBrowserFile.OpenReadStream(maxAllowedSize)`；抽象后需要统一设置大文件上限，避免默认 500KB 截断。
- 宿主字段加在 `DocumentMetadataEntity` 后，初始迁移必须同步修改 Designer 与 Snapshot，否则 EF 会报告模型不一致。
- EAV 现有删除/孤儿文件清理基于 docId，不依赖宿主字段；本变更不应破坏该链路。
- iOS 不做配置，但 Shared 代码不得引入仅 Android 可用 API，避免 MAUI 多目标编译失败。
- 后期补传成功后，默认不自动回填 EAV，先保证“文件已上传且可查”。是否自动回填到原字段，需要用户后续确认。

## 7. Validation

### 7.1 编译

```powershell
dotnet build d:\APromisedLand\TreeGraph.Shared\TreeGraph.Shared.csproj
dotnet build d:\APromisedLand\TreeGraph.FileStorageApi\TreeGraph.FileStorageApi.csproj
dotnet build d:\APromisedLand\TreeGraph.Blazor.Shared\TreeGraph.Blazor.Shared.csproj
dotnet build d:\APromisedLand\TreeGraph.Blazor.Maui\TreeGraph.Blazor.Maui.csproj -f net11.0-android
```

### 7.2 迁移与模型一致性

```powershell
dotnet ef migrations has-pending-model-changes --project d:\APromisedLand\TreeGraph.FileStorageApi\TreeGraph.FileStorageApi.csproj
```

开发库重置：

```powershell
dotnet ef database drop --project d:\APromisedLand\TreeGraph.FileStorageApi\TreeGraph.FileStorageApi.csproj --force
dotnet ef database update --project d:\APromisedLand\TreeGraph.FileStorageApi\TreeGraph.FileStorageApi.csproj
```

### 7.3 单元/集成测试

```powershell
dotnet test d:\APromisedLand\TreeGraph.FileStorageApi.Tests\TreeGraph.FileStorageApi.Tests.csproj
dotnet test d:\APromisedLand\TreeGraph.Blazor.Shared.Tests\TreeGraph.Blazor.Shared.Tests.csproj --filter "FullyQualifiedName~FileField|FullyQualifiedName~UploadProgress"
```

### 7.4 手动验收

1. Android：EAV 文件字段点击拍照，拍照后立即上传，文件列表出现新照片；
2. Android：EAV 文件字段点击录像，录像后立即上传，文件列表出现新视频；
3. 文件可下载、可预览；
4. `GET /Files/by-host?hostType=eav-entity&hostId=...` 能返回刚上传的照片/视频；
5. 立即上传失败时进入待上传队列；
6. 待上传列表重试成功，成功项消失；
7. 权限拒绝时显示明确错误，不崩溃；
8. 无媒体采集能力的 Web/测试环境只隐藏拍照/录像入口，保留原文件选择上传。

## 8. Risks

- **本地临时文件丢失**：后期补传必须复制到应用数据目录，不依赖 `MediaPicker` 返回的临时路径。
- **大视频上传中断**：继续复用现有分块上传与 fingerprint 续传，失败项回到待上传队列后可重试。
- **EAV 自动回填歧义**：后期补传时不一定知道应回填哪个 EAV 字段，因此首版只上传并保留宿主查询，不自动写回原字段。
- **iOS 编译仍存在**：项目仍多目标包含 iOS；实现必须避免平台专属 API 破坏 iOS 编译，但不做 iOS 权限配置与验证。
- **初始迁移被直接修改**：这是用户明确允许的开发阶段策略；生产化前如需保留历史，应恢复为不可变增量迁移约定。
