# Changelog

All notable changes to QbtAutoUpdate. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and versions follow [Semantic Versioning](https://semver.org/). The release workflow publishes the section
of each version as its release notes.

## [1.2.0] - 2026-12-03

### Fixed

- Two updates of qBittorrent could run at once for the same user, for example the check that setup
  starts and "Update now" in the settings window. They shared one download folder, which the first one
  deleted when it finished: the second one then failed with "Could not find a part of the path
  '…setup.exe.asc.partial'". Updates now run one at a time. A second one says that an update is already
  running, and one that finds the release already installed by the other stops there.

### Added

- **New QbtAutoUpdate releases are announced.** Once a day at most, the scheduled check reads the latest
  release from GitHub and shows a notification once per release; its Download button opens the release
  page. The settings window offers the download too, and `status` shows the latest release. QbtAutoUpdate
  does not install itself: double-click the downloaded exe to upgrade, as before.

## [1.1.0] - 2026-12-03

### Fixed

- Updates stopped when `C:\ProgramData\QbtAutoUpdate` was no longer owned by administrators, for example
  after a change of owner in Explorer. The message only said that the update task "did not answer
  (0x00000005)". Every check also downloaded the installer and backed up the settings again. QbtAutoUpdate
  now checks the owner before downloading or closing anything, and says what is wrong.
- The Restart Manager request that closes qBittorrent passed its process start time at the wrong offset
  (structure layout). Closing worked in every test, but Windows now receives the real start time, which
  guards against a reused process ID.

### Added

- **Repair**: a notification button and a command in the settings window set QbtAutoUpdate up again with
  one administrator prompt. A data folder that lost its owner is taken back with its settings and logs,
  unless it contains junctions or links. Scheduled checks offer the repair once, not every few hours.
- `status` reports an untrusted data folder; exit code 8 means that QbtAutoUpdate needs a repair.

## [1.0.0] - 2026-10-23

First public release.

### Added

- **Setup window**: double-click the exe, choose "update automatically" or "ask me first with a
  notification", and accept one administrator prompt. Once installed, the same exe opens a settings
  window: on/off, mode, check now, previous version, logs, uninstall.
- **Automatic updates** of the official qBittorrent for Windows:
  - QbtAutoUpdate checks at logon and every 6 hours through Task Scheduler, with no resident process.
  - It installs the official installer from SourceForge after verifying its OpenPGP signature against
    qBittorrent's release key (fingerprint pinned).
  - It keeps the libtorrent series in use (1.2 or 2.x), including across 5.3.0, where the default build
    changed to libtorrent 2.1.
- **Clean shutdown and restart**: qBittorrent is asked to close through the Restart Manager (or its WebUI
  if configured) and is never killed by default. Resume data is saved, then qBittorrent restarts in the
  user's session with its instance options.
- **No administrator prompt after setup**: installs run in a SYSTEM scheduled task. Standard accounts can
  trigger it, but they cannot hand it anything it has not verified.
- **Notify mode**: a Windows notification with "Update now", "Later" (24 h) and "Skip this version".
- **Rollback** to the previous release, same libtorrent series. Automatic updates then skip the version
  that was rolled back.
- Settings backup before each update, and recreation of the Public desktop shortcut that the installer
  removes.
- English and French user interface, following the Windows display language.
- Command line for scripting: `status`, `check`, `update`, `setup`, `config`, `rollback`, `restart`,
  `webui`, `uninstall`.
- Self-contained single-file executables for x64 and ARM64 (about 13 MB each).

[1.2.0]: https://github.com/Kronys256/QbtAutoUpdate/releases/tag/v1.2.0
[1.1.0]: https://github.com/Kronys256/QbtAutoUpdate/releases/tag/v1.1.0
[1.0.0]: https://github.com/Kronys256/QbtAutoUpdate/releases/tag/v1.0.0
