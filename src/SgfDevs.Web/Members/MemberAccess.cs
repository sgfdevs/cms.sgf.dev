using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Umbraco.Cms.Core.Mapping;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;

namespace SgfDevs.Members;

internal static class MemberAccess
{
    public static async Task<MemberIdentityUser?> GetApprovedIdentityAsync(
        IMemberService members, IUmbracoMapper mapper, MemberIdentityUser? candidate)
    {
        var member = await GetApprovedMemberAsync(members, candidate);
        return member == null ? null : mapper.Map<MemberIdentityUser>(member);
    }

    public static async Task<IMember?> GetSessionMemberAsync(
        IMemberService members, IUmbracoMapper mapper, MemberIdentityUser? candidate)
    {
        var member = await GetApprovedMemberAsync(members, candidate);
        if (member is not { IsLockedOut: true })
        {
            return member;
        }

        // Umbraco's mapper applies the configured expiry to the persisted lockout flag.
        var identity = mapper.Map<MemberIdentityUser>(member);
        return CanUseSession(identity) ? member : null;
    }

    public static bool CanUseSession([NotNullWhen(true)] MemberIdentityUser? identity) =>
        identity is { IsApproved: true, IsLockedOut: false };

    private static async Task<IMember?> GetApprovedMemberAsync(IMemberService members, MemberIdentityUser? candidate)
    {
        if (candidate == null)
        {
            return null;
        }

        // Unlike the ID and username lookups, GetByKeysAsync queries the current member record.
        var matches = await members.GetByKeysAsync([candidate.Key]);
        return matches.SingleOrDefault(member => member.Key == candidate.Key && member.IsApproved);
    }
}
