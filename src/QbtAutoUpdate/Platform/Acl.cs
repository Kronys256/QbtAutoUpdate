using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using QbtAutoUpdate.Core;

namespace QbtAutoUpdate.Platform;

public enum FolderTrust
{
    Trusted,
    /// <summary>Missing, a junction or link, or owned by someone else than SYSTEM or Administrators.</summary>
    Untrusted,
    /// <summary>This account may not read the owner.</summary>
    Unreadable,
}

/// <summary>
/// Access rules of %ProgramData%\QbtAutoUpdate (spec §4.1). Each folder gets an explicit, protected
/// list (no inheritance from ProgramData, whose defaults let users create folders and files).
/// </summary>
public static class Acl
{
    private static readonly SecurityIdentifier System = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);
    private static readonly SecurityIdentifier CreatorOwner = new(WellKnownSidType.CreatorOwnerSid, null);

    private const InheritanceFlags All = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

    /// <summary>Creates (or repairs) the machine data folders with their access rules.</summary>
    public static void SecureMachineData(AppPaths paths)
    {
        // Root, config.json, state.json, logs: administrators and SYSTEM write, users read.
        Apply(paths.MachineDataDir, ForMachineData());
        Directory.CreateDirectory(paths.MachineLogsDir);
        Apply(paths.WorkDir, ForWork());
        Apply(paths.InboxDir, ForInbox());
    }

    public static DirectorySecurity ForMachineData() => Protected(
        Rule(System, FileSystemRights.FullControl, All),
        Rule(Administrators, FileSystemRights.FullControl, All),
        Rule(Users, FileSystemRights.ReadAndExecute, All));

    /// <summary>SYSTEM and administrators only: the verified copy of the installer lives here.</summary>
    public static DirectorySecurity ForWork() => Protected(
        Rule(System, FileSystemRights.FullControl, All),
        Rule(Administrators, FileSystemRights.FullControl, All));

    /// <summary>
    /// Users may create files (not folders), and only their creator may touch a file afterwards, so
    /// users can neither read nor replace each other's requests.
    /// </summary>
    public static DirectorySecurity ForInbox() => Protected(
        Rule(System, FileSystemRights.FullControl, All),
        Rule(Administrators, FileSystemRights.FullControl, All),
        Rule(Users, FileSystemRights.CreateFiles | FileSystemRights.Traverse | FileSystemRights.ReadAttributes | FileSystemRights.Synchronize, InheritanceFlags.None),
        new FileSystemAccessRule(CreatorOwner, FileSystemRights.FullControl, InheritanceFlags.ObjectInherit, PropagationFlags.InheritOnly, AccessControlType.Allow));

    /// <summary>
    /// True when a non-administrator group could write in <paramref name="directory"/>. The SYSTEM task
    /// refuses to run a binary from such a folder.
    /// </summary>
    public static bool IsWritableByNonAdmins(string directory)
    {
        const FileSystemRights Write = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.WriteExtendedAttributes
                                       | FileSystemRights.WriteAttributes | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles
                                       | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
        SecurityIdentifier[] untrusted =
        [
            Users, CreatorOwner,
            new(WellKnownSidType.AuthenticatedUserSid, null),
            new(WellKnownSidType.WorldSid, null),
            new(WellKnownSidType.InteractiveSid, null),
        ];

        AuthorizationRuleCollection rules = new DirectoryInfo(directory).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier));
        return rules.OfType<FileSystemAccessRule>().Any(r =>
            r.AccessControlType == AccessControlType.Allow
            && untrusted.Contains(r.IdentityReference)
            && (r.FileSystemRights & Write) != 0
            // CREATOR OWNER inherit-only entries only apply to things the owner creates, not to this folder's files.
            && !(r.IdentityReference.Equals(CreatorOwner) && r.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)));
    }

    /// <summary>
    /// True for a real folder (not a junction or symbolic link) owned by SYSTEM or Administrators.
    /// A folder created beforehand by a user, or redirected elsewhere, must never receive SYSTEM's writes.
    /// </summary>
    public static bool IsTrustedDirectory(string directory) => CheckTrust(directory) == FolderTrust.Trusted;

    /// <summary>
    /// The owner check of <see cref="IsTrustedDirectory"/>, usable without elevation: users may read the
    /// owner of the data folder, but not that of work\ and inbox\ (<see cref="FolderTrust.Unreadable"/>).
    /// </summary>
    public static FolderTrust CheckTrust(string directory)
    {
        var info = new DirectoryInfo(directory);
        if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            return FolderTrust.Untrusted;
        IdentityReference? owner;
        try
        {
            owner = info.GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier));
        }
        catch (UnauthorizedAccessException)
        {
            return FolderTrust.Unreadable;
        }
        return owner is not null && (owner.Equals(System) || owner.Equals(Administrators)) ? FolderTrust.Trusted : FolderTrust.Untrusted;
    }

    /// <summary>
    /// The first machine data folder the SYSTEM task would refuse, or null. SYSTEM reads every owner; the
    /// user side leaves the folders it may not read to SYSTEM (<paramref name="unreadableIsUntrusted"/> false).
    /// </summary>
    public static string? FindUntrustedMachineFolder(AppPaths paths, bool unreadableIsUntrusted)
    {
        foreach (string directory in new[] { paths.MachineDataDir, paths.WorkDir, paths.InboxDir })
        {
            FolderTrust trust = CheckTrust(directory);
            if (trust == FolderTrust.Untrusted || (trust == FolderTrust.Unreadable && unreadableIsUntrusted))
                return directory;
        }
        return null;
    }

    /// <summary>
    /// Takes back a data folder that is no longer owned by Administrators (DECISIONS D-44), keeping its
    /// settings and logs. Only a real folder where nothing can redirect a write qualifies: no junction or
    /// symbolic link at any depth, no file with a second name elsewhere (hard link). The folder gets its
    /// owner and protected permissions back first, so whoever owned it can no longer change it; then every
    /// entry is given to Administrators and keeps inherited permissions only. False: delete it instead.
    /// </summary>
    public static bool TryReclaim(string directory, ILog log)
    {
        var root = new DirectoryInfo(directory);
        try
        {
            if (!root.Exists || root.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return false;
            // Checked before any change (a folder that will be deleted is left as it was), and again once
            // its former owner has lost the right to change the folder itself.
            if (!CollectPlainEntries(root, [], log))
                return false;
            root.SetAccessControl(ForMachineData());
            var entries = new List<FileSystemInfo>();
            if (!CollectPlainEntries(root, entries, log))
                return false;
            foreach (FileSystemInfo entry in entries)
                ResetToInherited(entry);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            log.Warn($"Could not take {directory} back: {ex.Message}");
            return false;
        }
    }

    /// <summary>Lists everything below <paramref name="directory"/>, parents first; false at the first link.</summary>
    private static bool CollectPlainEntries(DirectoryInfo directory, List<FileSystemInfo> entries, ILog log)
    {
        var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false };
        foreach (FileSystemInfo entry in directory.EnumerateFileSystemInfos("*", options))
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                log.Warn($"{entry.FullName} is a junction or a link.");
                return false;
            }
            if (entry is DirectoryInfo subdirectory)
            {
                entries.Add(subdirectory);
                if (!CollectPlainEntries(subdirectory, entries, log))
                    return false;
            }
            else
            {
                uint links = LinkCount(entry.FullName);
                if (links != 1)
                {
                    log.Warn($"{entry.FullName} has {links} names (hard link).");
                    return false;
                }
                entries.Add(entry);
            }
        }
        return true;
    }

    private static uint LinkCount(string file)
    {
        using SafeFileHandle handle = File.OpenHandle(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (!NativeMethods.GetFileInformationByHandle(handle, out NativeMethods.BY_HANDLE_FILE_INFORMATION information))
            throw new IOException($"Cannot read the link count of {file}: {Marshal.GetLastPInvokeErrorMessage()}");
        return information.nNumberOfLinks;
    }

    /// <summary>Administrators own it; explicit entries are removed and inheritance is turned back on.</summary>
    private static void ResetToInherited(FileSystemInfo entry)
    {
        if (entry is DirectoryInfo directory)
        {
            DirectorySecurity security = directory.GetAccessControl();
            ClearExplicitRules(security);
            directory.SetAccessControl(security);
        }
        else
        {
            var file = (FileInfo)entry;
            FileSecurity security = file.GetAccessControl();
            ClearExplicitRules(security);
            file.SetAccessControl(security);
        }
    }

    private static void ClearExplicitRules(FileSystemSecurity security)
    {
        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, false, typeof(SecurityIdentifier)))
            security.RemoveAccessRuleSpecific(rule);
        security.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
        security.SetOwner(Administrators);
    }

    private static void Apply(string directory, DirectorySecurity security)
    {
        var info = new DirectoryInfo(directory);
        if (!info.Exists)
            info.Create(security);
        else
            info.SetAccessControl(security);
    }

    private static DirectorySecurity Protected(params FileSystemAccessRule[] rules)
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.SetOwner(Administrators);
        foreach (FileSystemAccessRule rule in rules)
            security.AddAccessRule(rule);
        return security;
    }

    private static FileSystemAccessRule Rule(SecurityIdentifier who, FileSystemRights rights, InheritanceFlags inheritance) =>
        new(who, rights, inheritance, PropagationFlags.None, AccessControlType.Allow);
}
