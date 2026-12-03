using QbtAutoUpdate.Core;
using QbtAutoUpdate.Platform;

namespace QbtAutoUpdate.Flows;

/// <summary>
/// The SYSTEM task refuses to install when the machine data folders are no longer owned by
/// Administrators (D-32), and it cannot say why: it writes nothing into folders it does not trust. The
/// user side runs the same check first (DECISIONS D-44), so nothing is downloaded or closed for an install
/// that would be refused, the reason is plain, and scheduled checks offer the repair once instead of
/// failing again every few hours.
/// </summary>
internal static class RepairGuard
{
    /// <summary>Why installs are blocked, or null. Folders this account may not read are left to SYSTEM.</summary>
    public static string? Problem(AppPaths paths) =>
        Acl.FindUntrustedMachineFolder(paths, unreadableIsUntrusted: false) is { } folder ? T.Format("RepairNeeded", folder) : null;

    /// <summary>
    /// True when the install must not start: the reason is said and the repair notification shown (once
    /// for scheduled checks, every time after a notification click).
    /// </summary>
    public static bool Blocks(FlowContext context, MachineConfig config, UserSettings user)
    {
        string? problem = Problem(context.Paths);
        if (problem is null)
        {
            if (user.RepairNotifiedAt is not null)
                Save(context, null);
            return false;
        }
        string message = T.Format("UpdNothingChanged", problem);
        context.Say(message);
        Announce(context, config, user, message);
        return true;
    }

    /// <summary>Offers the repair by notification, unless a scheduled check already did.</summary>
    public static void Announce(FlowContext context, MachineConfig config, UserSettings user, string message)
    {
        // A notification click is an explicit request: it always gets an answer.
        bool explicitRequest = context.Command.Verb == "activate";
        if (!explicitRequest && user.RepairNotifiedAt is { } shown)
        {
            context.Log.Info($"The repair was already offered at {shown:u}; not repeating it.");
            return;
        }
        context.NotifyRepairNeeded(config, user, message);
        if (context.ToastsEnabled)
            Save(context, DateTimeOffset.Now);
    }

    private static void Save(FlowContext context, DateTimeOffset? shown)
    {
        // Reloaded: TokenFor may just have written the file.
        UserSettings current = UserSettings.Load(context.Paths.UserConfigFile, []);
        (current with { RepairNotifiedAt = shown }).Save(context.Paths.UserConfigFile);
    }
}
