using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Umbraco.Cms.Api.Delivery.Controllers.Content;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;

namespace SgfDevs.Configuration;

public sealed class DeliveryApiComposer : IComposer, IControllerModelConvention
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.Configure<MvcOptions>(options => options.Conventions.Add(this));
        builder.Services.PostConfigure<OpenApiOptions>("delivery", options =>
            options.AddDocumentTransformer((document, _, _) =>
            {
                // ASP.NET Core OpenAPI 10 checks setters for nullability, but these properties are getter-only.
                AllowNullReference(document, "ApiBlockItemModel", "settings");
                AllowNullReference(document, "ApiLinkModel", "route");
                AllowNullReference(document, "IApiMediaWithCropsBaseModel", "focalPoint");
                AllowNullReference(document, "IApiMediaWithCropsResponseBaseModel", "focalPoint");

                if (document.Components?.Schemas?.TryGetValue("PresentationContentPropertiesModel", out var presentation) == true)
                {
                    presentation.Properties?.Add("parentEventId", new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        Format = "uuid",
                        Description = "Direct parent event ID for eventPresentations queries."
                    });
                }

                return Task.CompletedTask;
            }));
    }

    public void Apply(ControllerModel controller)
    {
        if (controller.ControllerType == typeof(QueryContentApiController))
        {
            controller.Filters.Add(new TypeFilterAttribute<EventPresentationsFilter>());
        }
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
