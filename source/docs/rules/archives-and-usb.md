# Archives, Discs and USB Writer

Part of the project rules ([CLAUDE.md](../../CLAUDE.md)). Read before changing: Archives, Windows images, Archives Edit, USB Writer, bootable USB options, Multi-Boot USB.

- Archives and Discs (Ted, 2026-11-26, Core `Tools/Archives`, `ArchivesViewModel`, key `archives`): phase 1 of a phased plan (2 burning with
  IMAPI2, 3 USB drives, then audio CD tools, a DISM tool, a sector viewer and Install Windows to USB; Ted chose all extras). Never name
  the third-party program it was modeled on. Reads with SharpCompress (ZIP 7Z RAR TAR GZ BZ2 XZ), wimlib (WIM ESD SWM, see Windows images) and DiscUtils (ISO, UDF first, VHD, VHDX,
  NTFS/FAT disk images), both MIT (notices in THIRD-PARTY-NOTICES.txt, appended to Docs\License.txt; Credits lists them); CAB through
  Windows' expand.exe into a private temp folder; BIN/CUE/MDF raw 2352-byte sectors through `RawSectors` (a cue only names a file beside
  it). `ArchiveFormats.Detect` trusts contents over names. Every entry name goes through `ArchiveTree.CleanPath` and every write through
  `SafeTarget` (no "..", drive letters, streams or links: zip slip). Writes only ZIP (System.IO.Compression), TAR/TAR.GZ (System.Formats.Tar)
  and ISO (Windows' IMAPI2FS: ISO 9660 + Joliet + UDF, BIOS + UEFI boot entries from `ElTorito`; DiscUtils CDBuilder fallback, one boot
  entry, under 4 GB); 7Z/RAR are open and extract only (no writer under a fitting licence). `ArchiveSession` keeps adds, new folders and
  deletes until Save; Save/Save As extract kept entries to a temp folder, write `<target>.kodiak-part`, then move it over, so the original
  is never harmed. Extract skips existing files unless replacing is chosen. Passwords are asked (`PasswordNeededException`) and never saved.
  Opening a file from an archive copies it to %TEMP%\Kodiak Cleaner Archives (tidied at start) and opens it with `Shell.OpenFile`
  (unelevated through explorer.exe). Virtual Drives use Windows PowerShell's Storage module (Mount-DiskImage read-only, Dismount-DiskImage,
  Get-DiskImage per volume), script sent -EncodedCommand with paths single-quoted; VHD/VHDX need admin (AdminNeeds + OfferRestart).
  The folder tree is a one-column DataGrid (theme and ListSelect for free), not a TreeView. Untested on real Windows so far: IMAPI2FS ISOs
  (UDF, >4 GB, two boot entries), mounting, CAB, RAR.
  Round 2 (Ted, 2026-11-26, review 0.9.10.3): ISO saves keep the original's file systems (`ElTorito.FileSystems`), go UDF-only when a file is
  4 GB+ or folders are deeper than 8 (IMAPI 0xC0AAB132/131), stream files from the original (`ArchiveReader.StreamOf`) and verify file count and
  boot entries before replacing. Every save, burn and USB job writes `ArchiveLog` (Reports\Archives and Discs, newest 30). Separate tools
  (Ted, 0.9.37: each tool stays separate; they were Archives tabs with pins and More… until then): Disc Burner (key `burner`, `DiscBurnerViewModel`
  with Disc Image | Audio CD segments over `BurnViewModel`/`AudioCdViewModel`), Sector Viewer (`sectors`), USB Writer (`usbwriter`,
  `UsbDrivesViewModel`), Virtual Drives (`virtualdrives`, `VirtualDrivesViewModel`), Windows Image (`windowsimage`). Each is a
  `DiscTabViewModel` (Page = itself, or the Disc Burner page) shown by `*Tab.xaml` inside a page view (`DiscBurnerView`, `UsbWriterView`...).
  Archives' Burn to Disc, Write to USB and Mount call `ArchivesViewModel.BurnImage`/`WriteToUsb`/`MountImage` (set in MainViewModel), which
  open the tool with the image; "Use Image Open in Archives" reads `ArchivesViewModel.OpenImageFile`. Core `Tools/Discs`: `DiscBurner` (IMAPI2 data + audio TAO,
  erase, copy disc, verify), `UsbWriter` (flash with read-back, save drive, bootable USB, Windows To Go; refuses anything `DriveWiper.ListDisks`
  refuses and re-checks the disk right before writing), `UsbPlans` (diskpart scripts, autounattend.xml, Linux persistence lines; tested),
  `Ext2Image` (persistence file; e2fsck-clean), `Dism` (System32 dism.exe /English; editions read from the WIM header), `AudioCd`
  (IOCTL TOC/raw read, WAV), `SectorView` (read-only). Audio conversion uses NAudio.Wasapi (MIT, Media Foundation) in the app only.
  Save Drive as Image (Ted, 2026-11-27, `DiskToVhd`) writes IMG, VHD or VHDX (DiscUtils dynamic; VHD gets the exact size, max 2040 GB),
  read-only (`UsbWriter.ListSources` may list the Windows disk; writing still uses `ListTargets`). NTFS volumes with a letter are read from a
  Win32_ShadowCopy snapshot (ClientAccessible, always deleted afterwards), Copy Only Used Space uses the snapshot's cluster bitmap; the rest
  raw; zero blocks are never written. The file may go on the copied disk only on one of its snapshotted NTFS drives.
  Simple 1-2-3 (Ted, 2026-11-27, app-wide for task jobs: burn, flash, bootable USB, audio CD, clone): three big `StepTile` tiles side by
  side (DiscTabStyles; `Views/StepFlow` State done/now/wait springs the current one in; `StepTrack` fills across with SlideOpen), smart
  defaults, details behind Advanced Settings (`DiscTabViewModel.ShowAdvanced`, `AdvancedToggle`) or, on USB Writer, a Simple | Advanced
  switch (Advanced = Drive Properties, Format Options, Before Writing, Status). Simple picks from the image (`UsbPlans.Auto`, hybrid ISOs
  and drive images flash). Wipe the Drive First (default on, Drive Wiper Quick/Thorough, left uninitialized), Factory Defaults
  (`UsbPlans.FactoryFormat`), Clone Drive (`DiskToVhd.Clone`, target via ListTargets + Recheck), Flash from a Link (`ImageDownload`,
  https only, on click; in PRIVACY.md and the store privacy policy), NTFS/exFAT for UEFI Windows drives via a FAT32 "UEFI START"
  partition (`UsbPlans.NeedsStartPartition`/`IsStartFile`; untested on real PCs). Flash clears the disk's last 1 MB past the image.
  The Archives toolbar (Ted, 2026-11-27) is four groups declared once in `Views/GroupToolbar` (`ToolGroup` Key/Header/Icon + its buttons;
  `ArchivesViewModel.OpenGroup`, one open at a time), plus Close as its own button after Tools (`ToolGroup IsCommand="True"`: the header takes
  its one item's Command binding and runs it, no arrow via `GroupToolbar.Plain`, never opens). Toolbar Style (`Core/Util/ToolbarLayout`, `[Appearance] ArchivesToolbar`, right-click the
  toolbar or Settings > Appearance > Toolbars) lays them out so a narrow window never wraps it or pushes a group off the edge: Pop-Out Panels and
  Icons (default), Pop-Out Panels (panel under the button, kept inside the toolbar, Esc closes), More Button (`OverflowRow`, `FitCount`),
  Shrink to Icons (inherited `GroupToolbar.Compact`), Scrolling Row (arrows, wheel scrolls sideways) and Side Rail (`GroupToolbar.Rail`,
  docked left). Inline styles slide a group open with `Views/SlideOpen` (gated by Motion). Under Wine the pop-out panel isn't see-through
  (a see-through pop-up there closed the app); real Windows always gets it. A button that opens its own list calls `GroupToolbar.AnchorFor`. Records shown in drop-downs override ToString
  (WPF ignored DisplayMemberPath for them; `DiscRecorder` shows "E:  Name  (Blu-ray)").
  Never name the third-party programs these tabs were modeled on. Download Windows only opens Microsoft's page. Never test USB writes,
  burning or erasing against real hardware from a build session.
