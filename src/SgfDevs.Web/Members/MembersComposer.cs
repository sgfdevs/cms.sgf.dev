using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;

namespace SgfDevs.Members;

public sealed class MembersComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.AddScoped<PasswordResetPageResolver>();
        builder.Services.AddScoped<ProfileImageStore>();
        builder.Services.AddSingleton<MemberConverter>();
        builder.Services.AddSingleton<MemberTagDisplayService>();
        builder.Services.AddScoped<MemberDirectory>();
        builder.Services.AddScoped<MemberSkills>();
        builder.Components().Append<SGFMemberIndexComponent>();
    }
}
