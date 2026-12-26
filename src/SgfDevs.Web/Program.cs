using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sentry.AspNetCore;
using SgfDevs;
using SgfDevs.Configuration;
using SgfDevs.HealthChecks;
using SgfDevs.Newsletter;
using Umbraco.Cms.Core;
using Umbraco.Extensions;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsEnvironment("Local"))
{
    builder.AddLocalDevelopment();
}
else
{
    builder.WebHost.UseSentry();
    builder.Services.AddOptions<SentryAspNetCoreOptions>()
        .Configure<IHttpContextAccessor>((options, accessor) =>
        {
            bool IsPrivateRequest()
            {
                var path = accessor.HttpContext?.Request.Path ?? PathString.Empty;
                return path.StartsWithSegments("/api/account") || path.StartsWithSegments("/api/newsletter");
            }

            options.SetBeforeSend(error => IsPrivateRequest() ? null : error);
            options.SetBeforeSendTransaction(transaction => IsPrivateRequest() ? null : transaction);
        });
}

builder.Services.AddHealthChecks()
    .AddCheck<ReadinessHealthCheck>("ready", tags: ["ready"]);
builder.Services.Configure<SiteFeaturesOptions>(builder.Configuration.GetSection("SGFDevs:Site"));
builder.Services.AddScoped<NewsletterHelper>();

var app = await SgfApplication.CreateAsync(builder);

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}

var healthCheckOptions = new HealthCheckOptions
{
    ResponseWriter = static (_, _) => Task.CompletedTask
};
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = static _ => false,
    ResponseWriter = healthCheckOptions.ResponseWriter
}).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = static check => check.Tags.Contains("ready"),
    ResponseWriter = healthCheckOptions.ResponseWriter
}).AllowAnonymous();
app.MapGet("/robots.txt", (IOptions<SiteFeaturesOptions> siteFeatures) =>
    Results.Text(
        siteFeatures.Value.SearchIndexingEnabled
            ? "User-agent: *\nAllow: /\n"
            : "User-agent: *\nDisallow: /\n",
        "text/plain"
    )
).AllowAnonymous();

app.Map("/", () => Results.LocalRedirect(Constants.System.DefaultUmbracoPath));

app.UseUmbraco()
    .WithMiddleware(u =>
    {
        u.UseBackOffice();
        u.UseWebsite();
    })
    .WithEndpoints(u => u.UseBackOfficeEndpoints());

await app.RunAsync();
