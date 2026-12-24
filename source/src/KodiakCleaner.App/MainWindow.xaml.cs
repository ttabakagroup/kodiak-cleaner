using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.About;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        LogoDance.Attach(Logo);
        DataContext = _vm = new MainViewModel();
        ApplySidebar();
        AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(KeepFocusInSight), handledEventsToo: true);
        SettingsViewModel.AppSizeChanged += ApplyLargeSize; // Settings > Appearance > Size (Ted, 2026-12-10)
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.SidebarCollapsed) or nameof(MainViewModel.SidebarLocked)) ApplySidebar();
            if (e.PropertyName == nameof(MainViewModel.HasCornerTask) && _vm.HasCornerTask) SlideInTaskCard();
            if (e.PropertyName == nameof(MainViewModel.Notice)) _noticeHide?.Restart();
        };
        // Dismissible notices hide by themselves after Settings › General › Notifications' time (Ted, 2026-12-10). The update
        // banner waits while it checks or downloads, and starts again when what it says changes.
        _noticeHide = new Views.AutoHideNotice(NoticeBar, () => _vm.Notice = "", kind: () => _vm.NoticeKind);
        _supportHide = new Views.AutoHideNotice(SupportBanner, () => _vm.ShowDonationBanner = false);
        var flow = UpdateFlow.Current;
        _updateHide = new Views.AutoHideNotice(UpdateBanner, () => flow.Dismissed = true, () => !flow.IsBusy, () => flow.NoticeKind);
        _vm.RestoreKeptNotice(); // Never Hide Them keeps the notice bar's notice across restarts (Ted, 2026-12-11)
        // Clear Notices When the Window Closes or Minimizes (Ted, 2026-12-11).
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) Views.AutoHideNotice.WindowWentAway(); };
        IsVisibleChanged += (_, _) => { if (!IsVisible) Views.AutoHideNotice.WindowWentAway(); };
        flow.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(UpdateFlow.Stage)) Dispatcher.BeginInvoke(_updateHide.Restart); };
        MainWindowSize.ApplyDefault(this);
        SourceInitialized += (_, _) =>
        {
            MainWindowSize.Restore(this);
            MainWindowSize.Guard(this);
            ThemeManager.ApplyTitleBar(this);
            HideUntilDrawn();
            // Run as administrator, files dropped from Explorer only arrive this way (Hash Checker).
            ElevatedFileDrop.Attach(this, () => _vm.CurrentContent as IFileDropTarget);
            AutoPlayGuard.Attach(this);
        };
        PreviewKeyDown += FindShortcut;
        // Near the smallest window size the sidebar folds to icons on its own (Ted, 2026-11-27), and opens again when the
        // window is made wider. Measured in the window's own units, so a bigger Text Size counts the same.
        SizeChanged += (_, _) =>
        {
            if (Content is not FrameworkElement root || root.ActualWidth <= 0) return;
            if (root.ActualWidth < NarrowWidth) _vm.SetNarrow(true);
            else if (root.ActualWidth > WideAgainWidth) _vm.SetNarrow(false);
        };
        // Everything that can wait (pop-ups, the update check) waits until the window has been drawn once (0.8.47), so a
        // first start, which is slower while Windows checks the new program, never shows a blank or frozen window.
        // The page sweep (testing only, KODIAK_PAGE_SWEEP): opens every page and reports errors and timings (before the start-up pop-ups,
        // which it closes as it goes).
        ContentRendered += (_, _) => PageSweep.StartIfAsked(this, _vm, DateTime.Now - Process.GetCurrentProcess().StartTime);
        ContentRendered += (_, _) => FirstFrameDrawn();
        ContentRendered += (_, _) => AfterStart(inTray: false);
        // The loading screen follows the window's real place once Windows has put it there.
        Loaded += (_, _) => { if (_cloaked && MainWindowSize.Shown(this) is { } place) LoadingSplash.MoveTo(place); };
    }

    private bool _cloaked;

    /// <summary>
    /// No white flash (Ted, 2026-12-14: "It seems to flash white when it loads"): Windows shows a new window before WPF has drawn
    /// anything in it, as an empty white box. The window is cloaked (drawn but kept off the screen) until its first frame is ready,
    /// and the accent loading screen stands in its place meanwhile: already up for a start (App.Start shows it before the window
    /// is built), or shown here for the first opening from the tray if that takes longer than a moment. Started minimized: nothing
    /// is cloaked, so its taskbar button is there at once.
    /// </summary>
    private void HideUntilDrawn()
    {
        if (WindowState == WindowState.Minimized) return;
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        LoadingSplash.Cloak(hwnd, true);
        _cloaked = true;
        if (!LoadingSplash.IsUp && (MainWindowSize.Shown(this) ?? MainWindowSize.Opening()) is { } place)
            LoadingSplash.Show(place, KodiakCleaner.Core.Appearance.LoadingScreen.ReopenDelayMs);
        // Never left hidden: if the first frame is somehow never reported, the window shows anyway after a few seconds.
        var failsafe = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        failsafe.Tick += (_, _) => { failsafe.Stop(); FirstFrameDrawn(); };
        failsafe.Start();
    }

    private void FirstFrameDrawn()
    {
        if (_cloaked)
        {
            _cloaked = false;
            LoadingSplash.Cloak(new System.Windows.Interop.WindowInteropHelper(this).Handle, false);
        }
        LoadingSplash.Done();
    }

    /// <summary>
    /// Started in the system tray (Ted, 2026-12-09 fix): the window isn't shown at all, so nothing flashes on screen at sign-in,
    /// but the watchers and the update check still start; the start-up pop-ups wait until the window is opened.
    /// </summary>
    public void StartInTray() => AfterStart(inTray: true);

    /// <summary>
    /// Started in the system tray: a few seconds later, while nothing else is happening, the window's content is laid out once
    /// without showing it, so styles, templates and text are ready and the first click on the tray icon only has to draw it (Ted,
    /// 2026-12-11: the first opening took about 10 s). Nothing appears on screen; the time it took goes in the activity log.
    /// </summary>
    public void PrepareWhileHidden()
    {
        var wait = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(5) };
        wait.Tick += (_, _) =>
        {
            wait.Stop();
            if (IsVisible || Content is not FrameworkElement root) return;
            double width = double.IsNaN(Width) || Width <= 0 ? 1600 : Width, height = double.IsNaN(Height) || Height <= 0 ? 960 : Height;
            // The window's inside: its size less Windows' frame and title bar (close enough; the real size is fitted on showing).
            var size = new Size(Math.Max(1, Math.Max(MinWidth, width) - 16), Math.Max(1, Math.Max(MinHeight, height) - 39));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                root.Measure(size);
                root.Arrange(new Rect(size));
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException)
            {
                ActivityLog.Write("Speed", "Couldn't get the window ready in the system tray: " + e.Message);
                return;
            }
            ActivityLog.Write("Speed", $"Got the window ready in the system tray in {clock.Elapsed.TotalSeconds:0.0} s");
        };
        wait.Start();
    }

    private async void AfterStart(bool inTray)
    {
        if (_started) return;
        _started = true;
        if (!inTray) LogSlowStart();
        if (BringToFront && !inTray) ComeForward();
        if (inTray)
        {
            void Shown(object? s, DependencyPropertyChangedEventArgs e)
            {
                if (!IsVisible) return;
                IsVisibleChanged -= Shown;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, ShowStartPopups);
            }
            IsVisibleChanged += Shown;
        }
        // Started minimized (or to the tray, which draws the window only when it's opened): the pop-ups wait until the window
        // is opened, so a quiet start stays quiet (Ted, 2026-12-01).
        else if (WindowState == WindowState.Minimized)
        {
            void Opened(object? s, EventArgs e)
            {
                if (WindowState == WindowState.Minimized) return;
                StateChanged -= Opened;
                ShowStartPopups();
            }
            StateChanged += Opened;
        }
        // The page sweep tests pages, so it skips the start-up pop-ups and Ready Tools (each page's first visit is timed cold).
        else if (!PageSweep.Active) ShowStartPopups();
        if (PageSweep.Active) return;
        // Ready Tools (Ted, 2026-12-10): the tools likely to be opened next are got ready in the background.
        ReadyToolsService.Start(_vm, Pages);
        // New startup programs are looked for once the start-up pop-ups are out of the way (0.8.53).
        NewStartupWatch.Start();
        LowSpaceWatch.Start(); // Low Space Alert (0.9.43)
        ChoiceGuard.Start(); // Guard My Choices (Ted, 2026-12-20)
        UnusualUseWatch.Start(); // Is This Normal? (Ted, 2026-12-07): half a minute after start, then hourly
        DueToolsWatch.Start(_vm); // Tools That Are Due (Ted, 2026-12-06): a minute after start, then hourly
        await UpdateService.AutoCheckAsync(atStartup: true);
        // Intervals shorter than a session (Every Hour, Every 4 Hours) are checked while Kodiak Cleaner stays open.
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        timer.Tick += async (_, _) => await UpdateService.AutoCheckAsync(atStartup: false);
        timer.Start();
    }

    private void SizeHost_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyLargeSize();

    /// <summary>
    /// Settings › Appearance › Size › Large (Ted, 2026-12-10: "a larger mode that adjusts to the window size"): the whole window's
    /// content is at least 115% and grows with the room it has, in 5% steps up to 150%, so a big or maximized window is filled
    /// (2026-12-10 round 2: Ted found Large looked like Medium at a normal window size). Compact and Medium leave it at 1 (Compact's smaller size is in Text Size's scale, TextScale.Factor).
    /// </summary>
    private void ApplyLargeSize()
    {
        var scale = Settings.Current.AppSize == KodiakCleaner.Core.Util.AppSize.Large
            ? KodiakCleaner.Core.Util.AppSizes.LargeScale(SizeHost.ActualWidth, SizeHost.ActualHeight) : 1;
        var now = Root.LayoutTransform is ScaleTransform t ? t.ScaleX : 1;
        if (Math.Abs(now - scale) < 0.001) return;
        Root.LayoutTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);
        if (scale != 1) TextOptions.SetTextFormattingMode(Root, TextFormattingMode.Ideal);
        else Root.ClearValue(TextOptions.TextFormattingModeProperty);
    }

    private bool _started;

    private System.Windows.Threading.DispatcherTimer? _hoverTimer;

    /// <summary>Ready Tools: the mouse resting on a sidebar entry gets that tool ready before the click.</summary>
    private void Nav_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ViewModels.NavPage page } row || page.Key.Length == 0) return;
        _hoverTimer?.Stop();
        _hoverTimer = new System.Windows.Threading.DispatcherTimer { Interval = ReadyToolsService.HoverDelay };
        var timer = _hoverTimer;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (row.IsMouseOver) ReadyToolsService.Hovered(page.Key);
        };
        timer.Start();
    }

    /// <summary>The Beta notice, Getting Started or What's New, then the Ko-fi reminder.</summary>
    private void ShowStartPopups()
    {
        if (BetaNoticeWindow.ShouldShow) BetaNoticeWindow.ShowFor(this);
        // The donation pop-up comes after Getting Started or What's New is closed, never on top of it, so it shows from the
        // very first start with the right count (Ted, 0.8.64; it used to wait for the next start).
        // Getting Started and What's New are not modal, so the donation pop-up waits for their Closed event.
        var shownFirst = ShowWhatsNewIfUpdated();
        if (shownFirst is null) AfterFirstPopup();
        else shownFirst.Closed += (_, _) => AfterFirstPopup();
    }

    /// <summary>Tasks paused at the last close are offered first (Ted, 2026-12-16), then the support reminder.</summary>
    private void AfterFirstPopup()
    {
        try { PausedTaskService.Offer(_vm); }
        catch (Exception e) when (e is InvalidOperationException or System.IO.IOException) { KodiakCleaner.Core.Util.ActivityLog.Error("Running Tasks", e); }
        ShowDonationPrompt();
    }

    /// <summary>The task card rises and fades in when it appears (a short one-off animation, skipped with animations off).</summary>
    private void SlideInTaskCard()
    {
        if (!Motion.Instance.Enabled) return;
        var duration = TimeSpan.FromMilliseconds(220);
        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        TaskCard.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        TaskCard.RenderTransform.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new System.Windows.Media.Animation.DoubleAnimation(14, 0, duration) { EasingFunction = ease });
    }

    // The Time Guide sits along the bottom of the page (Ted, 2026-12-10), so the corner task card moves up above it.
    private void TimeGuideBar_SizeChanged(object sender, SizeChangedEventArgs e) => PlaceTaskCard();
    private void TimeGuideBar_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => PlaceTaskCard();
    private void PlaceTaskCard()
    {
        var bar = TimeGuideBar.IsVisible ? TimeGuideBar.ActualHeight : 0;
        if (_taskCardAtTop)
        {
            TaskCard.VerticalAlignment = VerticalAlignment.Top;
            TaskCard.Margin = new Thickness(0, 20, 20, 0);
        }
        else
        {
            TaskCard.VerticalAlignment = VerticalAlignment.Bottom;
            TaskCard.Margin = new Thickness(0, 0, 20, 20 + bar);
        }
    }

    private bool _taskCardAtTop;

    /// <summary>
    /// The corner task card never covers what has keyboard focus (WCAG 2.2 Focus Not Obscured, audit 2026-12-24): when Tab
    /// reaches something under the card, the card moves to the top corner, and back down when focus is under it there.
    /// </summary>
    private void KeepFocusInSight(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!TaskCard.IsVisible || e.NewFocus is not FrameworkElement focused || IsInside(focused, TaskCard) || !focused.IsVisible) return;
        try
        {
            var card = TaskCard.TransformToAncestor(this).TransformBounds(new Rect(TaskCard.RenderSize));
            var target = focused.TransformToAncestor(this).TransformBounds(new Rect(focused.RenderSize));
            if (!card.IntersectsWith(target)) return;
            _taskCardAtTop = !_taskCardAtTop;
            PlaceTaskCard();
        }
        catch (InvalidOperationException) { } // not in this window's visual tree (a pop-up)
    }

    private static bool IsInside(DependencyObject d, DependencyObject parent)
    {
        for (var p = d; p is not null; p = p is Visual ? System.Windows.Media.VisualTreeHelper.GetParent(p) : LogicalTreeHelper.GetParent(p))
            if (ReferenceEquals(p, parent)) return true;
        return false;
    }

    /// <summary>
    /// Closing while a page is still working (a scan, a wipe, a clean) asks first; Keep Open is the default (Ted, 2026-10-23).
    /// Close to System Tray keeps everything running, so it doesn't ask then.
    /// </summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        MainWindowSize.Save(this); // also when it only hides to the tray: the next start opens it the same way
        base.OnClosing(e); // Close to System Tray cancels the close here
        if (e.Cancel || Application.Current.Dispatcher.HasShutdownStarted || _closingConfirmed) return;
        if (!BackgroundTasks.ConfirmStop()) e.Cancel = true;
    }

    /// <summary>Set once the person agreed to stop running work, so the question isn't asked twice.</summary>
    private static bool _closingConfirmed;

    /// <summary>The close that was agreed to didn't happen (the permission prompt was declined).</summary>
    public static void ExitCancelled() => _closingConfirmed = false;

    /// <summary>Windows is signing out or shutting down: never hold that up with a question.</summary>
    public static void SkipExitQuestion() => _closingConfirmed = true;

    /// <summary>For Exit in the tray menu and Restart as Administrator, which close Kodiak Cleaner without the close button.</summary>
    public static bool ConfirmExit(string action = "Close")
    {
        if (!BackgroundTasks.ConfirmStop(action)) return false;
        _closingConfirmed = true;
        return true;
    }

    /// <summary>Shows a notice at the top of the page (the bar Check for Updates uses).</summary>
    private readonly Views.AutoHideNotice _noticeHide, _supportHide, _updateHide;

    public void ShowNotice(string text, NoticeKind kind = NoticeKind.Info) => _vm.ShowNotice(text, kind);

    /// <summary>Set for the copy that reopens after an update (UpdateService.UpdatedArg).</summary>
    public bool BringToFront { get; init; }

    /// <summary>
    /// A program started in the background (here, by the update once it finished) opens behind other windows, and its
    /// pop-ups with it. Briefly making the window topmost brings it to the front without taking the keyboard from anyone.
    /// </summary>
    private void ComeForward()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Topmost = true;
        Topmost = false;
        Activate();
    }

    /// <summary>Notes a slow start in the activity log (the time from launch to the first drawn window), to help explain one.</summary>
    private static void LogSlowStart()
    {
        try
        {
            var seconds = (DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalSeconds;
            if (seconds >= 5)
                KodiakCleaner.Core.Util.ActivityLog.Write("Start", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"The window took {seconds:0.0} seconds to appear."));
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
    }

    // The sidebar logo dances on hover (LogoDance.Attach) and when the Home button is clicked.
    private void Logo_Click(object sender, RoutedEventArgs e) => LogoDance.Play(Logo);

    private void FitWindow_Click(object sender, RoutedEventArgs e) => MainWindowSize.FitToScreen(this);

    private const double CollapsedSidebarWidth = 84;
    private const double NarrowWidth = 1040, WideAgainWidth = 1100;

    /// <summary>
    /// Ctrl+F jumps to the open page's search box (Hash Checker, Cleaner, Programs...), as in most Windows programs. Ctrl+K jumps to
    /// Find a Tool in the sidebar (0.9.42), opening the sidebar first when it's folded to icons.
    /// </summary>
    private void FindShortcut(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        if (e.Key == Key.K)
        {
            if (_vm.SidebarCollapsed) _vm.SidebarCollapsed = false;
            Dispatcher.BeginInvoke(() => FindTool.FocusBox(), System.Windows.Threading.DispatcherPriority.Input);
            e.Handled = true;
            return;
        }
        if (e.Key != Key.F) return;
        if (Views.SearchBox.FirstShownIn(Pages) is not { } box) return;
        box.FocusBox();
        e.Handled = true;
    }

    // Find a Tool: Enter opens the first match, Esc empties the box (and Down moves into the list, like Tab).
    private void FindTool_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _vm.OpenFirstMatch()) e.Handled = true;
        else if (e.Key == Key.Escape && _vm.IsFinding) { _vm.FindText = ""; e.Handled = true; }
    }

    /// <summary>Sizes the sidebar: icons only when collapsed, the default width when the paperclip is locked or
    /// Adjustable Sidebar Width is off, otherwise the saved width with a draggable edge.</summary>
    private void ApplySidebar()
    {
        var s = Settings.Current;
        var collapsed = _vm.SidebarCollapsed; // saved, or folded because the window is narrow
        var adjustable = !collapsed && !s.SidebarLocked && s.SidebarAdjustable;
        double width = collapsed ? CollapsedSidebarWidth : adjustable ? s.SidebarWidth : Settings.DefaultSidebarWidth;
        SidebarColumn.MinWidth = adjustable ? Settings.MinSidebarWidth : 0;
        SidebarColumn.MaxWidth = adjustable ? Settings.MaxSidebarWidth : double.PositiveInfinity;
        SidebarColumn.Width = new GridLength(width);
        SidebarEdge.Visibility = adjustable ? Visibility.Visible : Visibility.Collapsed;
        SidebarEdge.ContextMenu ??= SidebarEdgeMenu();
    }

    /// <summary>Right-click the sidebar's edge for set widths: a click way as well as dragging (WCAG 2.2 Dragging Movements, audit 2026-12-24).</summary>
    private System.Windows.Controls.ContextMenu SidebarEdgeMenu()
    {
        var menu = new System.Windows.Controls.ContextMenu();
        void Add(string header, double width)
        {
            var item = new System.Windows.Controls.MenuItem { Header = header };
            item.Click += (_, _) => SetSidebarWidth(width);
            menu.Items.Add(item);
        }
        Add("Narrow", Settings.MinSidebarWidth);
        Add("Normal", Settings.DefaultSidebarWidth);
        Add("Wide", Settings.MaxSidebarWidth);
        return menu;
    }

    private void SetSidebarWidth(double width)
    {
        Settings.Current.SidebarWidth = (int)Math.Round(Math.Clamp(width, Settings.MinSidebarWidth, Settings.MaxSidebarWidth));
        Settings.Current.Save();
        ApplySidebar();
    }

    private void SidebarEdge_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
        Settings.Current.SidebarWidth = (int)Math.Round(Math.Clamp(SidebarColumn.ActualWidth, Settings.MinSidebarWidth, Settings.MaxSidebarWidth));
        Settings.Current.Save();
    }

    // ===== Favorites (Ted, 2026-10-23): right-click to pin, unpin or move; drag to reorder, pin or unpin. =====

    private static NavPage? PageOf(object sender) => (sender as FrameworkElement)?.DataContext as NavPage;

    private void Nav_ContextMenuOpening(object sender, System.Windows.Controls.ContextMenuEventArgs e)
    {
        if (PageOf(sender) is not { CanPin: true } page || sender is not FrameworkElement target) return;
        e.Handled = true;
        var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = target };
        if (page.IsFavorite)
        {
            menu.Items.Add(MenuEntry("Unpin from Favorites", "\uE77A", true, () => _vm.Unpin(page)));
            menu.Items.Add(new System.Windows.Controls.Separator());
            // A to Z has no order of its own to change; the tooltip says where to switch it.
            var why = _vm.FavoritesAToZ ? "Favorites are shown A to Z. Choose Default Order in Settings › Tools › Sidebar to move them." : null;
            menu.Items.Add(MenuEntry("Move Up", "\uE74A", _vm.CanMoveFavorite(page, -1), () => Move(page, -1), why));
            menu.Items.Add(MenuEntry("Move Down", "\uE74B", _vm.CanMoveFavorite(page, 1), () => Move(page, 1), why));
        }
        else
        {
            menu.Items.Add(MenuEntry("Pin to Favorites", "\uE718", true, () => _vm.Pin(page)));
            menu.Items.Add(new System.Windows.Controls.Separator());
            menu.Items.Add(MenuEntry("Move Up", "\uE74A", _vm.CanMoveTool(page, -1), () => Move(page, -1)));
            menu.Items.Add(MenuEntry("Move Down", "\uE74B", _vm.CanMoveTool(page, 1), () => Move(page, 1)));
        }
        // Hiding only takes it off the sidebar; Settings › Tools brings it back where it was (Ted, 0.9.1 Beta).
        menu.Items.Add(new System.Windows.Controls.Separator());
        menu.Items.Add(MenuEntry("Hide from Sidebar", "\uED1A", true, () => _vm.Hide(page)));
        menu.IsOpen = true;
    }

    private void Move(NavPage page, int by)
    {
        if (page.IsFavorite) _vm.MoveFavorite(page, _vm.FavoritePages.IndexOf(page) + by);
        else _vm.MoveTool(page, _vm.ToolPages.IndexOf(page) + by);
    }

    private System.Windows.Controls.MenuItem MenuEntry(string header, string glyph, bool enabled, Action click, string? tip = null)
    {
        var item = new System.Windows.Controls.MenuItem
        {
            Header = header,
            IsEnabled = enabled,
            Icon = new System.Windows.Controls.TextBlock { Text = glyph, Style = (Style)FindResource("Icon"), FontSize = 14 },
        };
        if (tip is not null)
        {
            item.ToolTip = tip;
            ToolTipService.SetShowOnDisabled(item, true);
        }
        item.Click += (_, _) => click();
        return item;
    }

    // Dragging in the sidebar follows the mouse itself instead of using Windows drag and drop: run as administrator, the window's
    // drop target is handed to Explorer file drops (ElevatedFileDrop), which left the sidebar unable to drag (fixed 2026-10-23).
    private Point _dragStart;
    private NavPage? _pressed, _dragging;

    private void Nav_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _pressed = PageOf(sender) is { CanPin: true } page ? page : null;
        _dragStart = e.GetPosition(this);
    }

    private void Nav_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressed is null || _dragging is not null || e.LeftButton != MouseButtonState.Pressed) return;
        if (_vm.IsFinding) return; // Find a Tool shows part of the list, so an order dragged now would be saved wrong
        var moved = e.GetPosition(this) - _dragStart;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _dragging = _pressed;
        _pressed = null;
        _dragging.IsDragging = true; // outlined in the accent color while it moves
        Mouse.OverrideCursor = Cursors.SizeAll;
        // The window takes the mouse until the button is let go, so the entry's own click never fires.
        PreviewMouseMove += Drag_Move;
        PreviewMouseLeftButtonUp += Drag_Up;
        CaptureMouse();
        LostMouseCapture += Drag_Lost; // after taking it, since the entry losing the mouse to the window bubbles up here too
        e.Handled = true;
    }

    private static bool IsOver(FrameworkElement zone) =>
        zone.IsVisible && new Rect(0, 0, zone.ActualWidth, zone.ActualHeight).Contains(Mouse.GetPosition(zone));

    /// <summary>Where a drop at the mouse would land in a list: before the first entry whose middle is below the mouse.</summary>
    private static int IndexAt(System.Windows.Controls.ItemsControl list, int count)
    {
        for (var i = 0; i < count; i++)
            if (list.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement row && row.IsVisible &&
                Mouse.GetPosition(row).Y < row.ActualHeight / 2)
                return i;
        return count;
    }

    /// <summary>Tints Favorites or Tools while something from the other one is dragged over it (null clears both).</summary>
    private void ShowDropZone(Panel? zone)
    {
        var tint = (System.Windows.Media.Brush)FindResource("AccentTint");
        FavoritesZone.Background = zone == FavoritesZone ? tint : System.Windows.Media.Brushes.Transparent;
        ToolsDropArea.Background = zone == ToolsDropArea ? tint : System.Windows.Media.Brushes.Transparent;
    }

    // Within Favorites or Tools the entry moves as it's dragged; into the other list, the target list is tinted until it's let go.
    private void Drag_Move(object sender, MouseEventArgs e)
    {
        if (_dragging is not { } page) return;
        e.Handled = true;
        if (IsOver(FavoritesZone))
        {
            ShowDropZone(page.IsFavorite ? null : FavoritesZone);
            if (!page.IsFavorite || _vm.FavoritesAToZ) return;
            var at = IndexAt(FavoritesList, _vm.FavoritePages.Count);
            var from = _vm.FavoritePages.IndexOf(page);
            _vm.MoveFavorite(page, at > from ? at - 1 : at);
        }
        else if (IsOver(ToolsZone))
        {
            ShowDropZone(page.IsFavorite ? ToolsDropArea : null);
            ScrollNearEdge();
            if (page.IsFavorite || !_vm.ToolsVisible) return;
            var at = IndexAt(ToolsList, _vm.ToolPages.Count);
            var from = _vm.ToolPages.IndexOf(page);
            _vm.MoveTool(page, at > from ? at - 1 : at);
        }
        else ShowDropZone(null);
    }

    /// <summary>Dragging near the top or bottom of the Tools list scrolls it, so a tool can go anywhere in a long list.</summary>
    private void ScrollNearEdge()
    {
        const double edge = 28, step = 12;
        var y = Mouse.GetPosition(ToolsZone).Y;
        if (y < edge) ToolsZone.ScrollToVerticalOffset(ToolsZone.VerticalOffset - step);
        else if (y > ToolsZone.ActualHeight - edge) ToolsZone.ScrollToVerticalOffset(ToolsZone.VerticalOffset + step);
    }

    // A tool let go over Favorites is pinned there; a favorite let go over Tools is unpinned there.
    private void Drag_Up(object sender, MouseButtonEventArgs e)
    {
        if (_dragging is not { } page) return;
        e.Handled = true;
        if (!page.IsFavorite && IsOver(FavoritesZone))
            _vm.Pin(page, IndexAt(FavoritesList, _vm.FavoritePages.Count));
        else if (page.IsFavorite && IsOver(ToolsZone))
            _vm.Unpin(page, _vm.ToolsVisible ? IndexAt(ToolsList, _vm.ToolPages.Count) : -1);
        EndDrag();
    }

    /// <summary>The window lost the mouse (another program, a pop-up): the drag ends where it is.</summary>
    private void Drag_Lost(object sender, MouseEventArgs e)
    {
        if (e.OriginalSource == this) EndDrag();
    }

    private void EndDrag()
    {
        if (_dragging is not { } page) return;
        _dragging = null;
        page.IsDragging = false;
        PreviewMouseMove -= Drag_Move;
        PreviewMouseLeftButtonUp -= Drag_Up;
        LostMouseCapture -= Drag_Lost;
        if (IsMouseCaptured) ReleaseMouseCapture();
        Mouse.OverrideCursor = null;
        ShowDropZone(null);
    }

    /// <summary>Game Mode (Ted, 2026-12-20): a scheduled run handed to the open copy waits while a game plays, then runs.</summary>
    private static async Task WhenNoGame(string what, Func<Task> run)
    {
        if (await GameModeWatch.WaitWhilePlayingAsync(what)) await run();
    }

    /// <summary>Command-line / jump list arguments, e.g. --page=registry.</summary>
    public void HandleArgs(IEnumerable<string> args)
    {
        foreach (var a in args)
        {
            if (a.StartsWith(Integration.PageArgPrefix, StringComparison.OrdinalIgnoreCase))
                _vm.Navigate(a[Integration.PageArgPrefix.Length..]);
            else if (a.Equals(Integration.AutoCleanArg, StringComparison.OrdinalIgnoreCase))
                Task.Run(AutoClean.Run);
            else if (a.Equals(UpdateHistoryService.Arg, StringComparison.OrdinalIgnoreCase))
                _ = UpdateHistoryService.CheckAsync();
            else if (a.Equals(ScheduledUpdateCheck.Arg, StringComparison.OrdinalIgnoreCase))
                _ = WhenNoGame("Scheduled Update Check", () => ScheduledUpdateCheck.RunInOpenCopyAsync(msg => ((App)Application.Current).Notify(msg, "updates", NoticeTopic.Updates)));
            else if (a.Equals(StartupGuard.Arg, StringComparison.OrdinalIgnoreCase))
                _ = StartupGuard.RunInOpenCopyAsync(msg => ((App)Application.Current).Notify(msg, "startup", NoticeTopic.StartupReview));
            else if (a.Equals(MoveKitSchedule.Arg, StringComparison.OrdinalIgnoreCase))
                _ = WhenNoGame("The automatic move kit", () => MoveKitSchedule.RunInOpenCopyAsync(msg => ((App)Application.Current).Notify(msg, "movepc", NoticeTopic.DueTools, NoticeKind.Warning)));
            else if (KodiakCleaner.Core.Tools.DriveHealthScan.ParseArg(a) is { } driveScan)
                _ = WhenNoGame("Drive Health's scheduled scan", () => DriveHealthScanner.RunInOpenCopyAsync(driveScan, msg => ((App)Application.Current).Notify(msg, "drivehealth", NoticeTopic.DriveHealth, NoticeKind.Warning)));
            else if (a.StartsWith(ScheduledCleaning.Arg, StringComparison.OrdinalIgnoreCase))
            {
                var id = a[ScheduledCleaning.Arg.Length..];
                Task.Run(() => { if (GameModeWatch.WaitWhilePlaying("Scheduled cleaning")) ScheduledCleaning.Run(id); });
            }
            // Explorer's right-click > Shred with Kodiak Cleaner: the path joins File Shredder's list; nothing is shredded until Shred Files.
            else if (KodiakCleaner.Core.Tools.FileShredder.ParseArg(a) is { } shred)
            {
                _vm.Navigate("shredder");
                _vm.FileShredder.Add(new[] { shred });
            }
            // Started in Windows Task Manager's place (Ctrl+Shift+Esc): Windows adds Task Manager's own path and switches.
            else if (KodiakCleaner.Core.Tools.TaskManager.TaskManagerKey.IsTaskManagerArg(a))
                _vm.Navigate(KodiakCleaner.Core.Tools.TaskManager.TaskManagerKey.PageKey);
            // A file's path (Open With, or dropped on the exe): an archive or disc image opens in Archives and Discs.
            else if (!a.StartsWith('-') && !a.StartsWith('/') && Path.IsPathFullyQualified(a) && File.Exists(a))
            {
                _vm.Navigate("archives");
                _ = _vm.Archives.OpenPathAsync(a);
            }
        }
    }

    private void DismissNotice_Click(object sender, RoutedEventArgs e) => _vm.Notice = "";
    private void DismissDonation_Click(object sender, RoutedEventArgs e) => _vm.ShowDonationBanner = false;
    private void Donate_Click(object sender, RoutedEventArgs e) => Donation.OpenKoFi();

    public void ShowFullChangelog()
    {
        _vm.ShowChangelog();
        Activate();
    }

    public void RefreshStartup() => _vm.Startup.RefreshCommand.Execute(null);

    /// <summary>Opened again from the tray (Ted, 2026-12-09): Open To's page, and Running Tasks over it while something runs.</summary>
    public void Returned()
    {
        if (_vm.ReturnToOpenToPage())
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, ShowRunningTasks); // once the window is up
    }

    /// <summary>The Running Tasks pop-up over this window.</summary>
    public void ShowRunningTasks() => RunningTasksWindow.ShowFor(this, _vm);

    /// <summary>Opens a Settings page by key ("terms", "about", ...).</summary>
    public void OpenSettings(string key)
    {
        _vm.Navigate(key);
        Activate();
    }

    /// <summary>Resource Watch with one program picked (from an alert).</summary>
    public void ShowProgram(string programId) => _vm.ResourceWatch.ShowProgram(programId);

    /// <summary>Resource Watch's Limits and Settings (Is This Normal? > Change Warnings).</summary>
    public void ShowResourceSettings() => _vm.ResourceWatch.ShowSettings = true;

    /// <summary>Task Manager's flat list searched for one program (Is This Normal? > Show in Task Manager).</summary>
    public void FindInTaskManager(string name)
    {
        _vm.TaskManager.ShowProcesses = true;
        _vm.TaskManager.Focus = null;
        _vm.TaskManager.Filter = name;
    }

    // Skipped when Kodiak Cleaner is closing or sitting in the tray.
    private void ShowDonationPrompt()
    {
        if (Donation.ShouldPrompt && IsLoaded && IsVisible) DonationWindow.ShowFor(this);
    }

    /// <summary>
    /// First launch: Getting Started. First launch after an update: What's New, listing every change since
    /// the version the person had before.
    /// </summary>
    /// <returns>The Getting Started or What's New window that was shown, or null.</returns>
    private Window? ShowWhatsNewIfUpdated()
    {
        Window? shown = null;
        var s = Settings.Current;
        var current = AppInfo.Version;
        Version? previous = Version.TryParse(s.LastSeenVersion, out var v) ? Changelog.Normalize(v) : null;

        if (previous is null)
        {
            shown = WelcomeWindow.ShowFor(this);
        }
        else if (previous < current && s.ShowWhatsNewAfterUpdate)
        {
            var releases = Changelog.Since(AppInfo.Releases, previous, current);
            if (releases.Count > 0)
            {
                shown = WhatsNewWindow.ShowFor(releases, previous);
            }
        }

        if (previous is null || previous != current)
        {
            s.LastSeenVersion = current.ToString(3);
            s.Save();
        }
        return shown;
    }
}
