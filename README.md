# Camera Import Manager 1.3.0

The dashboard tracks camera bytes separately from storage verification. The app reads the camera into local storage while a second worker uploads unique files and a third reads back the final destinations. Matched entries on both cards share one verification. The numbers above each file type show verified entries out of total entries.

For this Windows PC, using the signed-in account's existing access to
`D:\Photos\X-T6`.

## Camera settings

Open Camera settings at the top of the dashboard. The X-T6 default works without registration. Connect a different camera in Windows Portable Devices file transfer mode, choose Add connected camera, select it, edit its name and save. Select only cameras you want to import automatically. An individual device profile overrides the default X-T6 profile. If Windows changes its device identifier, register the camera again. Connect one configured camera at a time.

Choose a base folder or enter individual local or UNC paths for JPEG, RAW, video, missing metadata and unknown files. Use dedicated folders. The importer scans these folders to identify existing files. The Folders menu opens individual locations. Two-slot verification requires both X-T6 slot folders to contain entries. For a camera with one storage area, clear that option. Complete verification still requires a stable inventory of all visible sources.

Type a filename pattern or choose a preset. The extension is automatic. For example, {camera}_{yyyy}{MM}{dd}_{original} produces X-T6_20270101_DSCF0123.JPG. Use {yyyy} or {yy} for year, {MM} for month, {dd} for day, {HH} for 24-hour time, {mm} for minutes, {ss} for seconds, {original} for the original stem and {camera} for your profile name. Matching JPEG and RAW patterns keep pairs together. Later collisions use _001, _002 and so on. A pattern requiring a missing date uses the missing metadata folder. Review patterns accept only camera and original tokens. Additional camera formats vary in metadata support, so use {original} for unsupported RAW or video dates.

Profiles are stored in %LOCALAPPDATA%\XT6Import\profiles.xml. Copy this file separately to preserve custom settings when rebuilding the PC. The source backup excludes personal settings. Saved changes apply to new sessions. Interrupted and staged sessions retain their original settings. Existing media is never reorganised by editing a profile.

## Local staging

In Camera settings, select the profile, change Local staging and click Save profiles. It defaults to on, including for older profiles. Changes apply to new imports. Interrupted imports and saved SSD queues keep their original mode.

- On: the app saves a local copy, lets you disconnect after SSD verification and finishes uploading in the background.
- Off: the app writes directly to a temporary file in the selected destination folder, then renames it or routes it to review. Keep the camera connected and the destinations online until verification completes. All source entries travel to storage, including duplicates, but only unique copies are kept. A disconnect can require another camera read.

Both modes keep small progress and checksum records in the existing local settings directory and verify final files. The original profile path is retained across the app rename.

## Build from GitHub

Clone the repository to a local Windows folder and open PowerShell there.
Run `./Build.ps1` before `./Install.ps1` to generate the application and
Windows interop library. Run `./Validate.exe` for disposable file checks.
The source repository excludes binaries and camera media. The checksum
manifest below applies to the packaged release on storage.

## Restore after a PC rebuild

1. Copy the release folder from the release folder to a local folder. Verify its files against SHA256.csv. Windows 64-bit with .NET Framework 4.8 and Windows Portable Devices is required.
2. In PowerShell in that folder, run .\Install.ps1. It copies the EXE and interop DLL into %LOCALAPPDATA%\Programs\CameraImportManager and creates a desktop shortcut and a sign-in shortcut for this user. Exit any older instance using the system tray before updating.
3. Launch Camera Import Manager from the desktop. At sign-in the app starts in the tray and shows the dashboard when the camera connects. Double-click the tray icon to show it. Closing the window exits the app. Use Minimise to tray to keep importing.
4. For source recovery, run .\Build.ps1 and then .\Validate.exe in a writable local copy before installing. The build generates interop from the installed Windows type library. Validate uses synthetic files and a random temporary directory. Inspect.exe is a read-only camera diagnostic. Run it only while the dashboard is closed.

## Import

Use USB CARD READER mode and a data cable. Leave the camera powered on. The app scans both slots. With local staging enabled, allow enough space on the PC for the entire shoot plus 512 MiB free. Staging uses %LOCALAPPDATA%\XT6Import\Staging. Files remain there until the entire import passes verification. When the app has rescanned both slots, verified the SSD copies and saved a recovery manifest, it closes the USB connection and tells you when you may switch off and disconnect. Keep the PC awake, the app running and the cards intact while storage finishes. If the network fails, the completed SSD queue can resume when the app restarts with no camera connected. Do not delete or modify the queue. JPEG and RAF dates use EXIF DateTimeOriginal, MOV and MP4 use the stored QuickTime movie header creation time without PC time zone conversion. Check camera clock settings. Files lacking usable dates or a known type go to REVIEW.

The app compares checksums with the final NAS files and rescans USB inventory. Scanning both copies of backup media takes time. Network interruption may leave a .partial file on the share. Complete matching partials are reused. Incomplete partials are never counted as verified media. Do not remove files during a transfer.

The X-T6 reported one External Memory store with two slot folders. The app cannot prove the camera exposes every card file. The Format on camera button opens instructions only after all USB entries pass verification. Confirm you have checked for any new or hidden files before using the camera menu. The camera itself requires confirmation separately for each slot. The app never formats or deletes camera media. Do not treat the visible-file count as permission to erase either card.

If the camera stops returning data, power it off and reconnect. After a minute without read progress the app requests cancellation. If the USB scan or read remains blocked for two minutes, the importer restarts itself. The partial file starts over. Keep the same cards and camera unchanged during recovery.

The current session in %LOCALAPPDATA%\XT6Import includes inventory.tsv and after.tsv for the two scans, staging.tsv for interrupted reads, ready.tsv for a verified SSD queue and reconciliation.tsv for the per-file comparison. The checkpoint is scoped to the camera and the listed paths, object IDs and sizes. A changed inventory starts a fresh read. The app always reads back the final destinations. A checkpoint cannot detect edits that leave all source identifiers and sizes unchanged. If the cards were edited, close the app and remove staging.tsv only if no ready.tsv exists before reconnecting. Keep the cards until the results have been reviewed.

To uninstall, exit through the tray and remove the two Camera Import Manager shortcuts and the app's local Programs\CameraImportManager folder. Leave the NAS media intact.
