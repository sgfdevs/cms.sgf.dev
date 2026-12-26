using System.Threading.Tasks;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;

namespace SgfDevs.Configuration;

public sealed class DeliveryApiComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.PostConfigure<OpenApiOptions>("delivery", options =>
            options.AddDocumentTransformer((document, _, _) =>
            {
                // ASP.NET Core OpenAPI 10 checks setters for nullability, but these properties are getter-only.
                AllowNullReference(document, "ApiBlockItemModel", "settings");
                AllowNullReference(document, "ApiLinkModel", "route");
                AllowNullReference(document, "IApiMediaWithCropsBaseModel", "focalPoint");
                AllowNullReference(document, "IApiMediaWithCropsResponseBaseModel", "focalPoint");
                return Task.CompletedTask;
            }));
    }

    private static void AllowNullReference(OpenApiDocument document, string model, string field)
    {
        if (document.Components?.Schemas?.TryGetValue(model, out var schema) == true &&
            schema.Properties?.TryGetValue(field, out var property) == true &&
            property is OpenApiSchemaReference)
        {
            schema.Properties[field] = new OpenApiSchema
            {
                OneOf = [property, new OpenApiSchema { Type = JsonSchemaType.Null }]
            };
        }
    }
}
