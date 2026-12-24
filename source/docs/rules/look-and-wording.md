# Look, Wording and Pop-Ups

Part of the project rules ([CLAUDE.md](../../CLAUDE.md)). Read before changing: colors, themes, Title Case, names, logo, sidebar, window size, accessibility, text size, pop-ups, menus, notices' look.

- Colors only from the Honey (default), Classic, Glacier and Lagoon theme dictionaries in `Themes/` and the accent shades
  (`Core/Appearance/AccentShades.cs`, used by `AccentColors.cs`); no colors anywhere else (a test enforces this). Only colors and corner
  radii differ between themes: every scheme uses the built-in Fredoka (Regular and SemiBold) for all text (Ted, 0.9.7, so switching never changes sizes or boldness). The theme colors match the standard's `tools/design/theme.css` exactly (a test checks; run
  `python3 tools/design/check_contrast.py tools/design/theme.css` after any color change: WCAG 2.2 AA). Honey is free; Classic, Glacier and
  Lagoon are Supporter themes (standard, 0.8.31; Lagoon 0.8.74) and fall back to Honey without a code. Accent colors (theme's own, Windows, Blue, Teal, Green,
  Purple, Pink, Orange, Slate) are free and adjusted per theme and mode; swatches are 28px with a ring and a checkmark when chosen.
  The scheme's own accent is always the first swatch (Ted, 0.8.32); a built-in swatch of the same color (`AccentShades.SchemeSwatch`:
  Classic = Blue) is hidden in that scheme and a saved choice of it means the scheme's own accent.
  Your own colors (Ted, 2026-12-20: "a plus button at the end of the accent color to let users create a swatch of any desired color"): the last
  entry in the swatch row is + (`AccentChoice.AddName`, `SwatchAdd` style), which opens `AccentPickerWindow` (Hue/Strength/Brightness `ColorSlider`s,
  Color Code box, live Button/switch/link preview from `AccentColors.ShadesOf`, Add Color). Core `CustomAccents` keeps up to 8 as #RRGGBB in
  [Appearance] CustomAccents (kept by Use Defaults); a custom accent is saved in Accent as its #RRGGBB. Right-click one: Remove This Color (the
  scheme's own accent takes over if it was in use). Shades still go through `AccentShades.For`, so any color passes AA. Linux and Mac have the same.
- Liquid Glass Accent (Ted, 2026-12-20: "available in any color, just a toggle"): a switch under the accent swatches, [Appearance] LiquidAccent.
  Controls.xaml draws buttons, switches, chips and picked segments from ButtonFill/ButtonEdge, PrimaryFill/PrimaryEdge, ToggleOnFill/ToggleOnEdge/KnobOn,
  ChipFill and SegmentOnFill (never Primary/Surface directly); ThemeManager.ApplyLiquidAccent sets them to the solid colors, or with the switch on to
  Core `LiquidAccent`'s see-through gradients (labels 4.5:1, knob 3:1, `LiquidAccentTests`) plus a pearly CardBorder. Separate from Window Style's
  Liquid Glass. Off under High Contrast. Linux (themes.liquid_accent) and Mac (Themes.liquidAccent) use the same numbers.
