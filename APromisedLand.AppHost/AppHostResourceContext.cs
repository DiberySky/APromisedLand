using Aspire.Hosting.DevTunnels;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Maui;
using Aspire.Hosting.Python;

namespace APromisedLand.AppHost;

public class AppHostResourceContext
{
    // Keycloak
    public IResourceBuilder<KeycloakResource>? Keycloak { get; set; }

    /// <summary>Keycloak 管理员用户名参数。</summary>
    public IResourceBuilder<ParameterResource>? KeycloakUsername { get; set; }

    /// <summary>Keycloak 管理员密码参数（secret）。</summary>
    public IResourceBuilder<ParameterResource>? KeycloakPassword { get; set; }

    /// <summary>Blazor 登录客户端 treegraph-web 的密钥参数（secret）。</summary>
    public IResourceBuilder<ParameterResource>? KeycloakWebClientSecret { get; set; }

    /// <summary>管理调用客户端 treegraph-admin 的密钥参数（secret）。</summary>
    public IResourceBuilder<ParameterResource>? KeycloakAdminClientSecret { get; set; }

    public IResourceBuilder<ParameterResource>? SeedSuperuserPassword { get; set; }
    public IResourceBuilder<ParameterResource>? SeedAdminPassword { get; set; }
    public IResourceBuilder<ParameterResource>? SeedUserPassword { get; set; }

    // ── 基础设施 ──
    public IResourceBuilder<PostgresServerResource>? Postgres { get; set; }

    public IResourceBuilder<ContainerResource>? NornicDb { get; set; }
    public IResourceBuilder<RedisResource>? Redis { get; set; }
    public IResourceBuilder<ContainerResource>? NebulaGraph { get; set; }
    public IResourceBuilder<ContainerResource>? Weaviate { get; set; }

    // ── LiteGraph ──
    public IResourceBuilder<PostgresDatabaseResource>? LiteGraphDb { get; set; }
    public IResourceBuilder<LiteGraphResource>? LiteGraph { get; set; }
    public IResourceBuilder<ContainerResource>? LiteGraphMcp { get; set; }
    public IResourceBuilder<ContainerResource>? LiteGraphUi { get; set; }
    public IResourceBuilder<ContainerResource>? Prometheus { get; set; }
    public IResourceBuilder<ContainerResource>? Grafana { get; set; }

    // ── SeaweedFS 组件 ──
    public IResourceBuilder<ContainerResource>? SeaweedMaster { get; set; }
    public IResourceBuilder<ContainerResource>? SeaweedVolume { get; set; }
    public IResourceBuilder<ContainerResource>? SeaweedFiler { get; set; }
    public IResourceBuilder<ContainerResource>? SeaweedS3 { get; set; }

    // ── 数据库 ──
    public IResourceBuilder<PostgresDatabaseResource>? TreeDb { get; set; }
    public IResourceBuilder<PostgresDatabaseResource>? TreeGraphDb { get; set; }
    public IResourceBuilder<PostgresDatabaseResource>? FileTransDb { get; set; }
    public IResourceBuilder<PostgresDatabaseResource>? MetadataDb { get; set; }
    public IResourceBuilder<PostgresDatabaseResource>? HangfireDb { get; set; }
    public IResourceBuilder<PostgresDatabaseResource>? FileMetadataDb { get; set; }
    public IResourceBuilder<PostgresDatabaseResource>? VectorAdminDb { get; set; }

    /// <summary>身份管理审计库（独立迁移历史）。</summary>
    public IResourceBuilder<PostgresDatabaseResource>? IdentityAdminDb { get; set; }

    // ── 业务微服务 ──
    public IResourceBuilder<DotnetProjectResource>? FileStorageApi { get; set; }
    public IResourceBuilder<DotnetProjectResource>? MafWorkFlowApi { get; set; }
    public IResourceBuilder<DotnetProjectResource>? MafSampleApi { get; set; }

    /// <summary>TreeGraph.MafWfApi（MAF + Workflow 服务 API，vLLM 版，端口 5323，替代旧 MAFWorkFlowApi）。</summary>
    public IResourceBuilder<DotnetProjectResource>? TreeGraphMafWfApi { get; set; }

    /// <summary>TreeGraph.FileStorageApi(独立微服务,端口 5326,复用 FileMetadataDb + SeaweedS3)。</summary>
    public IResourceBuilder<DotnetProjectResource>? TreeGraphFileStorageApi { get; set; }

    /// <summary>MafRagApiService(泛型树形数据 API,基于 TreeDb,无 ltree,纯递归 CTE + LIKE)。</summary>
    public IResourceBuilder<DotnetProjectResource>? MafRagApiService { get; set; }

    /// <summary>EAV 动态类型 API(复用 TreeGraphDb,端口 5773)。</summary>
    public IResourceBuilder<DotnetProjectResource>? TreeGraphEavApi { get; set; }

    /// <summary>TreeGraph.SyncServices（搜索、向量同步/对账、图同步，端口 5775）。</summary>
    public IResourceBuilder<DotnetProjectResource>? TreeGraphSyncServices { get; set; }

