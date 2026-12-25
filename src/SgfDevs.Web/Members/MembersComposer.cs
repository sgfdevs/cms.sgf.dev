using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;

namespace SgfDevs.Members;

public sealed class MembersComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.AddScoped<MemberConverter>();
        builder.Services.AddScoped<MemberTagDisplayService>();
        builder.Services.AddScoped<DirectoryHelper>();
        builder.Components().Append<SGFMemberIndexComponent>();
    }
}
