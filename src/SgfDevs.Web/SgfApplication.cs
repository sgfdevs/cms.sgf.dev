using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SgfDevs.Configuration;
using SgfDevs.Newsletter;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Infrastructure.DependencyInjection;
using Umbraco.Extensions;

namespace SgfDevs;

public static class SgfApplication
{
    public static async Task<WebApplication> CreateAsync(WebApplicationBuilder builder)
    {
        var umbracoBuilder = builder.CreateUmbracoBuilder()
            .AddBackOffice()
            .AddWebsite()
            .AddDeliveryApi()
            .AddComposers();

        if (!string.IsNullOrEmpty(builder.Configuration["Umbraco:Storage:Cdn:Url"]))
        {
            umbracoBuilder.AddCdnMediaUrlProvider();
        }

        if (builder.Environment.IsProduction())
        {
            DeployedSchema.Register(umbracoBuilder);
        }

        umbracoBuilder.ContentTypeFilters().Append<SingletonDocumentTypeFilter>();
        umbracoBuilder.SetServerRegistrar(new FixedServerRoleAccessor(builder.Configuration));
        umbracoBuilder.Build();

        builder.Services.AddHttpClient();
        builder.Services.AddHttpClient(nameof(NewsletterHelper))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

        var app = builder.Build();

        await app.BootUmbracoAsync();

        if (app.Environment.IsProduction())
        {
            await DeployedSchema.ImportAsync(app.Services);
        }

        return app;
    }
}