    /// <summary>Qdrant 向量数据库（语义搜索，gRPC 6334 / REST 6333）。</summary>
    public IResourceBuilder<QdrantServerResource>? Qdrant { get; set; }

    /// <summary>TreeGraph 纯 WASM 静态宿主（独立 HTTPS 端口 5787）。</summary>
    public IResourceBuilder<DotnetProjectResource>? TreeGraphBlazorWasm { get; set; }

    /// <summary>WASM 身份管理 API（端口 5785，独占 Bootstrap 与 IdentityAdminDb 迁移）。</summary>
    public IResourceBuilder<DotnetProjectResource>? TreeGraphIdentityAdminApi { get; set; }

    /// <summary>向量搜索服务（文本向量化 + 语义检索 + 重排序）。</summary>
    public IResourceBuilder<DotnetProjectResource>? MafVectorSearchApi { get; set; }



    // ── 前端 ──
    public IResourceBuilder<DotnetProjectResource>? BlazorWeb { get; set; }

    /// <summary>TreeGraph 前端 Blazor Server 应用(端口 5763,调用 MafRagApiService)。</summary>
    public IResourceBuilder<DotnetProjectResource>? MafRagTreeGraph { get; set; }

    // Database & RabbitMQ
    public IResourceBuilder<PostgresDatabaseResource>? QuestionDb { get; set; }

    public IResourceBuilder<RabbitMQServerResource>? RabbitMq { get; set; }
    public IResourceBuilder<NatsServerResource>? Nats { get; set; }

    // Search (Typesense)
    public IResourceBuilder<ContainerResource>? Typesense { get; set; }

    public EndpointReference? TypesenseEndpoint { get; set; }

    public string? TypesenseApiKey { get; set; }

    // NebulaGraph
    public IResourceBuilder<ContainerResource>? NebulaConsole { get; set; }
    public EndpointReference? NebulaGraphEndpoint { get; set; }
    public IResourceBuilder<ContainerResource>? NebulaStudio { get; set; }
    public IResourceBuilder<DotnetProjectResource>? NebulaApiProxy { get; set; }

    // Python FastAPI 服务引用
    public IResourceBuilder<PythonAppResource>? NebulaGraphFastApi { get; set; }
    public EndpointReference? NebulaGraphFastApiEndpoint { get; set; }

    /// <summary>TreeGraph.NebulaFastApi（Python FastAPI → NebulaGraph REST 网关，端口 9393，容器化运行）。</summary>
    public IResourceBuilder<ContainerResource>? TreeGraphNebulaFastApi { get; set; }
    public EndpointReference? TreeGraphNebulaFastApiEndpoint { get; set; }

    // ── AI (Ollama) ──
    public IResourceBuilder<OllamaResource>? Ollama { get; set; }
    public IResourceBuilder<OllamaModelResource>? Embedding { get; set; }
    public IResourceBuilder<OllamaModelResource>? ChatModel { get; set; }
    public IResourceBuilder<PythonAppResource>? RerankerService { get; set; }
    

    /// <summary>vLLM Chat 容器资源。</summary>
    public IResourceBuilder<ContainerResource>? Vllm { get; set; }

    /// <summary>vLLM Embedding 容器资源（bge-m3）。</summary>
    public IResourceBuilder<ContainerResource>? VllmEmbed { get; set; }
    
    // 模型名不再通过 Context 传递；下游请直接引用 OllamaExtension 上的
    // EmbeddingModelName / ChatModelName / EmbeddingDimension 常量。

    // Elasticsearch
    public IResourceBuilder<ElasticsearchResource>? Elasticsearch { get; set; }
    public IResourceBuilder<ContainerResource>? Elasticvue { get; set; }
    public IResourceBuilder<ContainerResource>? Kibana { get; set; }

    // Business Services
    public IResourceBuilder<DotnetProjectResource>? DiberyTreeService { get; set; }
    public IResourceBuilder<DotnetProjectResource>? QuestionService { get; set; }
    public IResourceBuilder<DotnetProjectResource>? MafRagService { get; set; }

    public IResourceBuilder<DotnetProjectResource>? WeatherApi { get; set; }
    public IResourceBuilder<DotnetProjectResource>? TypesenseService { get; set; }
    public IResourceBuilder<DotnetProjectResource>? FileTransService { get; set; }
    public IResourceBuilder<DotnetProjectResource>? ElasticService { get; set; }
    public IResourceBuilder<DotnetProjectResource>? OllamaService { get; set; }

    // Gateway
    public IResourceBuilder<Aspire.Hosting.Yarp.YarpResource>? YarpGateway { get; set; }

    public IResourceBuilder<DevTunnelResource>? PublicDevTunnel { get; set; }

    // Maui
    public IResourceBuilder<MauiProjectResource>? DiberySky { get; set; }
    public IResourceBuilder<MauiProjectResource>? DiberyMauiSky { get; set; }
    public IResourceBuilder<MauiProjectResource>? TreeGraphBlazorMauiSky { get; set; }
    public IResourceBuilder<MauiProjectResource>? TreeGraphMauiSky { get; set; }
}