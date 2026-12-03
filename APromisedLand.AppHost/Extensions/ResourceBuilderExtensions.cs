using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;

namespace APromisedLand.AppHost.Extensions;

internal static class ResourceBuilderExtensions
{
    internal static IResourceBuilder<DotnetProjectResource> WireIfPresent<T>(
        this IResourceBuilder<DotnetProjectResource> consumer,
        IResourceBuilder<T>? provider,
        bool waitFor = true)
        where T : class, IResourceWithConnectionString
    {
        if (provider is null)
            return consumer;

        consumer.WithReference(provider);

        if (waitFor)
            consumer.WaitFor(provider);

        return consumer;
    }
}