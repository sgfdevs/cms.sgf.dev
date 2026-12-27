using System;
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
    private static async Task<IMember?> GetApprovedMemberAsync(IMemberService members, Guid? memberKey)
    {
        if (memberKey == null)
        {
            return null;
        }

        // Unlike the ID and username lookups, GetByKeysAsync queries the current member record.
        var matches = await members.GetByKeysAsync([memberKey.Value]);
        return matches.SingleOrDefault(member => member.Key == memberKey && member.IsApproved);
    }

    public static async Task<MemberIdentityUser?> GetFreshIdentityAsync(
        IMemberService members, IUmbracoMapper mapper, MemberIdentityUser? identity)
    {
        if (identity is not { IsExternalOnly: false })
        {
            return null;
        }

        var member = await GetApprovedMemberAsync(members, identity.Key);
        return member == null ? null : mapper.Map<MemberIdentityUser>(member);
    }

    public static async Task<IMember?> GetSessionMemberAsync(
        IMemberService members, IUmbracoMapper mapper, Guid? memberKey)
    {
        var member = await GetApprovedMemberAsync(members, memberKey);
        if (member is not { IsLockedOut: true })
        {
            return member;
        }

        // Umbraco's mapper applies the configured expiry to the persisted lockout flag.
        var identity = mapper.Map<MemberIdentityUser>(member);
        return CanUseSession(identity) ? member : null;
    }

    public static bool MatchesStoredMember(MemberIdentityUser member, MemberIdentityUser? stored) =>
        stored is { IsApproved: true, IsExternalOnly: false } &&
        stored.SecurityStamp == member.SecurityStamp &&
        !string.IsNullOrWhiteSpace(member.PasswordHash) &&
        stored.PasswordHash == member.PasswordHash;

    public static bool CanUseSession([NotNullWhen(true)] MemberIdentityUser? identity) =>
        identity is { IsApproved: true, IsLockedOut: false };
}
