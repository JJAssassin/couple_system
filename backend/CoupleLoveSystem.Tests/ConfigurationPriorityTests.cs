using Microsoft.AspNetCore.Builder;
using Xunit;

namespace CoupleLoveSystem.Tests;

/// <summary>
/// 审计 7.1 回归：User Secrets 不得压制环境变量。
/// CreateBuilder 默认顺序是 appsettings → appsettings.{env} → UserSecrets(Development) → 环境变量 → 命令行；
/// 在 Program.cs 里再手动 AddUserSecrets 会把它追加到末尾，导致 Docker/生产注入的连接串被本机 secrets 静默覆盖。
/// </summary>
public class ConfigurationPriorityTests
{
    private const string Key = "ConnectionStrings__MySql";

    [Fact]
    public void CreateBuilder_默认配置链中环境变量优先于UserSecrets()
    {
        var previous = Environment.GetEnvironmentVariable(Key);
        const string fromEnv = "Server=env-host;Database=env-db;";
        Environment.SetEnvironmentVariable(Key, fromEnv);
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Development",
                ApplicationName = "CoupleLoveSystem.Api",
                ContentRootPath = FindApiRoot()
            });
            Assert.Equal(fromEnv, builder.Configuration["ConnectionStrings:MySql"]);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Key, previous);
        }
    }

    [Fact]
    public void Program_不得手动重复注册UserSecrets()
    {
        var program = File.ReadAllText(Path.Combine(FindApiRoot(), "Program.cs"));
        Assert.DoesNotContain("builder.Configuration.AddUserSecrets", program);
    }

    private static string FindApiRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CoupleLoveSystem.Api", "CoupleLoveSystem.Api.csproj")))
                return Path.Combine(dir.FullName, "CoupleLoveSystem.Api");
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("找不到 CoupleLoveSystem.Api 项目目录");
    }
}
