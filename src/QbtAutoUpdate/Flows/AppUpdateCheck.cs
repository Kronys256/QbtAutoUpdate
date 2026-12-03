using QbtAutoUpdate.Core;

namespace QbtAutoUpdate.Flows;

/// <summary>
/// After each check, looks for a newer QbtAutoUpdate (DECISIONS D-45): scheduled checks ask GitHub at
/// most once a day and announce each new release once, with a notification that opens its page.
/// Upgrading stays a double-click on the downloaded exe. This never changes the result of the check.
/// </summary>
internal static class AppUpdateCheck
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    public static async Task RunAsync(FlowContext context, CancellationToken cancellationToken)
    {
        try
        {
            await RunCoreAsync(context, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            context.Log.Warn($"Could not check for a newer QbtAutoUpdate: {ex.Message}");
        }
    }

    private static async Task RunCoreAsync(FlowContext context, CancellationToken cancellationToken)
    {
        // Scheduled runs (nobody watching) are the ones that notify; they are also the ones rate-limited.
        bool scheduled = context.ToastsEnabled;
        UserSettings user = UserSettings.Load(context.Paths.UserConfigFile, []);
        DateTimeOffset now = DateTimeOffset.Now;
        if (scheduled && user.AppCheckedAt is { } checkedAt && checkedAt > now - Interval && checkedAt <= now)
        {
            context.Log.Debug($"QbtAutoUpdate releases were checked at {checkedAt:u}; next check after {checkedAt + Interval:u}.");
            return;
        }

        QbtVersion? found = await context.AppUpdates.GetLatestAsync(cancellationToken).ConfigureAwait(false);
        if (found is not { } latest)
            return;

        QbtVersion current = AppUpdateSource.Current;
        if (latest <= current)
        {
            context.Log.Info($"QbtAutoUpdate {current} is the latest release.");
            if (!context.Command.DryRun)
                Save(context, latest, scheduled ? now : null, notified: null);
            return;
        }

        context.Log.Info($"QbtAutoUpdate {latest} is available (this is {current}).");
        if (!scheduled)
            context.Say(T.Format("AppUpdateAvailable", latest, current, AppUpdateSource.ReleasePage(latest)));
        if (context.Command.DryRun)
        {
            context.Say($"[dry-run] Would show \"QbtAutoUpdate {latest} is available\" once, with a Download button.");
            return;
        }

        bool announce = scheduled && user.AppNotifiedVersion != latest;
        if (announce)
        {
            MachineConfig config = MachineConfig.Load(context.Paths.ConfigFile, []);
            context.NotifyAppUpdate(config, latest, current);
        }
        else if (scheduled)
        {
            context.Log.Info($"QbtAutoUpdate {latest} was already announced; not repeating it.");
        }
        Save(context, latest, scheduled ? now : null, announce ? latest : null);
    }

    /// <summary>Remembers the latest release (the settings window offers it) and, for scheduled runs, when and what was announced.</summary>
    private static void Save(FlowContext context, QbtVersion latest, DateTimeOffset? checkedAt, QbtVersion? notified)
    {
        // Reloaded: TokenFor or the check may just have written the file.
        UserSettings current = UserSettings.Load(context.Paths.UserConfigFile, []);
        UserSettings updated = current with
        {
            AppLatestVersion = latest,
            AppCheckedAt = checkedAt ?? current.AppCheckedAt,
            AppNotifiedVersion = notified ?? current.AppNotifiedVersion,
        };
        if (updated != current)
            updated.Save(context.Paths.UserConfigFile);
    }

    /// <summary>The newer release seen by the last check, if this executable is older; no network.</summary>
    public static QbtVersion? KnownNewerRelease(UserSettings user) =>
        user.AppLatestVersion is { } latest && latest > AppUpdateSource.Current ? latest : null;
}
