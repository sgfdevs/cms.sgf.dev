using System;
using Microsoft.AspNetCore.Http;
using Umbraco.Cms.Core.Scoping;

namespace SgfDevs.Members;

internal static class MemberSignInCookies
{
    public static void Enlist(IScopeContext? context, HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Identity writes Set-Cookie before Umbraco commits the transaction on scope disposal.
        var originalCookies = response.Headers.SetCookie;
        context.Enlist(nameof(MemberSignInCookies), completed =>
        {
            if (!completed)
            {
                response.Headers.SetCookie = originalCookies;
            }
        });
    }
}