- Windows images (Ted, 2026-11-30, `ArchiveReader.Wim.cs`): Archives opens .wim/.esd/.swm (`ArchiveFormat.WindowsImage`, "MSWIM" magic) with wimlib
  1.14.3 via ManagedWimLib 2.5.3 (LGPL-3.0+, its own libwim-15.dll, in THIRD-PARTY-NOTICES and Credits; `WimLibrary.Ensure` loads only the
  bundled copy: beside the exe, runtimes\<rid>\native, else the single-file unpack folder via NativeLibrary.TryLoad + GetModuleFileName).
  Read only. Split sets: `WimParts.Find` matches pieces by header GUID in the same folder, any piece opens the set, a missing piece is named;
  DISM gets `/SWMFile:<dir>\install*.swm` (`WimParts.DismPattern`). Several editions = one folder each ("1 - Name", `WimParts.EditionFolder`),
  read on first opening (`ArchiveReader.IsUnread`/`ReadFolder`, `ArchiveSession.NeedsRead`/`Read`, off the main thread via
  `ArchivesViewModel.ReadThenShowAsync`); Extract and Save As read the editions they cover first. Reparse points (junctions/links) are left out.
  Extraction goes through a hidden .kodiak-wim-* folder beside the targets in batches (2000 files or 1 GB). `ArchiveSession` indexes children
  per folder (`_children`), so never go back to scanning Items per folder. Windows Image: .swm opens from piece 1; Make One WIM File (`JoinCommand`,
  .esd/.swm only) exports every edition into one WIM via `<target>.kodiak-part`. Windows To Go applies a split set with /SWMFile.
