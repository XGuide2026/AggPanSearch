using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using NLog.Web;
using System.IO;

namespace AggPanSearch.Web
{
    public class Program
    {
        public static void Main(string[] args)
        {
            CreateHostBuilder(args).Build().Run();
        }

        public static IHostBuilder CreateHostBuilder(string[] args) =>
            Host.CreateDefaultBuilder(args)
                .ConfigureWebHostDefaults(webBuilder => webBuilder
                    .UseUrls("http://*:5000")
                    .UseStartup<Startup>())
                .ConfigureAppConfiguration((hostingContext, config) =>
                {
                    // 后台「基础设置」写入的用户配置覆盖文件（AiConfig / RtbApi 等节）：
                    // 挂在默认 appsettings 之后、优先级最高，保存即热重载生效，不改原始带注释的 appsettings.*.json
                    // 路径可由 appsettings.*.json 的 UserConfig:FilePath 指定（如部署到独立可写目录），留空回退站点根目录，兼容旧版
                    string userConfigFile = hostingContext.Configuration["UserConfig:FilePath"];
                    if (string.IsNullOrWhiteSpace(userConfigFile))
                    {
                        userConfigFile = Path.Combine(hostingContext.HostingEnvironment.ContentRootPath, "UserConfig.json");
                    }
                    config.AddJsonFile(userConfigFile, optional: true, reloadOnChange: true);
                })
                .ConfigureLogging(logging =>
                   {
                       logging.ClearProviders();
                       logging.SetMinimumLevel(LogLevel.Trace);
                   }).UseNLog();
    }
}
