# Lists and Tables

Part of the project rules ([CLAUDE.md](../../CLAUDE.md)). Read before changing: tables, multi-select, row clicks, right-click menus, type to find, ticking totals, empty lists, search boxes.

- Tables: alternating rows (`RowAlt`), `RowHover`, `RowLine` and a draggable `ColumnDivider` in the header only, all theme
  tokens. Batch actions use a fixed 48px checkbox column (`CanUserResize=False`, `CheckColumnHeader`, no divider; header box
  selects all) plus buttons above the table and a right-click menu; switches go at the right end.
- Multi-select (Ted, 0.8.49; every list 0.8.90): the shared DataGrid style is `SelectionMode="Extended"` and switches on `Views/ListSelect`
  for every table and ItemsControl (0.8.92: a drag starts anywhere on the list's Card border and always shows an accent outline;
  tables highlight the covered rows by item index, so it scrolls and survives virtualization; tick-box lists tick the covered rows,
  highlight whole rows on hover and when ticked via an adorner, and a click anywhere on a row ticks it, tables too since 0.9.25; Space ticks highlighted rows). Only `ListSelectTests.SingleRowTables` may say `SelectionMode="Single"`; a table or list never gets
  its own Style (it would lose ListSelect). Tables with a right-click menu pass their highlighted rows to the view model's `Highlighted`. Right-click actions act on every highlighted row (`GridRightClick` keeps a
  selection when the clicked row is in it); the buttons act on ticked rows, else the highlighted ones. Repair and Rename need exactly one row.
- Row clicks and list menus (Ted, 2026-12-01, `Views/RowActions`, switched on by ListSelect): a plain click anywhere on a table row with a
  tick column ticks/unticks it (not on its box, buttons, switches, text boxes; double-click keeps its action); Shift-click ticks the range
  from the last clicked row (tick-box lists: in screen order down each column); Ctrl-click only highlights (Ted's choice). Every table's
  right-click menu (one is made for tables without) keeps the page's own entries on top and adds Select All (Ctrl+A) / Select None /
  Invert Selection, Tick/Untick Highlighted (2+ highlighted), Copy (Ctrl+C, highlighted rows as tab-separated text, column names first for
  2+), and Copy Path / Open File Location for rows with a full path (FullPath, Path, FilePath, File.Path, Location) unless the page has its
  own. Tick-box lists on a Card get Select All / Select None / Invert. Select All/None use the table's header box (the page's rules); other bulk
  ticks go through the page's `ITickRows.SetTicks` (CheckTally.Bulk, Duplicate Finder's Bulk; Cleaner skips caution items). Tables set
  `RowActions.SelectAll="False"` where ticking everything is one slip from disaster (Drive Wiper, Driver Cleaner, Duplicate Finder). Menus
  say "Open File Location", never "Show in Folder". `RowActionsTests` checks these.
- Type to find (Ted, 2026-11-28, as in File Explorer): the shared DataGrid and ItemsControl styles also switch on `Views/TypeAhead`
  (matching in Core `Util/TypeAheadSearch`): typing in a focused table or list jumps to the first entry whose name starts with the
  text (letters within 1 s make a word, the same letter again steps through matches, wraps; never filters). Tables highlight that one
  row and focus its cell (Narrator reads it); lists only take part when their rows hold a tick box, radio button or button, which gets the
  focus. Names: `views:TypeAhead.Path`, else the first column with a text header (its SortMemberPath), else Name/Title/Label/Header/
  Text/DisplayName. `views:TypeAhead.Group` joins lists in one window (the main sidebar's three lists are "Sidebar"). Never takes keys
  from text boxes, editable drop-downs or a ComboBox/ListBox inside the list; Space only mid-word (ListSelect's Space tick checks
  `TypeAhead.IsTyping`). `TypeAheadTests` requires every table's first named column to have a SortMemberPath (or Path, or a Name binding).
- Ticking (Ted, 2026-10-24): a table's Select All box reads a running total (`ViewModels/CheckTally.cs`), never `Rows.All(r => r.IsChecked)`;
  re-reading every row on each tick froze the app on long lists. Ticking many rows at once goes inside `Tally.Bulk(...)` so the page updates once.
  Registry, Programs, Large Files, Scheduled Tasks, Hash Checker and Mass Rename use it; Duplicate Finder keeps its own totals (`Ticked`, `Bulk`).
  Short fixed lists (drives, restore points, startup entries) may still count directly, listed in `TickTotalsTests.ShortLists` with why;
  TickTotalsTests fails for any other Select All box that doesn't read `Tally.State`, so every new tool follows this.
- Empty lists (Ted, 2026-10-23): every DataGrid and ItemsControl sets `views:Placeholder.Text` (Views/Placeholder.cs), a full sentence saying
  what shows there and how to fill it ("… show here after you click Search."), drawn faintly in the middle while the list is empty.
  `PlaceholderTests.NeverEmpty` lists the exceptions (fixed choices, lists hidden or explained when empty) with a reason; new lists need one or the other.
  Since 0.9.9 Beta (UI details round, Ted 2026-11-19) a list can also set `Placeholder.Title` (Title Case: what's missing, "No Duplicates Yet")
  and `Placeholder.Action` + `Placeholder.Command` (the one step that fills it, a plain button with the page button's own words).
- Search boxes above tables use `Views/SearchBox`; Select All ticks only what the search shows. Every search box must be a SearchBox (Ted, 0.9.42: it has the clear X, and Esc clears; SearchClearTests fails on a hand-made search TextBox).
