// Yukihana OS 2026 Yukihana OS Contributors
// Licensed under the Apache License, Version 2.0. See LICENSE for details.

using Cosmos.Kernel.System.FileSystem;
using Yukihana.Vfs;

namespace Yukihana.Security;

public enum FsAccessMode
{
    Read,
    Write,
    Execute
}

// Checks VFS mode bits and owner. When the VFS gives no usable mode, writes fall back to the capability check
// and reads and execute are allowed, as they were before this check existed
public static class FsAccessService
{
    // Filesystems whose drivers report a mode they do not store. Their chmod is ignored, so their modes are not trusted.
    // shortcut: FAT is the only one, drop it from this list once ext2 is mounted as root and stat/chmod behave on it
    private static readonly string[] s_modeless = ["fat"];

    // A mode without file-type bits means the filesystem reported no usable mode
    public static bool HasUsableMode(VfsStat stat) => (stat.Mode & VfsMode.FileTypeMask) != 0;

    public static string FilesystemOf(string path) => MountOf(path)?.Name ?? "unknown";

    private static VfsMount? MountOf(string path)
    {
        VfsMount? found = null;

        foreach (VfsMount mount in VfsManager.Mounts)
        {
            string point = mount.MountPoint.TrimEnd('/');

            if ((path == point || path.StartsWith(point + "/")) &&
                (found is null || point.Length > found.MountPoint.TrimEnd('/').Length))
            {
                found = mount;
            }
        }

        return found;
    }

    public static bool StoresPermissions(string path)
    {
        string filesystem = FilesystemOf(path);
        return !s_modeless.Contains(filesystem, StringComparer.OrdinalIgnoreCase);
    }

    public static bool Allows(string path, FsAccessMode access)
    {
        SecurityContext context = Kernel.SecurityManager.Current;

        if (!IsConfined(path))
        {
            return false;
        }

        if (context.Sandbox is not null)
        {
            if (access == FsAccessMode.Write && !context.Sandbox.Ceiling.Contains(Capability.WriteFilesystem))
            {
                return false;
            }
        }

        if (!VfsManager.TryStat(path, out VfsStat stat) || !HasUsableMode(stat) || !StoresPermissions(path))
        {
            return access != FsAccessMode.Write || CapabilityService.Has(Capability.WriteFilesystem);
        }

        if (context.IsRoot)
        {
            return true;
        }

        (VfsMode owner, VfsMode group, VfsMode other) = access switch
        {
            FsAccessMode.Read => (VfsMode.OwnerRead, VfsMode.GroupRead, VfsMode.OtherRead),
            FsAccessMode.Write => (VfsMode.OwnerWrite, VfsMode.GroupWrite, VfsMode.OtherWrite),
            _ => (VfsMode.OwnerExecute, VfsMode.GroupExecute, VfsMode.OtherExecute)
        };

        if (stat.Uid == context.EffectiveUser.Value)
        {
            return (stat.Mode & owner) != 0;
        }

        if (context.IsMemberOf(new GroupId(stat.Gid)))
        {
            return (stat.Mode & group) != 0;
        }

        return (stat.Mode & other) != 0;
    }

    // The owner may change the mode, anyone else needs the capability
    public static bool CanChangeMode(VfsStat stat)
        => stat.Uid == Kernel.SecurityManager.Current.EffectiveUser.Value ||
           CapabilityService.Has(Capability.ChangeMode);

    // A node that was just created or recreated belongs to the caller
    public static void AssignCallerOwner(string path, bool isDirectory)
    {
        SecurityContext context = Kernel.SecurityManager.Current;
        AssignOwner(path, isDirectory, context.EffectiveUser.Value, context.EffectiveGroup.Value);
    }

    // Best effort: if the filesystem does not support SetAttr for owners, the VFS default stays
    public static void AssignOwner(string path, bool isDirectory, uint uid, uint gid)
    {
        if (!StoresPermissions(path))
        {
            return;
        }

        VfsStat owner = default;
        owner.Uid = uid;
        owner.Gid = gid;

        if (isDirectory)
        {
            if (VfsManager.TryOpenDirectory(path, out IVfsDirectoryHandle? dir))
            {
                using IVfsDirectoryHandle handle = dir!;
                handle.TrySetAttr(SetAttrFlags.Uid | SetAttrFlags.Gid, in owner);
            }
        }
        else if (VfsManager.TryOpenFile(path, out IVfsFileHandle? file))
        {
            using IVfsFileHandle handle = file!;
            handle.TrySetAttr(SetAttrFlags.Uid | SetAttrFlags.Gid, in owner);
        }
    }

    public static bool IsConfined(string path)
    {
        SecurityContext context = Kernel.SecurityManager.Current;
        Sandbox? sandbox = context.Sandbox;

        if (sandbox is null)
        {
            return true;
        }

        if (path.Split('/').Any(p => p is "." or ".."))
        {
            return false;
        }

        // Compare where the paths really lead, as the VFS follows symlinks when it opens them
        if (!TryFollowLinks(sandbox.Root, out string root) || !TryFollowLinks(path, out string target))
        {
            return false;
        }

        string normilizedRoot = root.TrimEnd('/');
        return normilizedRoot.Length == 0 || target == normilizedRoot || target.StartsWith(normilizedRoot + "/", StringComparison.Ordinal);
    }

    // Replaces every symlink in the path with its target, the same way VfsManager resolves it.
    // Components that do not exist yet are kept as written. Fails if the links cannot be followed
    private static bool TryFollowLinks(string path, out string resolved)
    {
        // Matches the depth limit of VfsManager
        const int maxLinks = 8;
        resolved = path;

        for (int links = 0; links <= maxLinks; links++)
        {
            VfsMount? mount = MountOf(resolved);

            if (mount is null)
            {
                return true;
            }

            string walked = mount.MountPoint.TrimEnd('/');
            string[] parts = resolved[walked.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
            IVfsInode current = mount.Superblock.Root;
            string? next = null;

            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == ".")
                {
                    continue;
                }

                // A link target may contain "..", which VfsManager refuses to resolve
                if (parts[i] == "..")
                {
                    return false;
                }

                if (!current.InodeOperations.Lookup(current, parts[i], out IVfsInode? child))
                {
                    break;
                }

                if (child.InodeOperations.GetAttr(child, out VfsStat stat) && stat.IsSymbolicLink)
                {
                    if (!child.InodeOperations.TryReadLink(child, out string? link) || link is null)
                    {
                        return false;
                    }

                    next = link.StartsWith('/') ? link : $"{walked}/{link}";

                    if (i + 1 < parts.Length)
                    {
                        next = $"{next.TrimEnd('/')}/{string.Join('/', parts[(i + 1)..])}";
                    }

                    break;
                }

                current = child;
                walked = $"{walked}/{parts[i]}";
            }

            if (next is null)
            {
                return true;
            }

            resolved = next;
        }

        return false;
    }
}
