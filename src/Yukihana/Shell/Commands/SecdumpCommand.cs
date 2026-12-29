// Yukihana OS 2026 Yukihana OS Contributors
// Licensed under the Apache License, Version 2.0. See LICENSE for details.

using Yukihana.Core.Extensions.Security;
using Yukihana.Security;
using Yukihana.Shell.Execution;

namespace Yukihana.Shell.Commands;

// Test command: prints what the dispatched command actually sees. It shows the physical sandbox root, so debug builds only
public sealed class SecdumpCommand : IShellCommand
{
    public string Name => "secdump";
    public IReadOnlyList<string> Aliases => [];
    public string Summary => "Dump the security context, sandbox and session (debug)";
    public string Usage => "secdump";
    public Capability RequiredCapabilities => Capability.None;
    public ShellCommandFlags Flags => ShellCommandFlags.None;

    public ShellCommandResult Execute(ShellCommandContext context)
    {
        SecurityContext security = Kernel.SecurityManager.Current;
        ShellSession session = context.Session;
        TextWriter output = context.Out;

        output.WriteLine("identity:");
        output.WriteLine($"  real:           {User(security.RealUser)}, {Group(security.RealGroup)}");
        output.WriteLine($"  effective:      {User(security.EffectiveUser)}, {Group(security.EffectiveGroup)}");
        output.WriteLine($"  saved:          {User(security.SavedUser)}, {Group(security.SavedGroup)}");
        output.WriteLine($"  supplementary:  {string.Join("; ", security.SupplementaryGroups.OrderBy(g => g.Value).Select(Group))}");
        output.WriteLine($"  is root:        {security.IsRoot}");
        output.WriteLine($"  real root:      {AccountAccessService.IsRealRoot()}");
        output.WriteLine($"  can elevate:    {AccountAccessService.CanElevate()}");

        output.WriteLine("capabilities:");
        output.WriteLine($"  current:        {Capabilities(security.Capabilities)}");
        output.WriteLine($"  saved:          {Capabilities(security.SavedCapabilities)}");

        if (security.Sandbox is { } sandbox)
        {
            output.WriteLine("sandbox:");
            output.WriteLine($"  name:           {sandbox.Name}");
            output.WriteLine($"  root:           {sandbox.Root}");
            output.WriteLine($"  ceiling:        {Capabilities(sandbox.Ceiling)}");
        }
        else
        {
            output.WriteLine("sandbox:          none");
        }

        string cwd = session.ResolvePath(session.CurrentDirectory);
        string access = string.Concat(
            FsAccessService.Allows(cwd, FsAccessMode.Read) ? "r" : "-",
            FsAccessService.Allows(cwd, FsAccessMode.Write) ? "w" : "-",
            FsAccessService.Allows(cwd, FsAccessMode.Execute) ? "x" : "-");

        output.WriteLine("session:");
        output.WriteLine($"  user:           {session.User.Name} (uid {session.User.Id})");
        output.WriteLine($"  cwd:            {session.CurrentDirectory}");
        output.WriteLine($"  cwd physical:   {cwd}");
        output.WriteLine($"  cwd filesystem: {FsAccessService.FilesystemOf(cwd)}");
        output.WriteLine($"  cwd access:     {access}");
        output.WriteLine($"  thread:         {Environment.CurrentManagedThreadId}");
        output.WriteLine($"  tty output:     {context.OutputIsTerminal}");

        return ShellCommandResult.Ok;
    }

    private static string User(UserId id)
        => $"uid {id} ({UserManager.GetUser(id)?.Name ?? "?"})";

    private static string Group(GroupId id)
        => $"gid {id} ({GroupManager.GetGroup(id)?.Name ?? "?"})";

    // ToCapabilityName only handles single flags, so a combined set is listed flag by flag
    private static string Capabilities(CapabilitySet set)
    {
        string names = set.Value switch
        {
            Capability.None => "none",
            Capability.All => "all",
            _ => string.Join(",", Enum.GetValues<Capability>()
                .Where(c => c is not (Capability.None or Capability.All) && set.Contains(c))
                .Select(c => c.ToCapabilityName()))
        };

        return $"{names} (0x{(ulong)set.Value:X})";
    }
}