- Archives Edit (Ted, 2026-11-27): `ArchivesViewModel.EditRowAsync` copies the file out (ExtractToTemp, or a copy of an added file so
  the person's own file is never changed), opens it with `Shell.EditFile` (text kinds in Notepad, else the shell's edit verb, else Open
  With; never runs it) and watches the copy; each save there is `ArchiveSession.Add`ed into the same folder (shown "Changed, Not Saved",
  `ArchiveItem.IsReplacement`). Watchers stop on Close. Virtual Drives reads the mounted list only on Refresh (Ted: no auto-load).
- USB Drives (Ted, 2026-11-27): every write (flash, bootable USB, clone) always removes every partition first (`WipeFirst` is always
  true; Quick or Thorough), says up front the drive will be formatted and everything deleted, and Check the Drive Afterwards (default on)
  reads it back: flash and clone compare sectors, a bootable USB compares every copied file's SHA-256 (`UsbWriter.VerifyFiles`).
  Write mode by image: drive images and hybrid ISOs byte for byte; Windows and other ISOs copied file by file onto a fresh partition;
  .gz/.xz/.bz2/.zip unpacked while flashing (`UsbWriter.OpenImage`).
- Archives tidy (Ted, 2026-11-27, review 0.9.10.11): no archive open = one centered NoSession card. Step tiles are Grids with
  SharedSizeGroup rows (StepHead/StepText/StepMain/StepMore) so the 1-2-3 buttons line up. `PageHost.WheelPage` gives the wheel to an
  inner ScrollViewer while it can still move. Drive pickers use `WipeDisk.PickerTitle`/`PickerDetails` (DiscTabStyles `DrivePickerItem`);
  `Views/DriveInfoButton` (Disk DP) opens a popup of `DriveDetails.QuickLines` (ReadQuick: no health/events) with More Details and Copy.
