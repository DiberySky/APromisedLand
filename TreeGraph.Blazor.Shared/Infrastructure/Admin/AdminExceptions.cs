using System.Net;

namespace TreeGraph.Blazor.Infrastructure.Admin;

public class AdminApiException(HttpStatusCode statusCode, string message) : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
}

public sealed class StepUpRequiredException() : Exception("需要重新认证后再执行此操作。");
