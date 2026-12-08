using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Circuits;
using Xui.Core.DI;

#if BROWSER
var browserHost = Microsoft.AspNetCore.Components.WebAssembly.Hosting.WebAssemblyHostBuilder.CreateDefault(args).Build();
await Xui.Runtime.Browser.Actual.BrowserPlatform.InitializeAsync();
AppBootstrap.Run();
await browserHost.RunAsync();
return 0;
#elif !ANDROID
return AppBootstrap.Run();
#endif

public static class AppBootstrap
{
    public static int Run() => new HostBuilder()
        .UseRuntime()
        .ConfigureServices(services => services.AddScoped<MainWindow>().AddScoped<Application>())
        .Build()
        .Run<Application>();
}
