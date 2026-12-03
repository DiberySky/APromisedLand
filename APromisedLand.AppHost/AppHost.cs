using APromisedLand.AppHost;
using APromisedLand.AppHost.Extensions;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Eventing;
using Aspire.Hosting.Lifecycle;
using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);

var context = new AppHostResourceContext();

TreeGraph();

// ★ Aspire 17.0.0 的协调构建（AddDotnetProject）在 Windows 上也会注入 -mt（MSBuild 多线程），
//   而 WebAssembly SDK 的 ReadWasmProps 使用自定义 TaskFactory，无法在进程外 TaskHost 执行，
//   导致 TreeGraph.Blazor.Wasm 构建失败（microsoft/aspire#22430）。
//   直接 builder.Eventing.Subscribe 会先于 DI 注册的订阅者触发，必须在所有扩展声明之后再注册，
//   以保证我们的参数改写回调排在 Aspire 注入 -mt 的回调之后。
builder.Services.AddEventingSubscriber<SingleThreadedDotnetBuildSubscriber>();

// MafRagApi();
//MafWorkFlowService();

builder.Build().Run();
return;

void TreeGraph()
{
    builder.AddPostgres(context);
    builder.AddRedis(context);

    // ★ Keycloak 身份引擎（本机离线验证暂用 26.6）。必须早于 AddTreeGraphBlazorWasm，
    //   以便前端注入 Keycloak 服务发现与客户端密钥参数。
    builder.AddKeycloak(context);

    // ★ NebulaGraph 图数据库容器组（graphd/metad/storaged/console/studio:17001）
    builder.AddNebulaGraph(context);

    // ★ TreeGraph.NebulaFastApi（Python FastAPI → NebulaGraph REST 网关，端口 9393，
    //   需先于 AddTreeGraphEavApi 声明以便注入 endpoint）
    builder.AddTreeGraphNebulaFastApi(context);

    // ★ SeaweedFS：TreeGraph.FileStorageApi 的对象存储依赖
    //   (SeaweedMaster/Volume/Filer/S3 容器组，由 SeaweedFsExtension 声明)
    builder.AddSeaweedFs(context);

    // ★ 语义搜索基础设施（TreeGraph.SyncServices 的依赖，需先声明）
    builder.AddRabbitMq(context);
    builder.AddQdrant(context);

    // ★ vLLM Chat/Embedding 容器（MAF 依赖；语义搜索向量化依赖 vllm-embed:5719）
    //   必须在 AddTreeGraphSyncServices 之前声明，以便注入 Embedding__Endpoint 并 WaitFor。
    builder.AddVllm(context);

    // ★ TreeGraph 文件存储 API(独立微服务,固定端口 5326,
    //   复用 FileMetadataDb + SeaweedS3,与 EavApi 平级)
    //   必须在 AddTreeGraphEavApi 之前声明：EavApi 的 OrphanedFileCleanupService
    //   需要注入 FileStorageApi 端点地址。
    builder.AddTreeGraphFileStorageApi(context);

    // ★ EAV 动态类型核心 API(复用 TreeGraphDb,固定端口 5773)
    builder.AddTreeGraphEavApi(context);

    // ★ 搜索、向量同步/对账与图同步独立服务(固定端口 5775，等待核心迁移/健康完成)
    builder.AddTreeGraphSyncServices(context);

    // ★ TreeGraph.MafWfApi:MAF + Workflow 服务 API(vLLM 版,固定端口 5323,
    //   替代已停用的旧 MAFWorkFlowApi)
    builder.AddTreeGraphMafWfApi(context);

    builder.AddTreeGraphIdentityAdminApi(context);
    builder.AddTreeGraphBlazorWasm(context);
    builder.AddTreeGraphBlazorMaui(context);

    // ★ TreeGraph.Maui(MAUI+Blazor 混合模板起步项目,引用 EavApi 供后续服务发现)
    // builder.AddTreeGraphMaui(context);
    
    // builder.AddDiberyTreeService(context);
    // builder.AddDiberyMauiSky(context); // Dibery Maui Blazor

}

