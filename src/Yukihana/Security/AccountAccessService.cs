// Yukihana OS 2026 Yukihana OS Contributors
// Licensed under the Apache License, Version 2.0. See LICENSE for details.

namespace Yukihana.Security;

// User-level checks against the calling thread's security context
public static class AccountAccessService
{
    private const string SudoersGroup = "wheel";

    public static bool CanManageUsers()
        => CapabilityService.Has(Capability.ManageUsers);

    public static bool IsCurrentUser(UserId user)
        => Kernel.SecurityManager.Current.EffectiveUser == user;

    // Root never needs to be in the sudoers group or to prove its password again
    public static bool IsRealRoot()
        => Kernel.SecurityManager.Current.RealUser == UserId.Root;

    public static bool IsSudoer(User user)
    {
        Group? sudoers = GroupManager.GetGroup(SudoersGroup);

        return sudoers is not null &&
               (user.PrimaryGroup == sudoers.Id || user.SupplementaryGroups.Contains(sudoers.Id));
    }

    public static bool CanElevate()
    {
        SecurityContext current = Kernel.SecurityManager.Current;

        return current.Sandbox is null;
    }
}
