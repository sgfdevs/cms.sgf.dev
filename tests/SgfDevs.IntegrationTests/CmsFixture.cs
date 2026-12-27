using System.Collections;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileSystemGlobbing;
using Microsoft.Extensions.Hosting;
using SgfDevs.Configuration;
using Umbraco.Cms.Infrastructure.Examine;
using Xunit;

namespace SgfDevs.IntegrationTests;

public sealed class CmsFixture : WebApplicationFactory<SiteFeaturesOptions>, IAsyncLifetime
{
    private const string SeaweedFs = "chrislusf/seaweedfs:4.48@sha256:4e61d15fd35994cb1e43e1e553dff106794841fd9a99ade2fc8c8bfce4d7872d";
    private const string Bucket = "sgf-fixtures";
    private const string AccessKey = "sgf-fixtures";
    private const string SecretKey = "sgf-fixtures-local-only";

    private static readonly string Source = Path.Combine(CommonDirectoryPath.GetSolutionDirectory(AppContext.BaseDirectory).DirectoryPath, "src");
    private readonly string _originalDirectory = Environment.CurrentDirectory;
    private readonly IDictionary _environment = Environment.GetEnvironmentVariables();
    private readonly object? _dataDirectory = AppDomain.CurrentDomain.GetData("DataDirectory");
    private readonly string? _dockerHost = GetLocalDockerHost();
    private readonly DirectoryInfo _install = Directory.CreateTempSubdirectory("sgf-cms-");
    private IContainer? _storage;
    private string ContentRoot => Path.Combine(_install.FullName, "SgfDevs.Web");

    public async ValueTask InitializeAsync()
    {
        IsolateProcess();
        CopyFixtures();
        ClientOptions.BaseAddress = new Uri("https://localhost");
        ClientOptions.AllowAutoRedirect = false;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        await StartStorageAsync(timeout.Token);
        await SeedAsync(timeout.Token);
        await WaitForContentAsync(timeout.Token);
    }

    private static string? GetLocalDockerHost()
    {
        var host = Environment.GetEnvironmentVariable("DOCKER_HOST");
        if (!string.IsNullOrEmpty(host))
        {
            var endpoint = new Uri(host, UriKind.Absolute);
            var local = endpoint.Scheme switch
            {
                "unix" => endpoint.Host.Length == 0 && endpoint.AbsolutePath.StartsWith('/'),
                "npipe" => host.StartsWith("npipe:////./pipe/", StringComparison.OrdinalIgnoreCase),
                "tcp" => endpoint.IsLoopback && endpoint.Port > 0,
                _ => false
            };
            if (!local)
            {
                throw new InvalidOperationException("CMS integration tests require a local DOCKER_HOST.");
            }

            return host;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var socket = Path.Combine(home, ".docker", OperatingSystem.IsMacOS() ? "run" : "desktop", "docker.sock");
        if (!File.Exists(socket))
        {
            return null;
        }

        var path = File.ResolveLinkTarget(socket, returnFinalTarget: true)?.FullName ?? socket;
        return $"unix://{path}";
    }

    private void IsolateProcess()
    {
        Environment.CurrentDirectory = _install.FullName;
        foreach (string key in _environment.Keys)
        {
            if (key.ToUpperInvariant() is not ("PATH" or "SYSTEMROOT" or "DOTNET_ROOT" or "LANG"))
            {
                Environment.SetEnvironmentVariable(key, null);
            }
        }

        string[] paths = ["HOME", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "DOTNET_CLI_HOME", "TMPDIR", "TEMP", "TMP"];
        foreach (var key in paths)
        {
            Environment.SetEnvironmentVariable(key, _install.FullName);
        }

        var data = Directory.CreateDirectory(Path.Combine(ContentRoot, "umbraco", "Data"));
        var database = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(data.FullName, "Umbraco.sqlite.db"),
            ForeignKeys = true
        };
        Environment.SetEnvironmentVariable("ConnectionStrings__umbracoDbDSN", database.ToString());
        Environment.SetEnvironmentVariable("ConnectionStrings__umbracoDbDSN_ProviderName", "Microsoft.Data.Sqlite");
        Environment.SetEnvironmentVariable("SGFDevs__EventSyncEnabled", "false");
        Environment.SetEnvironmentVariable("AWS__AccessKeyId", AccessKey);
        Environment.SetEnvironmentVariable("AWS__SecretAccessKey", SecretKey);
        Environment.SetEnvironmentVariable("AWS__ForcePathStyle", "true");
        Environment.SetEnvironmentVariable("Umbraco__Storage__AWSS3__Media__BucketName", Bucket);
        Environment.SetEnvironmentVariable("Umbraco__CMS__Global__Smtp__Host", "127.0.0.1");

        Environment.SetEnvironmentVariable("DOCKER_HOST", _dockerHost);
        Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", "Local");
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Local");
        Environment.SetEnvironmentVariable("DOTNET_CLI_TELEMETRY_OPTOUT", "1");
        Environment.SetEnvironmentVariable("AWS_EC2_METADATA_DISABLED", "true");
        Environment.SetEnvironmentVariable("SGF_SMTP_PORT", "1");
        Environment.SetEnvironmentVariable("HTTP_PROXY", "http://127.0.0.1:1");
        Environment.SetEnvironmentVariable("HTTPS_PROXY", "http://127.0.0.1:1");
        Environment.SetEnvironmentVariable("NO_PROXY", "localhost,127.0.0.1,::1");

        // UseStaticWebAssets otherwise loads the checkout's wwwroot through the build manifest.
        var manifest = Path.Combine(ContentRoot, "SgfDevs.Web.staticwebassets.runtime.json");
        Environment.SetEnvironmentVariable("ASPNETCORE_STATICWEBASSETS", manifest);

        // Umbraco scans xUnit as a CMS plugin and tries to load its optional xunit.abstractions reference.
        Environment.SetEnvironmentVariable("Umbraco__CMS__TypeFinder__AdditionalAssemblyExclusionEntries__0", "xunit.");
    }

