// Yukihana OS 2026 Yukihana OS Contributors
// Licensed under the Apache License, Version 2.0. See LICENSE for details.

using Yukihana.Security;

namespace Yukihana.Core.Extensions.Security;

public static class CapabilityExtensions
{
    public static string ToCapabilityName(this Capability capability)
    {
        return capability switch
        {
            Capability.None => "none",
            Capability.MountFilesystem => "mount",
            Capability.Shutdown => "shutdown",
            Capability.ChangeMode => "chmod",
            Capability.ChangePermissions => "chown",
            Capability.ManageUsers => "users",
            Capability.WriteFilesystem => "write",
            Capability.All => "all",
        };
    }

    extension(Capability)
    {
        public static Capability ParseCapability(string name)
        {
            return name.ToLowerInvariant() switch
            {
                "mount" => Capability.MountFilesystem,
                "shutdown" => Capability.Shutdown,
                "chmod" => Capability.ChangeMode,
                "chown" => Capability.ChangePermissions,
                "users" => Capability.ManageUsers,
                "write" => Capability.WriteFilesystem,
                "all" => Capability.All,
                "none" => Capability.None,
                _ => throw new ArgumentException($"Unknown capability: {name}", nameof(name)),
            };
        }
    }
}
