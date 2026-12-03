using Microsoft.JSInterop;

namespace APromisedLand.Razor
{
    // This class provides an example of how JavaScript functionality can be wrapped
    // in a .NET class for easy consumption. The associated JavaScript module is
    // loaded on demand when first needed.
    //
    // This class can be registered as scoped DI service and then injected into Blazor
    // components for use.

    public class ExampleJsInterop(IJSRuntime jsRuntime) : IAsyncDisposable
    {
        private readonly Lazy<Task<IJSObjectReference>> moduleTask = new(async () =>
        {
            try
            {
                return await jsRuntime.InvokeAsync<IJSObjectReference>(
                    "import", "./_content/APromisedLand.Razor/exampleJsInterop.js");
            }
            catch (JSException ex)
            {
                throw new InvalidOperationException("无法加载 exampleJsInterop.js。", ex);
            }
        });

        public async ValueTask<string> Prompt(string message)
        {
            var module = await moduleTask.Value;
            try
            {
                return await module.InvokeAsync<string>("showPrompt", message);
            }
            catch (JSException ex)
            {
                throw new InvalidOperationException("调用 showPrompt 失败。", ex);
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (moduleTask.IsValueCreated)
            {
                var module = await moduleTask.Value;
                await module.DisposeAsync();
            }
        }
    }
}
