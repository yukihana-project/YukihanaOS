// Yukihana OS 2026 Yukihana OS Contributors
// Licensed under the Apache License, Version 2.0. See LICENSE for details.

namespace Yukihana.Security;

// Capability checks against the calling thread's security context
public static class CapabilityService
{
    public static bool Has(Capability capability)
        => Kernel.SecurityManager.Current.HasCapability(capability);

    public static bool HasAll(Capability capabilities)
        => Kernel.SecurityManager.Current.HasAllCapabilities(capabilities);
}