void MafRagApi()
{
    builder.AddVllm(context);
    builder.AddPostgres(context);
    builder.AddRedis(context);

    // ★ 不再需要 AddOllama —— Chat/Embedding 都走 vLLM
    // builder.AddOllama(context);

    // builder.AddFileStorageApi(context);
    builder.AddLiteGraph(context);
    builder.AddRerankerService(context);
    builder.AddMafVectorSearchApi(context);   // 向量搜索服务（需先于 MafSampleApi 声明）
    builder.AddMafSampleApi(context);

    // ★ 新增:MafRagApiService(泛型树形数据 API,复用 TreeDb,固定端口 5753)
    builder.AddMafRagApiService(context);
    
    builder.AddVllm(context);

    // ★ 新增:TreeGraph 前端 Blazor Server(固定端口 5763,调用 MafRagApiService)
    builder.AddMafRagTreeGraph(context);
}

void MafSampleApiOllama()
{
    builder.AddPostgres(context);
    builder.AddRedis(context);
    builder.AddOllama(context);

    builder.AddFileStorageApi(context);

    builder.AddLiteGraph(context);

    // ★ 再声明 RerankerService（注入环境变量给 MAFWorkFlowApi）
    builder.AddRerankerService(context);
    
    builder.AddMafSampleApi(context);  
    
    // builder.AddBlazorWeb(context);
}


void MafWorkFlowService()
{
    builder.AddPostgres(context);
    builder.AddRedis(context);
    // builder.AddNebulaGraph(context);
    // builder.AddWeaviate(context);
    builder.AddSeaweedFs(context);
    builder.AddOllama(context);

    builder.AddFileStorageApi(context);

    // builder.AddNornicDb(context); 
    builder.AddLiteGraph(context);

    // ★ 再声明 RerankerService（注入环境变量给 MAFWorkFlowApi）
    builder.AddRerankerService(context);
    
    builder.AddMafWorkFlowApi(context);
    
    builder.AddBlazorWeb(context);
}

void MafRag()
{
    // builder.AddPostgres(context);
    // builder.AddRedis(context);
    // builder.AddNebulaGraph(context);
    // builder.AddWeaviate(context);
    // builder.AddSeaweedFs(context);
    // builder.AddOllama(context);
    //
    // builder.AddMafRagService(context); 
}

void MafChat()
{
// // Add Redis cache resource for session persistence
//     var cache = builder.AddRedis("cache");
// //.WithPersistence()
// //.WithDataVolume();
//
// // Add Ollama container with persistent volume for model caching
//     var ollama = builder.AddOllama("ollama")
//         .WithDataVolume();
//
// // Add a model to Ollama (default: llama3.2:1b)
//     var ollamaModel = ollama.AddModel("chat-model", "qwen2.5:7b"); //llama3.2:1b phi4-mini qwen2.5-7b
//
// // Task.Delay(1000).Wait();
//
// // Add the API project with Redis and Ollama references
//     var api = builder.AddProject<Projects.MafStatefulApi>("api")
//         .WithReference(cache)
//         .WaitFor(cache)
//         .WithReference(ollamaModel)
//         .WaitFor(ollamaModel);
//
// // Add the Web project and reference the API
//     var web = builder.AddProject<Projects.MafStatefulApi_Web>("web")
//         .WaitFor(cache)
//         .WaitFor(ollama)
//         .WaitFor(ollamaModel)
//         .WithReference(api)
//         .WaitFor(api);
//
//
// // Add the Client project and reference the API
//     var client = builder.AddProject<Projects.MafStatefulApi_Client>("client")
//         .WaitFor(cache)
//         .WaitFor(ollama)
//         .WaitFor(ollamaModel)
//         .WaitFor(web)
//         .WithReference(api)
//         .WaitFor(api);
}