- About is its own sidebar entry under Settings (Ted's choice), not a page inside the Settings sidebar.
- Slogan (`AppInfo.Slogan`, Ted's exact words): "Not a Crap Cleaner. A Cleaner App, Built Around What Matters."
- `why-it-was-made.md` is Ted's own story. Change its wording only when Ted asks (0.8.4: light edit, no em dashes, "Kodiak Cleaner"
  wherever it said Cleaner; 0.8.13: light wording edit at Ted's invitation, his voice and first person kept; 0.8.25: opens "For well over two decades", Ted's words; 0.8.57: replaced word for word with Ted's new text, heading "Built Around What Matters.", ending with a donation ask; 0.8.120: Ted OK'd "supporting it on Ko-fi" in place of "making a donation"); it shows under Settings > Help > Why It Was Made, in larger text (17, Ted, 0.8.24).
- Every setting is a toggle switch; checkmarks only for batch selections (pick items, then act). One-of-several
  choices (color scheme, accent color, light or dark) use tiles, swatches or segmented buttons.
- Title Case (Ted's rule, stricter than the standard) for page names, card titles, headings, field labels, column
  headers, buttons, switches and option labels. Sentences (help text, captions, hints) stay sentence case. Use the
  `PageTitle`, `SectionTitle` and `SettingTitle` styles; the test also checks every Button/CheckBox/RadioButton label and (0.8.24)
  labels set in code (prompts, folder pickers, Sort By, table values like All Users). Getting Started's Features list stays A to Z and current.
- Main sidebar: Favorites at the top (Ted, 2026-10-23; was the Cleaning heading), fixed, with only the Tools list below scrolling. Default
  favorites, always in this order: Cleaner, Registry, Startup, Programs (`SidebarFavorites.Default`). Any page in Favorites or Tools can be
  pinned or unpinned (right-click, or drag in or out of Favorites) and moved (Move Up/Down, or drag); pinned pages leave Tools, which is
  A to Z until a tool is dragged (`ToolsOrder=<page keys>`; Reset Tools Order under the last tool puts Favorites back to the default four in order, Favorites Order to Default, and Tools A to Z (Ted 2026-10-24), Ted
  2026-10-23). Hidden tools (Ted, 0.9.1 Beta): Settings > Tools (key `tools`, under the "" heading) lists every pinnable page A to Z with a
  switch, all on by default; off (or right-click > Hide from Sidebar) saves the key in `[Layout] HiddenTools` and leaves it out of Favorites,
  Tools and the jump list. Hidden keys stay in Favorites/ToolsOrder (`SidebarFavorites.MergeHidden` puts them back after a pin, unpin or move),
  so turning one on restores its place; Show Every Tool and Reset to Default clear the list. A hidden page still opens (--page=, jump list,
  links) with a Notice saying it's hidden; Home opens the Cleaner, else the first page shown, else Settings > Tools; with every tool hidden the
  sidebar says so with Choose Tools. Hiding never affects the command line, schedules or Clean When Windows Starts. Sidebar dragging tracks the mouse itself, never OLE drag and drop: as administrator `ElevatedFileDrop` revokes the window's
  drop target. Saved as `[General] Favorites=<page keys>` and `FavoritesOrder=Default|AToZ`; Settings > Tools > Sidebar has Favorites Order
  (Default Order or A to Z) and Restore Default Order; Reset to Default resets them. Tools open by default (Ted, 0.8.11; folding is remembered as `ToolsOpen`).
  Bottom right of the sidebar: the paperclip (on its side = locked at the default 310 width, upright = drag the edge, 240 to 480)
  above the collapse button (icons only, 84 wide, bigger centered icons; every nav entry has its name as a tooltip).
  A divider with space above it separates Settings and About from the scrolling list (Ted, 0.8.29). The standard-user bar uses AccentTint, Line and Text, not Warn colors.
- Tool headings and Find a Tool (clarity review, 0.9.42): `Core/Util/ToolGroups.cs` maps every sidebar key to a heading and everyday
  keywords; a new tool needs both (ToolGroupsTests). With Settings > Tools > Group the Tools on (default), ArrangeSidebar stable-sorts
  Tools by heading and sets `NavPage.GroupHeader` on each heading's first tool; moves and drags stay inside the heading. Find a Tool
  (`MainViewModel.FindText`, Ctrl+K) filters Favorites and Tools with `ToolGroups.Matches`; dragging and Move Up/Down are off while it filters.
- Refer to the app by name ("Kodiak Cleaner", `AppInfo.Name`), never "the app". Since 0.8.7 the shown name never
  includes the channel (Ted's choice); the channel appears in the version ("0.8.7 Dev") and the About chip. Plain hyphens in names.
- Never mention Ted's other apps. Logo (0.8.5, designed at Ted's request, approved by Ted 2026-10-04): a computer with bear ears,
  a bear face on the screen and a sparkle. Source `Assets/logo.svg`; `app.ico`, `logo.png` and the installer's
  `WixUIDialog.bmp`/`WixUIBanner.bmp` are rendered from it. Don't redesign it without Ted. Named PCSweep until 0.8.2.
- Ted's name in the app and docs is "Ted Tabaka" (copyright holder too), never his full name.
- UI details (Ted, 2026-11-19, from a video of nine details): digits are tabular everywhere (`Typography.NumeralAlignment="Tabular"` on every
  Window, ContextMenu and ToolTip; Fredoka gets a 'tnum' feature from `tools/design/add_tabular_digits.py`; rerun it if the fonts are ever
  replaced). Nested corners are concentric: ThemeManager adds RadiusInner (segment highlight), RadiusRing (focus ring) and RadiusRingNav from
  the scheme's Radius (`Core/Appearance/Concentric`); use them instead of Radius for a shape drawn a few pixels inside or around another.
- Window Style (Ted, 2026-12-19, from Kodiak Snap; Core `Appearance/WindowLook.cs`, `WindowLookTests`): Solid (default), Gradient,
  and Supporter-only Glass, Gradient Glass, Liquid Glass ([Appearance] WindowStyle, GlassBackdrop Mica/Acrylic). ThemeManager adds
  WindowBg (every window's root Background), SidebarBg, CardBg and CardBorder (the Card style) from the theme after the accent and
  Night Light; never use Bg/Surface for those three again. Glass needs build 22621+, Transparency Effects on and High Contrast off
  (`ThemeManager.GlassAvailable`; otherwise Gradient Glass shows Gradient, the rest Solid); ApplyTitleBar sets the DWM backdrop (38),
  extends the frame and clears the HwndSource, and a window that can't keeps an opaque WindowBg. Every tint and see-through fill is
  raised until Text and Muted read 4.5:1 over the lightest/darkest backdrop. Liquid Glass: Radius 18, RadiusCard 30, `Views/CardLight`
  moves one radial brush on the card under the pointer. Linux draws Solid and Gradient only (glass shown locked); Mac uses
  NSVisualEffectView (Mica = underWindowBackground, Acrylic = hudWindow).
  One filled (AccentButton) button per page or decision; the rest plain.
  Cards keep their 1px Line edge without a drop shadow: a WPF Effect on a card holding a table slows scrolling. `UiDetailsTests` checks these.
- Icons (0.8.16): only from files already on the PC (`ProgramIcons`, `FileIcons`: exe icons via ExtractIconEx, others via SHGetFileInfo), never bundled brand logos;
  a plain Segoe glyph when nothing is found. Cleaner groups take the icon from `CleanTarget.AppFiles`, then App Paths.
- Loading screen (Ted, 2026-12-14: "It seems to flash white when it loads ... immediately say loading with the accent color instead of
  white"): `LoadingSplash` is a plain Win32 window drawn with GDI on its own thread (Accent fill, `LoadingScreen.TextOn` picks Bg or Text,
  exe icon, Fredoka via AddFontMemResourceEx, moving dots with Motion). App.Start shows it right after `ThemeManager.Apply` for a
  Window start, at `MainWindowSize.Opening()` (the saved place or first-start size, invisible edges left out), before `new MainWindow`.
  MainWindow cloaks itself in SourceInitialized (DWMWA_CLOAK, never when minimized), moves the splash onto `MainWindowSize.Shown` and above
  itself at Loaded, and on the first ContentRendered uncloaks and calls `LoadingSplash.Done` (5 s failsafe; the splash itself gives up after
  60 s). A first opening from the tray shows it only after `LoadingScreen.ReopenDelayMs`. `LoadingScreenTests`. Linux has the same.
- Window size (Ted, 2026-11-28, `Core/Util/WindowSize`, `MainWindowSize`): every page was measured at nine sizes; 1600x960 is the first
  where every tool fits without squeezed step tiles, a scrolling page or cut-off choices. A first start opens at 1600x960 (before Text
  Size) when it fits the work area with 24 px to spare, else maximized (restored size 92% of the screen). Closing (or hiding to the tray)
  saves `[Layout] Window=left,top,width,height[,max]` (GetWindowPlacement, pixels); the next start puts it back with SetWindowPlacement in
  SourceInitialized, moved and shrunk onto the nearest screen's work area, and `TextScale.KeepSize` stops Text Size growing it again.
  Re-measure (and change `WindowSize.ComfortableWidth/Height`) when a page gets a lot bigger.
  Screen limits (Ted, 2026-11-28, `MainWindowSize.Guard`): MaxWidth/MaxHeight follow the work area of the screen the window is on
  (plus the maximize overhang; WM_SIZING holds a dragged edge to the work area); the minimum is 960x640 (Text Size in) or, per side,
  half the work area when that doesn't fit (`WindowSize.SmallestOn`); WM_MOVING keeps the middle of the title bar inside a work area
  (`WindowSize.KeepGrabbable`). Re-fitted on WM_EXITSIZEMOVE, WM_DPICHANGED, WM_DISPLAYCHANGE, work-area changes and `TextScale.LimitsChanged`.
  Snap the Window to Screen Edges (Ted, 2026-12-11, Core `WindowSnap`, Settings > General > Window, `[Layout] SnapToEdges` default on,
  `SnapDistance` 6/12/24 px, `SnapHold` Easy 60 / Firm 160 (default) / Locked, all at 100% and scaled by DPI): WM_ENTERSIZEMOVE takes the
  screen the drag starts on as home and measures the invisible resize edges (DWM frame bounds), so the visible edge snaps. WM_MOVING
  (`SnapMove`, before KeepTitleBar) and WM_SIZING (`SnapResize`, before HoldToScreen) put an edge within the distance of the work area's
  edge on it and hold it there until pushed past by more than the hold; once let go it snaps (no hold) to the screen under the pointer.
  Shift (GetKeyState) turns it off for that drag. Mac settles on mouse-up (`WindowSnapper`); Linux can't: GTK 4 can't move windows.
  Tray round trip (Ted, 2026-12-15): WM_WINDOWPOSCHANGED notes the real normal-window rect and which visible edges touch the work area
  (`Limits.LastNormal`/`Flush`, not while `Away`); `TrayIcon` calls `MainWindowSize.Hiding` before Hide and `Returned` after Show, which puts that
  rect back and re-puts flush edges on the current work area. Save writes LastNormal (Windows Snap leaves the old size in normalPosition).
  `Placement.KeptOn(..., hangSide, hangBottom)` lets the ~7 px invisible border hang past the work area, so a snapped window reopens on the edge.
  Back from maximized (Ted, 2026-12-23): Note sets `WasZoomed` while IsZoomed; the first normal WM_WINDOWPOSCHANGED after it, if it is at
  Windows' normalPosition (a plain restore: button, title-bar double-click, Win+Down, taskbar) and no move loop is on (`Moving`, so
  drag-down-to-restore is left alone), queues `GoBack`, which (still at normalPosition, so Win+Left/Right snaps are left alone) moves it
  to `BackPlace`: LastNormal through Core `WindowSnap.BackTo` onto the work area it is on now (flush edges on that screen's edges, other
  edges keep their offset, clamped on another screen). `Returned` uses BackPlace too; Save of a maximized window saves BackPlace, so the next
  start's restore goes there. Mac (zoom keeps the user frame) and Linux (the window manager) need nothing.
- Small windows (Ted, 2026-11-27): MainWindow MinWidth 960, MinHeight 640 (TextScale scales them). `Views/PageHost` puts every page in a
  vertical ScrollViewer and sizes it to the viewport but never below the page view's own MinHeight (else `PageHost.DefaultFloor`, 480), so
  a short window scrolls the page instead of squeezing lists into each other; set MinHeight on a page whose lists need it (Archives 700,
  860 with stacked panes). Near the minimum width (window content under 1040, back over 1100) the sidebar folds to icons
  (`MainViewModel.SetNarrow`, not saved); opening it by hand keeps it open until the window widens. Archives stacks Folders above the
  file list under 620 px (`ArchivesView.Panes_SizeChanged`) and moves the open file's name under the path.
  `PageHost` also takes the mouse wheel for the page unless the pointer is over an inner ScrollViewer that can still scroll that way, an
  open ComboBox or a multiline TextBox.
- PageHost centres the page scroll bar in the 32 px gap right of the page (`BarReach`).
- GroupToolbar pop-outs: the window's PreviewMouseDown also sees clicks inside the open panel (it's in this window's logical tree), so
  those are let through; Deactivated ignores a panel under the pointer (Wine activates the panel's window on click).
- Scroll areas (Ted, 0.9.1 Beta): a ScrollViewer clips what's drawn outside it, focus rings included, so its Padding never insets the left or top
  (Mass Rename's Examples were cut off); put the space on the content's Margin. Right Padding for the scroll bar is fine (a test checks).
- Accessibility (WCAG 2.1 AA audit, 2026-10-24): `Views/AccessibleNames` (registered in App.Start) names every button, check box,
  switch, text box and drop-down for screen readers from its own label, the label beside it (a Settings row's title; caption = help
  text), "Select <row>" for table tick boxes, or its tooltip; set `AutomationProperties.Name` where that guess is wrong. Icon-only
  buttons need a ToolTip. Keyboard focus always shows (table cells `CellFocusVisual`, dividers light up); text boxes and drop-downs
  use `ControlBorder` (3:1); each sidebar list is one Tab stop (arrow keys inside). `AccessibilityTests` checks these.
- Text Size (Settings > Appearance, Ted 2026-10-24): `TextScale` (registered in App.Start) puts a `LayoutTransform` on every window's
  content (80-200%, `[Appearance] TextSize`, `Core/Util/TextSize`), grows the window's size and minimum size with it (capped to the
  screen) and keeps it centered. New windows get it automatically; fonts stay fixed in the styles. The slider sends its value on
  release (`UpdateSourceTrigger=Explicit`), never mid-drag.
- Dev and Beta builds show the Beta Software notice at every start until it closes with Don't Show This Again at Startup
  on (`ShowBetaNotice`, also a switch under Settings > General). Stable builds never show it.
- Pop-ups (0.8.19, Ted): always `Dialogs` (Confirm, Warn with a caution box, YesNoCancel, Info, Error), which shows the themed `MessageWindow`;
  never `MessageBox` directly. Yes/No pop-ups show No on the left and Yes on the right as the default (Enter) button (Ted, 0.8.50,
  replacing No as the default); Esc or closing means No. On a warning, Yes is a `DangerButton`.
- Every menu follows the scheme (Ted, 2026-12-06): tray icons' menus come from `TrayMenu.Create` (a WPF ContextMenu
  carrying its own copy of Controls.xaml's menu look, colors read from the scheme on each open, so the moving icon's own thread can use it).
  The ContextMenu is only the item list: `NativeTrayIcon.ShowMenu` shows it in `TrayMenuWindow` (Ted, 2026-12-14: the see-through pop-up a
  ContextMenu opens in, made and destroyed on every open, still took ~3 s on his PC), one plain (not layered) Topmost window per menu,
  made once and only shown/hidden, rows bound to each MenuItem's Header/IsEnabled/Visibility, a row click raises MenuItem.ClickEvent,
  the menu's Opened is raised before each show. Never open tray menus with IsOpen again.
  No Windows Forms (size review, Ted 2026-12-09: it was ~9 MB of the download): icons by the clock are `NativeTrayIcon` (Shell_NotifyIcon,
  hidden HwndSource for clicks, re-added on TaskbarCreated), pictures from `TrayIconImages` (exe icon via PrivateExtractIcons, WPF drawings
  to HICON); never add UseWindowsForms back (SizeReviewTests). Every TextBox style sets `ContextMenu` to `TextMenu` (Windows'
  own text box menu ignores implicit styles); read-only boxes show only Copy and Select All. `WindowMenu` replaces the title bar's
  window menu (right-click caption/icon, Alt+Space) with a themed ContextMenu that posts the same WM_SYSCOMMANDs. `ThemedMenuTests`
  checks these. Always Show the Tray Icon (`[Advanced] AlwaysShowTrayIcon`, default on, Ted 2026-12-06): `TrayIcon.SyncWithSetting` keeps the
  icon while the app runs; a left click restores the window. Windows' own file/folder pickers, notifications, jump list and Explorer's Recycle Bin menu can't be themed.
- Every window uses `UseLayoutRounding="True" TextOptions.TextFormattingMode="Display"` for crisp text (0.8.27).
- README screenshots live in `docs/images/` (never shipped in packages); retake them when pages change.
- Clipboard copies go through `ClipboardHelper` (retries, then a plain message), never `Clipboard.SetText`.
- Same corners in every scheme (Ted, 2026-12-20): every theme dictionary has Radius 10 and RadiusCard 16 (Honey's); a scheme changes only colors (`SameCornersInEverySchemeTests`). Only Window Style's Liquid Glass changes corners.
- Room between buttons (Ted, 2026-12-20: "add more negative space between buttons ... no buttons overlap or appear overly consolidated"):
  buttons sit 12 apart (the Button style's right margin is 12; never 4/6/8 between buttons), every wrapping row is `views:GapWrapPanel`
  (never WrapPanel: its wrapped rows touched), which leaves 12 between rows and none below the last, so buttons in it need no bottom
  margin. Pop-up buttons wrap the same way. A right-docked Close/main pair in a window's bottom row is `VerticalAlignment="Bottom"`
  so it never stretches when the left buttons wrap. `SpacingTests` checks all three.
- Scan tools look like the Troubleshooter (design audit, Ted 2026-12-24 "Do all of it"): Check My PC, Crash and Wake History, Drive Health,
  Registry, Large Files, Empty Folders and Duplicate Finder have one centered top card (the question, the short answer, the big glass
  Scan Now or Check Now) and show their results only after a scan (`HasChecked`/`HasScanned`/`HasSearched`; `ScanNowLayoutTests`). The
  button is the shared `Views/ScanNowButton` (glass, gradient outline, drawn magnifier, `ScanRing` with the percentage on the button, its
  own `TaskClock`); never paste its style into a page. It follows the page's `RunningTask` percent unless the page binds `Percent`.
  Linux `ui/scan_now.py` (ScanNowButton, ScanCard) and Mac `ScanNowButton.swift` (ScanNowButton, ScanCard, file tools' BigScanCard) match.
- Progress bars fill (Ted, 2026-12-24): `Views/TaskProgressBar` follows the page's `RunningTask`, gliding to its percent, and slides only
  while the task can't count; a plain `<ProgressBar IsIndeterminate="True">` in a page fails `ScanNowLayoutTests`. Give a long job a
  percent with `task.Step(done, total)` (set `task.Rough` when it's a guess, such as top folders finished); `RunningTask.ProgressText` puts
  it in front of the time line ("42% · 1:05 elapsed").
