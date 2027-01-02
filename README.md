# Camera Import Manager

Plug in your camera to copy photos and videos to your Windows PC or a network drive. Camera Import Manager sorts files by type, applies your naming rules and uses SHA-256 to check saved files. The dashboard shows when you can unplug and when the entire import is verified.

If you shoot RAW + JPEG to two cards, one photo can appear as four files. The app keeps one JPEG and one RAW when the copies match, and accounts for all four in the verification report.

> [!WARNING]
> **Formatting an SD card can permanently erase your photos and videos.** Camera Import Manager only verifies files the camera exposes over USB. A successful import cannot rule out hidden files or damage already present on the card. Before formatting either card, check the [verification report](#3-check-the-results), open representative files from the destination and confirm you have a second verified copy on separate storage. If anything is missing or uncertain, keep both cards intact.

[How to install](#how-to-install) · [Dashboard](#reading-the-dashboard) · [First import](#your-first-import) · [Format cards on camera](#how-the-format-on-camera-button-works) · [File naming](#file-naming) · [Recovery](#recovery-and-maintenance) · [Licence](#licence-and-disclaimer)

![Light dashboard during a sample import with camera, destination and verification progress, file counts and transfer rates](docs/screenshots/dashboard.png)

*Sample import in light mode. All filenames, paths and progress figures shown here are examples.*

## How to install

You'll need **64-bit Windows**, **.NET Framework 4.8**, Windows Portable Devices support and a USB data cable. Your Windows account needs read and write access to the destination folders.

1. Leave the camera disconnected while you set up the app. If you're upgrading, exit the running copy from the system tray.
2. On GitHub, select **Code → Download ZIP** and extract it to a writable folder, or clone the repository with Git.
3. Open PowerShell in the folder containing `Build.ps1` and run these commands in order.

   ```powershell
   .\Build.ps1
   .\Install.ps1
   ```

4. Launch **Camera Import Manager** from the desktop shortcut. The app also starts in the system tray when you sign in.

The build creates the Windows executable and camera interface locally. To run the optional checks with disposable sample files, run `.\Validate.exe` after building.

> **On first launch**, confirm your folders in **Camera settings** and click **Save profiles**. The X-T6 defaults to **Pictures → Camera Imports → X-T6**. You can choose a local or network folder. Cancelling setup closes the app before any import starts.

## Reading the dashboard

The three panels measure different parts of the import. They can progress at different speeds.

| Panel | What it measures |
| --- | --- |
| **Camera to SSD** or **Camera read** | Bytes read in the current transfer plan. The time estimate covers the remaining camera reads. |
| **Destination** | Source entries saved or matched to a copy already in the destination. Duplicates can advance this counter without writing more data. |
| **Verification** | Entries whose saved copies passed the checksum check. Windows reads the saved files, including files on network drives. |

**Wait for the disconnect message.** With local staging on, the app checks the SSD after camera reads reach 100%. Once **Safe to disconnect** appears, you can unplug while the PC finishes saving and verifying files. Keep the app running and the cards intact. With staging off, stay connected until the import completes.

![Dark dashboard showing Safe to disconnect with destination transfers and verification still underway](docs/screenshots/dashboard-dark.png)

- Use **Dark mode** or **Light mode** in the header. The app remembers your preference.
- The graphs show recent throughput. The file activity header tracks elapsed time, duplicates, previous entries and errors.
- Click **Following latest** to pause automatic scrolling while you inspect a row. Click **Follow latest** to resume. Double-click a saved file to locate it in Explorer.

## Your first import

### 1. Set up a camera profile

The screenshots use example folders on drive D. To change your choices later, open **Camera settings**. The Fujifilm X-T6 has a built-in profile. For another compatible camera, connect it in USB file transfer mode, select **Add connected camera…** and choose the device. Connect one configured camera at a time.

- **Choose base folder…** sets up all five destinations together. Use the **…** beside any row to change just that folder.
- **Require both X-T6 slots** expects files in both slots. Clear it if you're using one card.
- **Local staging** controls when you can unplug. Choose a mode below, check the filename previews and select **Save profiles**.
- **Incremental imports** can save time when the cards still contain files from a previous import. This is off by default.

![Camera profile editor with incremental imports, local staging, destination folders, filename patterns and previews](docs/screenshots/camera-settings.png)

| Local staging | How it works | When to disconnect |
| --- | --- | --- |
| **On** (default) | Stages new media on the PC immediately. Uploads can run alongside staging after you approve them. Allow space for the shoot plus 512 MiB. | Wait for the app to confirm the local copies are verified. You can then switch off and unplug the camera while uploads finish. |
| **Off** | Waits for your choice, then reads only approved files. New photos have filename and camera date only. Previews and deferred selection require staging. | Keep the camera connected and the destination online until verification finishes. |

### Incremental imports

Enable **Camera settings → Incremental imports** for each camera you want to use this way. The first import reads all files. After a successful import, the app keeps a local catalogue for that camera in `%LOCALAPPDATA%\XT6Import\catalog-*.tsv`. It contains file identifiers, checksums and destination paths. Keep it private. Removing the catalogue while the app is closed makes the next import read everything again.

On subsequent connections, the app matches the device, slot, source path, file size, camera timestamps, persistent ID when available and profile settings. It reads new, changed or uncertain files from the camera. If a saved destination is missing or its size or modification time changed, the camera file gets read again. Cameras without usable timestamps fall back to full reads.

**Verified** means the destination matched bytes read from the camera for this import. **Rechecked** means the app hashed the saved file again and matched it to the previous checksum without rereading the card file. A replacement on the card with identical metadata could go undetected. A checksum discrepancy blocks completion.

**Before formatting**, keep the camera connected through final verification. If the app read every entry from both cards during this import and all checks passed, you can format without another scan, even with incremental imports enabled. Each copy of a duplicate must have been read. If the app reused any catalogue entries or SSD checkpoints, select **Full rescan** to read every camera file without changing your preferred mode.

### 2. Connect and import

On the X-T6, choose **Network/USB Settings → Connection Mode → USB Card Reader**. Switch the camera off, connect it with a USB data cable and switch it on. The dashboard scans the cards and starts local staging when enabled. **Nothing is sent to the destination until you choose an upload.** Incremental mode may read destination metadata and previously imported previews.

- **Upload all** approves the entire inventory. You can press it while staging continues.
- **Upload selection** opens the photo browser. The button changes to **Review selection** when staging is complete. Click individual tiles to toggle them, Shift-click the end of a range, or drag a rectangle. Ctrl-click also toggles a tile. Space opens a larger JPEG preview.
- To keep everything from one shot onwards, right-click that photo and choose **Select from here onwards**. This includes newer shots even in newest-first order. You can also select older shots or one day. Undated photos have a separate range.
- Filter by date, media type or **New only**. Ctrl+A, Clear, Invert and range actions apply to the visible results. Selections persist across filters. The upload button counts all selected shots and asks before including hidden ones.
- The default **JPEG + RAW** includes both halves of a pair and any selected videos or other files. **JPEG only** and **RAW only** restrict the upload to that format. The media filter controls visibility separately.
- Tiles use capture time when available and camera timestamps otherwise. Matching card copies combine as their checksums become available. Different contents or different selection states stay separate. The browser reads previously catalogued previews from the saved files. Keep the destination available for those previews and final verification.

### Finish selecting later

Wait for **Safe to disconnect** before unplugging. In the browser choose **Finish selecting later** to save your picks and minimise to the tray. Double-click the tray icon and choose **Review selection** to continue. You can also exit and relaunch with the camera disconnected. The app checks the SSD, restores the selection and waits for a fresh upload decision. Finish or discard this session before starting another.

A verified selective upload removes the temporary session, including skipped SSD copies. Skipped originals remain on the cards. **Discard SSD session** removes local session copies after confirmation without uploading. Keep your original cards intact. **Selection verified** never enables formatting, even if you manually selected every tile. For formatting eligibility, use **Upload all** after a fresh full scan and observe all backup checks below.

Use **Minimise to tray** to keep the import running. Double-click the tray icon to reopen the dashboard. Closing the window exits the app.

### 3. Check the results

Each counter shows **entries checked / files found**, with verified and rechecked entries listed separately. For example, **JPEG 275 / 283** means eight JPEG entries still need checking. Matching copies on two cards share one destination check, so both entries can advance together.

Select **Open folders** to inspect the saved files. Review anything sent to **Missing metadata** or **Unknown files**. For a file-by-file report, open `%LOCALAPPDATA%\XT6Import\reconciliation.tsv` in a spreadsheet.

## How the Format on camera button works

> [!CAUTION]
> **Format cards on camera…** sends a real format command after you select **Yes**. Assume it will permanently erase **both SD cards**, including protected files. The X-T6 presents one combined USB storage target. To format just one card, use the camera's own menu instead.

### When does it unlock?

The button stays disabled until the current import passes all three checks.

1. **Camera inventory** — The two USB scans agree. If **Require both X-T6 slots** is enabled, each slot must contain at least one visible file.
2. **Destination verification** — The app reads back each unique saved file and checks its size and SHA-256 checksum against the source. Empty files, unknown sizes and verification errors block completion.
3. **Reconciliation** — Every source entry has a verified destination, including duplicates. For example, identical JPEGs on two cards count as two verified entries but share one saved file.

The button also requires a connected X-T6, verified files in both slots and no files routed to review. A single-card import, an empty camera or a session restored from the SSD alone cannot unlock it. The app checks for USB format support and a single storage target before asking for confirmation.

With local staging enabled, you may be able to disconnect while uploads are still running. To format through the app, keep the camera connected through final verification. If you disconnected, reconnect and run a fresh import. If verification fails, keep both cards intact and follow the [recovery instructions](#recovery-and-maintenance).

### Before you format either card

The app cannot detect files hidden from USB. It **does not check for a second independent backup**.

1. Check that every entry in the [verification report](#3-check-the-results) is marked **Verified**. Review both cards for hidden, protected or newly captured files.
2. Open a sample of the saved photos and videos and confirm you have a second verified copy on separate storage.
3. Click **Format cards on camera…** and check the verified count for each slot. Choose **No** to cancel. Choose **Yes** only to erase both cards. Keep the camera powered and connected.
4. The app rechecks destination sizes and modification times, rescans the camera and compares the visible inventory with the verified import. If these checks pass, it sends a single format command. It never retries automatically.
5. Check the result on the camera. The app reports the command response and rescans for visible files. An empty USB listing cannot independently confirm the format of each physical card. If the result is uncertain, inspect both slots before proceeding.

## File naming

Choose a preset or enter a pattern for each file type. The app adds the extension automatically. Use matching JPEG and RAW patterns to keep pairs together.

| Pattern | Example |
| --- | --- |
| `{yyyy}-{MM}-{dd}-{HH}h{mm}m{ss}` | `2027-01-01-14h32m05.JPG` |
| `{camera}_{yyyy}{MM}{dd}_{original}` | `X-T6_20270101_DSCF0123.RAF` |
| `{original}` | `DSCF0123.MOV` |

Use `{yyyy}` or `{yy}` for the year, `{MM}` for the month, `{dd}` for the day, and `{HH}`, `{mm}`, `{ss}` for the 24-hour clock. The first capture gets the plain name. Later collisions get `_001`, `_002` and so on.

Photo dates come from EXIF capture time. MOV and MP4 dates use the recorded movie header time without a PC time zone adjustment. Metadata support varies by camera and format. If a date is required but unavailable, the file goes to **Missing metadata**. Review folders support `{camera}` and `{original}`.

## Compatibility and privacy

The Fujifilm X-T6 has been tested over USB on Windows. Other cameras must expose their files through Windows Portable Devices. Try a small import with both cards before relying on a new camera.

Your profile can contain network paths and a device identifier hash. Import reports can include filenames and locations. Keep these files private and check screenshots before sharing. Verification checks the saved copy against the bytes received from the camera. Keep a separate backup of important work before formatting.

## Recovery and maintenance

<details>
<summary><strong>Resume an interrupted transfer</strong></summary>

Keep the cards unchanged. If the camera stops responding, switch it off, reconnect it and switch it back on. The app retries automatically. An incomplete file may need to transfer again.

If the app already confirmed the SSD copies, restore access to the destination and reopen the app. Open the selection or choose Upload all again. The app can finish from the local queue without the camera. Leave the staging folder and any temporary files alone until verification completes.

The app keeps the current session in `%LOCALAPPDATA%\XT6Import`. The files `inventory.tsv` and `after.tsv` record the two camera scans. The files `staging.tsv`, `ready.tsv` and `selection.tsv` support recovery. A resumed import keeps its original profile settings.

</details>

<details>
<summary><strong>Restore after a PC rebuild</strong></summary>

1. Before rebuilding, finish pending imports and copy `%LOCALAPPDATA%\XT6Import\profiles.xml` separately if it exists.
2. Follow [How to install](#how-to-install) through step 3 on the new PC.
3. Restore `profiles.xml` to its original location before launching. Confirm the destination folders and register the camera again if Windows assigned a new device identifier.

</details>

<details>
<summary><strong>Uninstall</strong></summary>

Exit the app from the system tray. Remove the Camera Import Manager shortcuts from the desktop and Startup folder, then remove `%LOCALAPPDATA%\Programs\CameraImportManager`. Keep your media folders and any unfinished SSD queue intact.

</details>

## Licence and disclaimer

Camera Import Manager is licensed under the [GNU General Public License, version 3 only](LICENSE) (`GPL-3.0-only`).

This software is provided without warranty to the extent permitted by applicable law. You are responsible for maintaining backups, checking your imported files and deciding whether to format your SD cards. Data loss or corruption can occur even after a successful verification. See [sections 15–17 of the licence](LICENSE) for the full warranty disclaimer and limitations of liability.