- USB Writer new letters (Ted, 2026-11-28): diskpart scripts that make partitions run through `DriveWiper.RunDiskpartSteps` (one step per partition via `UsbPlans.SplitDiskpart`; format/assign after `select partition N`, retried while "There is no volume selected", which `WipeMethods.IsNothingSelected` counts as an error). `UsbWriter.Partition` then returns only volumes new since the wipe whose root opens (`ReadyRoots`, up to 45 s; after 10 s an unlettered new volume gets a free letter). Never reuse the letter the drive had before the wipe.
- Windows Setup USB default (Ted, 2026-11-28, "Automatic"): `UsbPlans.Auto("windows", hybrid, biggestFile)` is GPT, UEFI, one FAT32 partition when every file is under 4 GB (`Fat32FileLimit`, as Microsoft's media tool), else NTFS with the FAT32 "UEFI START" partition (`NeedsStartPartition`), so install.wim/esd is never split by default; after verify the start partition is hidden (`UsbPlans.HideStartScript`: letter removed, GPT attribute no-drive-letter; failure only logged). FAT32 + DISM split stays an Advanced choice. No third-party UEFI NTFS driver is bundled: the start partition holds only Microsoft-signed start-up files (and boot.wim, hence ~800 MB), so Secure Boot works.
- Extended Label and Icon Files (Ted, 2026-11-28, `BootableUsbOptions.ExtendedLabel`, default on): bootable USB gets autorun.inf (label = the chosen drive name via `UsbPlans.ExplorerLabel`, Ted 2026-11-28, so Explorer never shows a different name; `UsbPlans.DriveTitle` only when the drive has no name; UTF-16) replacing the image's own; icon = the image's setup.exe for Windows, else autorun.ico from Core/UsbIcons (`UsbPlans.IconFamily`: lettered colored tiles made from Fredoka, never brand logos). Verify skips the replaced autorun.inf. GPT is tried first; a drive that refuses it gets MBR.
- Windows Setup Choices (Ted, 2026-11-28, from his screenshot of another tool; never name it): defaults on = Remove the TPM/Secure Boot/Memory Checks, Don't Require a Microsoft Account, Skip the Privacy Questions; off = local account, region, `NoAutoEncryption` (PreventDeviceEncryption), `LeaveOutExtras` (`UsbPlans.ExtrasCommands`, specialize pass, each delete ends `exit /b 0`), `BlockOldBootManagers` (SkuSiPolicy.p7b copied to the new PC's EFI partition in specialize, KB5042562; warn: can't be undone) and `BootableUsbOptions.Use2023BootFiles` (`UsbWriter.BootFiles2023Folder`: this PC's Windows\Boot\EFI_EX + Fonts_EX, same processor only; replaced files skipped by verify; switch greyed when missing).
- install.esd to install.wim (Ted, 2026-11-28, `BootableUsbOptions.ConvertEsdToWim`, default on, switch shown only when the image has an ESD): `UsbWriter.ConvertInstall` takes install.esd or a split install*.swm set (`UsbPlans.IsConvertedInstall`; never when install.wim exists) to temp and DISM-exports every edition (/Compress:max /CheckIntegrity, /SWMFile for splits) into sources\\install.wim (FAT32: temp WIM, split to .swm at 4 GB); when DISM can't read it (encrypted 2015-16 ESDs; never decrypt with outside keys) it logs why and copies the original. Switch: Make One Install.wim. Simple's plan uses `UsbPlans.EstimatedWimBytes` (1.45x the ESD) to pick NTFS.
- Rainbow Progress (Ted, 2026-11-28, approved mockups): `Views/RainbowProgress` (Part Fill under the content, Edge over the card edge) on `DiscTabStatus`; colors from Core `Appearance/RainbowShades` (the only colors made outside the theme files: Color.FromArgb from hue); drifts and breathes only with `Motion.Enabled`, still otherwise; `[Appearance] RainbowProgress` (default on, Settings > Appearance > Motion) via `Motion.Rainbow`.
- Compatibility first (Ted, 2026-11-28): defaults always favor the most PCs; smaller or faster variants are opt-in Advanced choices with an explanation.
- Start-up partition (Ted, 2026-11-28): last on the drive (main = partition 1, which older Windows shows on removable drives); after the check `UsbPlans.HideStartScript` removes its letter (GPT also hidden + no drive letter, 0xC000000000000000). Never give it the EFI system partition type (Ted, 2026-11-29): with a second ESP on the stick, Windows Setup stopped after applying the image with "The boot configuration data store could not be opened ... multiple indistinguishable devices". `AutoPlayGuard` (QueryCancelAutoPlay) cancels AutoPlay while any DiscTab job runs. Opt-in Small (1 MB) (`BootableUsbOptions.SmallStartPartition`, `UsbPlans.UsesSmallStart`: NTFS only, FAT format): UEFI:NTFS loader + NTFS driver from Core/UefiNtfs (GPLv2, MS third-party-CA signed, unchanged, hashes in its README and a test; notice + written offer in THIRD-PARTY-NOTICES; the loader needs its own EFI\Rufus folder name on the hidden partition, never shown in UI text). Default stays Microsoft's files.
- Arm64 (Ted, 2026-11-28, follows the image): `UsbPlans.ImageArchitecture` (only bootaa64.efi = arm64), shown via `ArchitectureName`; `Auto(..., arch)` makes non-hybrid Arm Linux/other GPT UEFI; LinuxImages has Ubuntu (LTS) for Arm; Download Windows opens the Arm64 page on an Arm PC.
- Bootable USB drive name (Ted, 2026-11-28): defaults to the image's own volume name (`UsbPlans.DefaultLabel`, through `Label` for the file system); WINSETUP/LIVE USB/USB DRIVE only when the image has none. Editable.
- Recent drive names (Ted, 2026-11-28): `[USB Writer] RecentNames` (quoted, | separated, `UsbPlans.RememberName`: newest first, 10) fill the editable Drive Name/Volume Label drop-down after each bootable USB; Clear Names asks first. "Use Image Open in Archives" (was Use the Open Image, then Use Image from Archives Tab) has an i button (`DiscTabViewModel.OpenImageHelp`).
- Type FORMAT (Ted, 2026-11-28, `[USB Writer] TypeFormat`, default on, switch in Advanced > Before Writing): flash, bootable, clone, multi-boot and Factory Defaults end with `UsbDrivesViewModel.ConfirmTypedFormat` (drive details + `TextPrompt.Ask(requiredWord: "FORMAT")`, whose button stays disabled until the word is typed).
- USB Writer non-USB drives (Ted, 2026-11-28): Show Non-USB Drives (`ShowEveryDrive`, a tick box in Simple's Select Target and the switch in
  Advanced) lists every drive `DriveWiper.ListDisks` allows; erasing one that isn't `UsbWriter.IsUsbOrRemovable` (start, Factory Defaults)
  always asks again ("This Is Not a USB Drive"). diskpart: `WipeMethods.DiskpartSucceeded` treats a failure code whose only errors are
  `IsHarmless` ("already online", from `online disk noerr`) as success; callers still check the drive letter. Zorin OS Core is in
  `LinuxImages` (kernel.org mirror, checksum list found by name in the release folder; untested from the cloud: the proxy blocks it).
- Multi-Boot USB (Ted, 2026-11-27): Core `Tools/Discs/MultiBoot` (MBR: FAT32 300 MB "KODIAK BOOT" active + "KODIAK ISOS" FAT32 or NTFS
  with an ISOs folder; Ubuntu's signed shim/GRUB/MokManager embedded unchanged from Core/MultiBoot, hashes in its README and
  MultiBootTests, licences in THIRD-PARTY-NOTICES). GRUB menu globs ISOs/*.iso each start (loopback.cfg, else casper/live/Fedora/openSUSE);
  `grub-script-check` runs in tests when present. `UsbWriter.MakeMultiBoot`/`AddIsos`. UEFI only; Windows ISOs point to Bootable USB.
  Never name other multi-boot tools.
