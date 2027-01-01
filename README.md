# X-T6 Import Manager 1.0.2

The first stage tracks source bytes, including each card copy. The second tracks bytes read from unique destinations on storage. Matched entries on both cards are credited together. The last stage compares the USB inventory again. Only a successful final check displays overall completion. JPEG, RAW, video and other counters include every source entry. Prior imports count as existing copies, not additional duplicate exposures.

For this Windows PC, using the signed-in account's existing access to
`D:\Photos\X-T6`.

## Build from GitHub

Clone the repository to a local Windows folder and open PowerShell there.
Run `./Build.ps1` before `./Install.ps1` to generate the application and
Windows interop library. Run `./Validate.exe` for disposable file checks.
The source repository excludes binaries and camera media. The checksum
manifest below applies to the packaged release on storage.

## Restore after a PC rebuild

1. Copy the release folder from the release folder to a local folder. Verify its files against SHA256.csv. Windows 64-bit with .NET Framework 4.8 and Windows Portable Devices is required.
2. In PowerShell in that folder, run .\Install.ps1. It copies the EXE and interop DLL into %LOCALAPPDATA%\Programs\XT6Import and creates a desktop shortcut and a sign-in shortcut for this user. Exit any older instance using the system tray before updating.
3. Launch X-T6 Import Manager from the desktop. At sign-in the app starts in the tray and shows the dashboard when the camera connects. Double-click the tray icon to show it. Closing the window exits the app. Use Minimise to tray to keep importing.
4. For source recovery, run .\Build.ps1 and then .\Validate.exe in a writable local copy before installing. The build generates interop from the installed Windows type library. Validate uses synthetic files and a random temporary directory. Inspect.exe is a read-only camera diagnostic. Run it only while the dashboard is closed.

## Import

Use USB CARD READER mode and a data cable. Leave the camera powered on. The app scans both slots and uses one local temporary file at a time. Keep space for the largest single video on the PC. JPEG and RAF dates use EXIF DateTimeOriginal, MOV and MP4 use the stored QuickTime movie header creation time without PC time zone conversion. Check camera clock settings. Files lacking usable dates or a known type go to REVIEW.

The app compares checksums with the final NAS files and rescans USB inventory. Scanning both copies of backup media takes time. Network interruption may leave a .partial file on the share. Complete matching partials are reused. Incomplete partials are never counted as verified media. Do not remove files during a transfer.

The X-T6 reported one External Memory store with two slot folders. The app cannot prove the camera exposes every card file. Formatting stays locked even when all USB-visible files match. The app never formats or deletes camera media. Do not treat the visible-file count as permission to erase either card.

If the camera stops returning data, power it off and reconnect. After a minute without read progress the app requests cancellation. If the USB scan or read remains blocked for two minutes, the importer restarts itself. The partial file starts over. Keep the same cards and camera unchanged during recovery.

The current session in %LOCALAPPDATA%\XT6Import includes inventory.tsv and after.tsv for the two scans, active.tsv for interrupted transfers and reconciliation.tsv for the per-file comparison. The checkpoint is scoped to the camera and the listed paths, object IDs and sizes. A changed inventory starts a fresh read. The app always reads back the final destinations. A checkpoint cannot detect edits that leave all source identifiers and sizes unchanged. If the cards were edited, close the app and remove active.tsv before reconnecting. Keep the cards until the results have been reviewed.

To uninstall, exit through the tray and remove the two X-T6 Import Manager shortcuts and the app's local Programs\XT6Import folder. Leave the NAS media intact.