    private static void CopyFixtures()
    {
        var files = new Matcher()
            .AddInclude("SgfDevs.Web/appsettings.json")
            .AddInclude("SgfDevs.Web/appsettings.Local.json")
            .AddInclude("SgfDevs.Web/wwwroot/images/og.jpg")
            .AddInclude("SgfDevs.Web/uSync/v18/usync.config")
            .AddInclude("SgfDevs.LocalSeeder/members.json")
            .AddInclude("SgfDevs.LocalSeeder/MediaFiles/**/*.svg")
            .AddInclude("SgfDevs.LocalSeeder/uSync/Content/*.config")
            .AddInclude("SgfDevs.LocalSeeder/uSync/Media/*.config");

        string[] schemas = ["ContentTypes", "DataTypes", "Languages", "MediaTypes", "MemberTypes", "RelationTypes", "Templates"];
        foreach (var schema in schemas)
        {
            files.AddInclude($"SgfDevs.Web/uSync/v18/{schema}/*.config");
        }

        foreach (var file in files.GetResultsInFullPath(Source))
        {
            var target = Path.GetRelativePath(Source, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    private async Task StartStorageAsync(CancellationToken token)
    {
        _storage = new ContainerBuilder(SeaweedFs)
            .WithCommand("mini", "-dir=/data")
            .WithEnvironment("AWS_ACCESS_KEY_ID", AccessKey)
            .WithEnvironment("AWS_SECRET_ACCESS_KEY", SecretKey)
            .WithEnvironment("S3_BUCKET", Bucket)
            .WithTmpfsMount("/data")
            .WithPortBinding(8333, assignRandomHostPort: true)
            .WithCreateParameterModifier(create =>
                create.HostConfig!.PortBindings!["8333/tcp"]!.Single()!.HostIP = "127.0.0.1")
            .Build();

        await _storage.StartAsync(token);
        var port = _storage.GetMappedPublicPort(8333);
        Environment.SetEnvironmentVariable("SGF_MEDIA_PORT", port.ToString());

        using var s3 = new AmazonS3Client(new BasicAWSCredentials(AccessKey, SecretKey), new AmazonS3Config
        {
            ServiceURL = $"http://127.0.0.1:{port}",
            ForcePathStyle = true,
            AuthenticationRegion = "us-east-1",
            MaxErrorRetry = 0
        });

        var request = new ListObjectsV2Request { BucketName = Bucket };
        while (true)
        {
            try
            {
                var response = await s3.ListObjectsV2Async(request, token);
                if (response.HttpStatusCode != HttpStatusCode.OK || response.KeyCount != 0)
                {
                    throw new InvalidOperationException("Expected a fresh, empty media bucket.");
                }

                return;
            }
            catch (Exception ex) when (ex is HttpRequestException
                or HttpIOException
                or NoSuchBucketException
                or IOException { InnerException: SocketException { SocketErrorCode: SocketError.ConnectionReset } })
            {
                await Task.Delay(300, token);
            }
        }
    }

    private static async Task SeedAsync(CancellationToken token)
    {
        var configuration = typeof(CmsFixture).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        var assembly = Path.Combine(Source, "SgfDevs.LocalSeeder", "bin", configuration, "net11.0", "SgfDevs.LocalSeeder.dll");
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.GetFullPath("SgfDevs.LocalSeeder"),
            ArgumentList = { assembly }
        };
        using var seeder = Process.Start(start)!;
        try
        {
            await seeder.WaitForExitAsync(token);
        }
        catch (OperationCanceledException)
        {
            seeder.Kill(entireProcessTree: true);
            await seeder.WaitForExitAsync(CancellationToken.None);
            throw;
        }

        if (seeder.ExitCode != 0)
        {
            throw new InvalidOperationException($"Local seeder exited with code {seeder.ExitCode}.");
        }
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.UseEnvironment("Local");
        builder.UseContentRoot(ContentRoot);
        return base.CreateHost(builder);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContentRoot(ContentRoot);
    }

    private async Task WaitForContentAsync(CancellationToken token)
    {
        var rebuilder = Services.GetRequiredService<IIndexRebuilder>();
        await rebuilder.RebuildIndexesAsync(onlyEmptyIndexes: true, delay: TimeSpan.Zero, useBackgroundThread: false);

        using var client = CreateClient();
        const string query = "/umbraco/delivery/api/v2/content?filter=contentType:home,siteSettings&take=2";
        while (true)
        {
            var result = await client.GetFromJsonAsync<JsonElement>(query, token);
            var types = result.GetProperty("items").EnumerateArray()
                .Select(item => item.GetProperty("contentType").GetString()).ToList();
            if (types.Contains("home") && types.Contains("siteSettings"))
            {
                return;
            }

            await Task.Delay(500, token);
        }
    }

    public override async ValueTask DisposeAsync()
    {
        try
        {
            await using var storage = _storage;
            await base.DisposeAsync();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            AppDomain.CurrentDomain.SetData("DataDirectory", _dataDirectory);
            Environment.CurrentDirectory = _originalDirectory;
            var currentKeys = Environment.GetEnvironmentVariables().Keys.Cast<string>();
            foreach (var key in currentKeys.Union(_environment.Keys.Cast<string>()))
            {
                Environment.SetEnvironmentVariable(key, (string?)_environment[key]);
            }

            _install.Delete(recursive: true);
        }
    }
}
