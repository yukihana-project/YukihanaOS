// Yukihana OS 2026 Yukihana OS Contributors
// Licensed under the Apache License, Version 2.0. See LICENSE for details.

using Cosmos.Kernel.System.FileSystem;
using Yukihana.Core.Extensions.Security;
using Yukihana.Security;
using Yukihana.Shell.Execution;

namespace Yukihana.Shell.Commands;

public class SandboxCommand(ShellCommandRegistry registry) : IShellCommand
{
    public string Name => "sandbox";
    public IReadOnlyList<string> Aliases => [];
    public string Summary => "Enter a sandbox";
    public string Usage => "sandbox --root <dir> [--cap <name>[,<name>...]] [--name <label>] [--] <command> [args...]";
    public Capability RequiredCapabilities => Capability.None;
    public ShellCommandFlags Flags => ShellCommandFlags.None;

    public ShellCommandResult Execute(ShellCommandContext context)
    {
        IReadOnlyList<string> args = context.Arguments;

        string? root = null;
        string? name = null;
        List<string> capabilities = [];

        int i = 0;

        while (i < args.Count)
        {
            string arg = args[i];

            // Explicit end of sandbox options
            if (arg == "--")
            {
                i++;
                break;
            }

            // First positional argument is the command
            if (!arg.StartsWith('-'))
            {
                break;
            }

            switch (arg)
            {
                case "--root":
                    if (root is not null)
                    {
                        return new ShellCommandResult.Error(
                            "sandbox: --root specified more than once");
                    }

                    if (i + 1 >= args.Count ||
                        args[i + 1].StartsWith('-') ||
                        string.IsNullOrWhiteSpace(args[i + 1]))
                    {
                        return new ShellCommandResult.Error(
                            "sandbox: --root requires a directory");
                    }

                    root = args[++i];
                    break;

                case "--cap":
                    if (i + 1 >= args.Count ||
                        args[i + 1].StartsWith('-'))
                    {
                        return new ShellCommandResult.Error(
                            "sandbox: --cap requires capability names");
                    }

                    string[] names = args[++i].Split(
                        ',', StringSplitOptions.TrimEntries);

                    foreach (string capability in names)
                    {
                        if (string.IsNullOrWhiteSpace(capability))
                        {
                            return new ShellCommandResult.Error(
                                "sandbox: invalid capability name");
                        }

                        capabilities.Add(capability);
                    }

                    break;

                case "--name":
                    if (name is not null)
                    {
                        return new ShellCommandResult.Error(
                            "sandbox: --name specified more than once");
                    }

                    if (i + 1 >= args.Count ||
                        args[i + 1].StartsWith('-') ||
                        string.IsNullOrWhiteSpace(args[i + 1]))
                    {
                        return new ShellCommandResult.Error(
                            "sandbox: --name requires a label");
                    }

                    name = args[++i];
                    break;

                default:
                    return new ShellCommandResult.Error(
                        $"sandbox: unknown option '{arg}'");
            }

            i++;
        }

        if (root is null)
        {
            return new ShellCommandResult.Error(
                "sandbox: --root is required");
        }

        if (i >= args.Count || string.IsNullOrWhiteSpace(args[i]))
        {
            return new ShellCommandResult.Error(
                $"usage: {Usage}");
        }

        string command = args[i++];
        List<string> commandArgs = [];

        while (i < args.Count)
        {
            commandArgs.Add(args[i++]);
        }

        var capabilitySet = new CapabilitySet(
            capabilities.Select(Capability.ParseCapability)
                .Aggregate(Capability.None, (a, b) => a | b));

        var physicalRoot = context.Session.ResolvePath(root);

        if (!VfsManager.TryStat(physicalRoot, out VfsStat stat) || !stat.IsDirectory)
        {
            return new ShellCommandResult.Error(
                $"sandbox: {root}: no such directory");
        }

        if (!FsAccessService.Allows(physicalRoot, FsAccessMode.Execute))
        {
            return new ShellCommandResult.PermissionDenied(
                $"sandbox: {root}: permission denied");
        }

        SecurityContext current = Kernel.SecurityManager.Current;

        var sandbox = new Sandbox(Name: name ?? "unnamed", Root: physicalRoot, Ceiling: capabilitySet);

        if (current.Sandbox is not null)
        {
            sandbox = sandbox with { Ceiling = current.Sandbox.Ceiling.Intersect(capabilitySet) };
        }

        SecurityContext sandboxedContext = current.WithSandbox(sandbox);

        Kernel.SecurityManager.SetCurrent(sandboxedContext);
        try
        {
            ShellCommandDispatcher dispatcher = new(registry);
            ShellCommandLine line = new(command, [.. commandArgs]);

            return dispatcher.DispatchCommand(new ShellSession { User = context.Session.User }, line, context.In, context.Out, context.OutputIsTerminal);
        }
        finally
        {
            Kernel.SecurityManager.SetCurrent(current);
        }
    }
}