void AddService()
{
//     // 添加 Qwen3-ASR 容器，暴露 ASR 服务端口（假设是 8000）
//     // 使用 FunASR 官方镜像（CPU 版本，若需 GPU 加速可换 funasr-runtime-sdk-gpu:latest）
//     // var asrService = builder.AddDockerfile("qwen3-asr", "../FunAsrService")
//     //     .WithHttpEndpoint(port: 8000, targetPort: 8000, name: "asr-http")
//     //     .WithBindMount(@"D:\DiberyModelSky\Qwen--Qwen3-ASR-1.7B", "/app/model")
//     //     .WithBuildArg("BUILDKIT_PROGRESS", "plain");  // 显示完整构建日志
//
//     var compose = builder.AddDockerComposeEnvironment("production")
//         .WithDashboard(dashboardOptions => dashboardOptions.WithHostPort(8090));
//
//     // var context = new AppHostResourceContext();
//
//     // builder.AddKeycloak(context); // Keycloak
//     builder.AddPostgres(context); // Postgres
//     builder.AddRedis(context); // Redis
//     builder.AddOllama(context); // Ollama + embedding 
//     builder.AddNebulaStudio(context); // NebulaStudio
//
//     builder.AddMafStateful(context); // MafStateful
// // builder.AddMafAi(context); // MafAi
//
     builder.AddDiberyTreeService(context);
     builder.AddDiberyMauiSky(context); // Dibery Maui Blazor
//
//     // builder.AddFoundry(context); // Foundry Local
//
//     // builder.AddNebulaGraph(context); // NebulaGraph
//     // builder.AddNebulaGraphApiService(context); // NebulaGraphApiService
//     // builder.AddNebulaGraphFastApiService(context); // AddNebulaGraphFastApiService
//     // builder.AddNebulaApiProxyService(context); // NebulaApiProxyService
//
//     // builder.AddWeatherService(context); // WeatherApi
//
//
//     // builder.AddYarp(context); // Yarp
//     // builder.AddDevTunnel(context); // DevTunnel
//
//     // builder.AddMauiApp(context); // Maui Blazor
//
//     // builder.AddSemanticSearch(context);
//     // builder.AddNats(context); // Nats
//     // builder.AddTypesense(context); // Typesense
//     // builder.AddElasticsearch(context); // Elasticsearch
//     // builder.AddSeaweedFs(context); // SeaweedFS Service
//     // builder.AddQuestionService(context); // QuestionService, WeatherApi
//     // builder.AddQuestionElastic(context); // Elastic-Service
//     // builder.AddQustionTypesense(context); // SearchService
//     // builder.AddElasticKibana(context); // Kibana
//     // builder.AddRabbitMq(context); // RabbitMQ
//     // builder.AddBlazorWasm(context); // Blazor, BlazorGateway, BlazorWasmAppResource
}

/// <summary>标记协调构建资源已改为单线程 MSBuild（规避 WebAssembly SDK 自定义 TaskFactory 限制）。</summary>
internal sealed class SingleThreadedBuildAnnotation : IResourceAnnotation
{
    public static SingleThreadedBuildAnnotation Instance { get; } = new();
}

/// <summary>
/// 把 Aspire 协调构建资源上的 <c>-mt</c> 改写为 <c>-mt:false</c>。
/// 通过 <see cref="IDistributedApplicationEventingSubscriber"/> 注册，确保订阅顺序位于
/// Aspire 内置订阅者之后，从而在参数收集时覆盖其注入的多线程开关。
/// </summary>
internal sealed class SingleThreadedDotnetBuildSubscriber : IDistributedApplicationEventingSubscriber
{
    public Task SubscribeAsync(
        IDistributedApplicationEventing eventing,
        DistributedApplicationExecutionContext executionContext,
        CancellationToken cancellationToken)
    {
        eventing.Subscribe<BeforeResourceStartedEvent>((evt, _ct) =>
        {
            if (evt.Resource is ExecutableResource { Command: "dotnet" } resource
                && resource.Name.StartsWith("__dotnet-project-build", StringComparison.Ordinal)
                && !resource.TryGetLastAnnotation<SingleThreadedBuildAnnotation>(out _))
            {
                resource.Annotations.Add(new CommandLineArgsCallbackAnnotation(args =>
                {
                    for (var i = 0; i < args.Count; i++)
                    {
                        if (args[i] is "-mt")
                            args[i] = "-mt:false";
                    }
                }));
                resource.Annotations.Add(SingleThreadedBuildAnnotation.Instance);
            }

            return Task.CompletedTask;
        });

        return Task.CompletedTask;
    }
}