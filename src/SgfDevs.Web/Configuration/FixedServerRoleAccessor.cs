using System;
using Microsoft.Extensions.Configuration;
using Umbraco.Cms.Core.Sync;

namespace SgfDevs.Configuration;

internal sealed class FixedServerRoleAccessor : IServerRoleAccessor
{
    public FixedServerRoleAccessor(IConfiguration configuration)
    {
        var serverRoleName = configuration["SGFDevs:ServerRole"] ?? nameof(ServerRole.Single);
        if (!Enum.TryParse(serverRoleName, false, out ServerRole serverRole) ||
            serverRole is ServerRole.Unknown ||
            !Enum.IsDefined(serverRole))
        {
            throw new InvalidOperationException(
                $"Unsupported SGFDevs:ServerRole value '{serverRoleName}'. " +
                $"Expected {nameof(ServerRole.Single)}, {nameof(ServerRole.SchedulingPublisher)}, or {nameof(ServerRole.Subscriber)}.");
        }

        CurrentServerRole = serverRole;
    }

    public ServerRole CurrentServerRole { get; }
}
