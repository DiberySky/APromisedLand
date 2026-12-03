namespace APromisedLand.AppHost.Extensions;

public static class MafAiExtension
{
    public static IDistributedApplicationBuilder AddMafAi(
        this IDistributedApplicationBuilder builder,
        AppHostResourceContext resourceContext) 
    {
        // Add the API project with Redis and Ollama references
        var mafStateful = builder.AddDotnetProject("MAF-Ai", "../MafAIService/MafAIService.csproj");

        if (resourceContext.Redis != null)
        {
            mafStateful.WithReference(resourceContext.Redis)
                .WaitFor(resourceContext.Redis);
        }

        if (resourceContext.ChatModel != null)
        {
            mafStateful.WithReference(resourceContext.ChatModel)
                .WaitFor(resourceContext.ChatModel);
        }

        // Add the Client project and reference the API
        builder.AddDotnetProject("Maf-Stateful-client", "../MafStatefulApi.Client/MafStatefulApi.Client.csproj")
            .WithReference(mafStateful)
            .WaitFor(mafStateful);
        
        return builder;
    }
}