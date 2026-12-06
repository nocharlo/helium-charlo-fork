using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Serialization;
using System.Runtime.InteropServices;
using Playnite.SDK;
using Playnite.SDK.Controls;
using Playnite.SDK.Events;
using Playnite.SDK.Models;
namespace HeliumNavigator
{
    public sealed class Navigator : PluginUserControl
    {
        private readonly IPlayniteAPI api;
        private readonly LibraryStateAdapter library;
        private readonly NavigatorDiagnostics diagnostics;
        private readonly NavigatorPlugin plugin;
        private readonly NavigatorGameActions gameActions;
        private readonly Grid root;
        private readonly ListBox list;
        private GameRow contextTargetRow;
        private readonly TextBox search;
        private readonly Popup sortGroupPopup;
        private readonly Button sortGroupButton;
        private readonly TextBlock sortSummary;
        private readonly ComboBox groupOptions, sortOptions;
        private readonly RadioButton orderAscending, orderDescending;
        private readonly FrameworkElement orderSection;
        private bool updatingSortGroupUi;
        private readonly TextBlock count, status;
        private readonly Button toggle;
        private readonly Thumb grip;
        private readonly FrameworkElement tools;
        private readonly Button homeButton;
        private readonly Button recentButton, readyButton, filtersButton;
        private readonly Button closeFilters, clearAllFilters;
        private readonly TextBlock filterIndicator;
        private readonly Popup filtersPopup;
        private readonly TextBox filterOptionSearch;
        private readonly NavigatorFilterPanel filterPanel;
        private readonly ReadyToPlayState readyState = new ReadyToPlayState();
        private volatile bool filterOptionsDirty;
        private int? shortcutGroupingOverride;
        private int previousGrouping;
        private Button reopenButton;
        private readonly DispatcherTimer timer, searchTimer;
        private readonly DispatcherTimer coverClickTimer, sidebarClickTimer;
        private Guid pendingSidebarId;
        private Guid navigatorSelectionId;
        private DateTime navigatorSelectionAt;
        private bool panelRequested;
        private DateTime panelRequestedAt;
        private ListBox nativeGridList;
        private ListBoxItem coverDownItem;
        private Point coverDownPosition;
        private ListBoxItem sidebarDownItem;
        private Point sidebarDownPosition;
        private Guid pendingCoverId;
        private readonly Preferences prefs;
        private bool active, syncing, reportedError;
        private bool compact, navigatedDetails;
        private HwndSource navigationWindowSource;
        private FrameworkElement detailsBorder;
        private FrameworkElement observedOverview;
        private DispatcherOperation pendingPanelAnchor;
        private BindingBase detailsVisibilityBinding;
        private FrameworkElement nativeDetailsList;
        private double gridOffset;
        private Guid[] gridIds;
        private string gridSort, gridSortDirection, gridGrouping;
        private Window window;
        private DesktopView lastDesktopView;
        private DispatcherOperation pendingViewSelection;
        private DispatcherOperation pendingOrganizationRestore;
        private DispatcherOperation pendingMetadataSelection;
        private DispatcherOperation pendingNeutralSelection;
        private NavigatorViewSnapshot neutralOrganization;
        private FilterPresetSettings neutralFilters;
        private readonly NavigatorOrganizationSelection organizationSelection = new NavigatorOrganizationSelection();
        private int dirty = 1;
        private DateTime nextActivityChange = DateTime.MaxValue;
        private DateTime lastRefreshTime;
        private readonly object updateGate = new object();
        private readonly HashSet<Guid> pendingGameIds = new HashSet<Guid>();
        private Guid[] lastOrderIds = new Guid[0];
        private NavigatorViewSnapshot lastViewState;
        private List<GameRow> rows = new List<GameRow>();
        private Dictionary<Guid, Brush> completionStatusBrushes = new Dictionary<Guid, Brush>();
        private ListCollectionView view;
        private int rebuildGeneration;
        private HashSet<Guid> revealAfterExplicitReorganization;
        private int NavigatorGrouping => shortcutGroupingOverride ?? prefs.Grouping;
        private NavigatorSortMode SortMode => NavigatorSortPolicy.ValidMode(prefs.SortMode);
        private int EffectiveGrouping => NavigatorRefreshDecision.EffectiveGrouping(NavigatorGrouping, library.Grouping, prefs.RecentActivityGroupingStyle);
        private readonly NavigatorGroupState groupState = new NavigatorGroupState();
        public Navigator(IPlayniteAPI api, NavigatorPlugin plugin)
        {
            this.api = api; this.plugin = plugin; library = new LibraryStateAdapter(api);
            gameActions = new NavigatorGameActions(api.Database.Games.Get, api.StartGame, api.InstallGame,
                NavigatorGameActions.BindNativeEditor(api.MainView), api.Database.Games.Update, api.StartGameAction);
            diagnostics = new NavigatorDiagnostics(NavigatorDiagnostics.Requested(),
                message => LogManager.GetLogger().Info(message));
            prefs = plugin.Settings;
            prefs.Width = Logic.ClampWidth(prefs.Width);
            using (var stream = typeof(Navigator).Assembly.GetManifestResourceStream("HeliumNavigator.Navigator.xaml"))
                root = (Grid)XamlReader.Load(stream);
            Content = root;
            list = (ListBox)root.FindName("Games"); search = (TextBox)root.FindName("Search");
            list.DataContext = prefs;
            list.Tag = groupState;
            count = (TextBlock)root.FindName("Count");
            sortGroupPopup = (Popup)root.FindName("SortGroupPopup");
            sortGroupButton = (Button)root.FindName("SortGroupButton");
            sortSummary = (TextBlock)root.FindName("SortSummary");
            groupOptions = (ComboBox)root.FindName("GroupOptions");
            sortOptions = (ComboBox)root.FindName("SortOptions");
            orderAscending = (RadioButton)root.FindName("OrderAscending");
            orderDescending = (RadioButton)root.FindName("OrderDescending");
            orderSection = (FrameworkElement)root.FindName("OrderSection");
            status = (TextBlock)root.FindName("Status"); toggle = (Button)root.FindName("CollapseButton");
            grip = (Thumb)root.FindName("ResizeGrip"); tools = (FrameworkElement)root.FindName("Tools");
            homeButton = (Button)root.FindName("HomeButton");
            recentButton = (Button)root.FindName("RecentButton");
            readyButton = (Button)root.FindName("ReadyButton");
            filtersButton = (Button)root.FindName("FiltersButton");
            closeFilters = (Button)root.FindName("CloseFilters");
            clearAllFilters = (Button)root.FindName("ClearAllFilters");
            filterIndicator = (TextBlock)root.FindName("FilterIndicator");
            filtersPopup = (Popup)root.FindName("FiltersPopup");
            filterOptionSearch = (TextBox)root.FindName("FilterOptionSearch");
            filterPanel = new NavigatorFilterPanel(prefs, (Border)root.FindName("FilterWorkspaceFrame"),
                (FilterWorkspaceColumns)root.FindName("FilterSections"),
                (WrapPanel)root.FindName("ActiveFilters"), filterOptionSearch,
                (TextBlock)root.FindName("FilterSearchEmpty"),
                field => field.Choices(api),
                change => Safe(() => ApplyGlobalFilterChange(change)));
            previousGrouping = NavigatorGrouping == 4 ? 0 : NavigatorGrouping;
            groupState.Mode = EffectiveGrouping;
            timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(1500) };
            timer.Tick += (s, e) => { RecomputeLayout(); Refresh(); Safe(RefreshGlobalFilterUi); UpdateSortGroupUi(); };
            searchTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(180) };
            searchTimer.Tick += (s, e) => { searchTimer.Stop(); ApplySearch(); };
            coverClickTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher);
            coverClickTimer.Tick += (s, e) => {
                coverClickTimer.Stop();
                if (active && library.ActiveDesktopView == DesktopView.Grid &&
                    library.IsSelected(pendingCoverId))
                    Safe(() => Navigate(pendingCoverId, prefs.GridCoverClickAction));
            };
            sidebarClickTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher);
            sidebarClickTimer.Tick += (s, e) => {
                sidebarClickTimer.Stop();
                if (active && library.IsSelected(pendingSidebarId))
                    Safe(() => Navigate(pendingSidebarId, prefs.SidebarClickAction));
            };
            search.TextChanged += (s, e) => { searchTimer.Stop(); searchTimer.Start(); };
            sortGroupButton.Click += (s, e) => { filtersPopup.IsOpen = false; UpdateSortGroupUi(); sortGroupPopup.IsOpen = !sortGroupPopup.IsOpen; };
            NavigatorOrganizationControls.ConfigureSelector(groupOptions, mode =>
                ChangeGrouping((NavigatorGroupingMode)mode.Id, GroupingOrigin.Selector));
            NavigatorOrganizationControls.ConfigureSelector(sortOptions, mode => {
                if (!updatingSortGroupUi && mode.Id != (int)SortMode) SetSortMode(mode.SortPolicy);
            });
            PopulateOrganizationChoices();
            sortGroupPopup.Opened += (s, e) => { PopulateOrganizationChoices(); groupOptions.Focus(); };
            sortGroupPopup.Closed += (s, e) => {
                groupOptions.IsDropDownOpen = sortOptions.IsDropDownOpen = false;
            };
            orderAscending.Checked += (s, e) => SetSortDirection(false);
            orderDescending.Checked += (s, e) => SetSortDirection(true);
            ((Button)root.FindName("SortClose")).Click += (s, e) => DismissSortGroup();
            ((Button)root.FindName("SortDone")).Click += (s, e) => DismissSortGroup();
            sortGroupPopup.PreviewKeyDown += SortGroupPopupPreviewKeyDown;
            homeButton.Click += (sender, args) => Safe(() => ReturnToGrid());
            recentButton.Click += (sender, args) => Safe(() =>
                ChangeGrouping((NavigatorGroupingMode)Logic.ToggleRecentGrouping(NavigatorGrouping, previousGrouping),
                    GroupingOrigin.RecentShortcut));
            readyButton.Click += (sender, args) => Safe(() => ApplyGlobalFilterChange(state => readyState.Toggle(state)));
            filtersPopup.CustomPopupPlacementCallback = filterPanel.Place;
            filterPanel.EnableWindowGestures(filtersPopup, (Thumb)root.FindName("FilterTitleGrip"),
                (Thumb)root.FindName("FilterSizeGrip"), Save);
            filtersButton.Click += (sender, args) => Safe(() => {
                sortGroupPopup.IsOpen = false;
                if (!filtersPopup.IsOpen) filterPanel.Position(filtersPopup, window);
                filtersPopup.IsOpen = !filtersPopup.IsOpen;
            });
            filtersPopup.Opened += (s, e) => {
                filterOptionsDirty = true;
                Safe(RefreshGlobalFilterUi);
                filterOptionSearch.Focus();
            };
            filtersPopup.Closed += (s, e) => {
                filterPanel.FlushText();
                Safe(RefreshGlobalFilterUi);
                if (active && !IsCollapsed()) filtersButton.Focus();
            };
            filtersPopup.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { filtersPopup.IsOpen = false; e.Handled = true; } };
            closeFilters.Click += (sender, args) => filtersPopup.IsOpen = false;
            clearAllFilters.Click += (sender, args) => filterPanel.ClearAll();
            toggle.Click += (sender, args) => {
                sortGroupPopup.IsOpen = false;
                prefs.Collapsed = !prefs.Collapsed;
                ApplySize(); RecomputeLayout(); Save(); if (!IsCollapsed()) Refresh();
            };
            grip.DragDelta += (s, e) => { prefs.Width = Logic.ClampWidth(prefs.Width + e.HorizontalChange); ApplySize(); RecomputeLayout(); };
            grip.DragCompleted += (s, e) => Save();
            list.SelectionChanged += (s, e) => {
                if (!syncing && list.SelectedItem is GameRow row) Safe(() => SelectGame(row.Id));
            };
            list.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(SidebarDown), true);
            list.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler(SidebarUp), true);
            list.MouseDoubleClick += (s, e) => {
                sidebarClickTimer.Stop();
                if (RowUnderPointer(e.OriginalSource as DependencyObject) != null) StartSelected();
            };
            list.PreviewMouseRightButtonDown += (s, e) => {
                // A WPF ListBoxItem selects on right-button down. The menu opens on release.
                if (RowUnderPointer(e.OriginalSource as DependencyObject) != null) e.Handled = true;
            };
            ConfigureGameActions();
            Loaded += OnLoaded; Unloaded += OnUnloaded;
            UpdateSortGroupUi();
            ApplySize();
        }
        private ListBoxItem RowUnderPointer(DependencyObject source)
        {
            return source == null ? null : ItemsControl.ContainerFromElement(list, source) as ListBoxItem;
        }
        private void ConfigureGameActions()
        {
            var database = api.Database;
            var menu = new ContextMenu { Style = (Style)root.FindResource("NavigatorContextMenuStyle") };
            menu.Resources.MergedDictionaries.Add(root.Resources);
            var auxiliaryActions = new List<MenuItem>();
            var auxiliarySeparator = new Separator { Visibility = Visibility.Collapsed };
            var launch = new MenuItem { Header = "Play" };
            var edit = new MenuItem { Header = "Edit Game", InputGestureText = "F3" };
            var favorite = new MenuItem();
            var hidden = new MenuItem();
            var categories = new MenuItem { Header = "Set Category" };
            var completion = new MenuItem { Header = "Set Completion Status" };
            var links = new MenuItem { Header = "Links" };
            var filesSeparator = new Separator();
            var manageSeparator = new Separator();
            var shortcut = new MenuItem { Header = "Create Desktop Shortcut" };
            var folder = new MenuItem { Header = "Open Installation Location" };
            var manual = new MenuItem { Header = "Open Manual" };
            var installSize = new MenuItem { Header = "Calculate Install Size" };
            var remove = new MenuItem { Header = "Remove" };
            var uninstall = new MenuItem { Header = "Uninstall" };
            var extensions = new MenuItem { Header = "Extensions" };
            var extensionsSeparator = new Separator();
            menu.Items.Add(launch);
            menu.Items.Add(auxiliarySeparator);
            menu.Items.Add(links);
            menu.Items.Add(filesSeparator);
            menu.Items.Add(folder);
            menu.Items.Add(shortcut);
            menu.Items.Add(installSize);
            menu.Items.Add(manual);
            menu.Items.Add(manageSeparator);
            menu.Items.Add(favorite);
            menu.Items.Add(hidden);
            menu.Items.Add(new Separator());
            if (gameActions.HasNativeEditor) menu.Items.Add(edit);
            menu.Items.Add(categories);
            menu.Items.Add(completion);
            var removeSeparator = new Separator();
            menu.Items.Add(removeSeparator);
            menu.Items.Add(remove);
            menu.Items.Add(uninstall);
            menu.Items.Add(extensionsSeparator);
            menu.Items.Add(extensions);
            list.ContextMenu = menu;

            GameRow menuRow = null;
            var timing = NavigatorMenuTiming.Requested()
                ? new NavigatorMenuTiming(message => LogManager.GetLogger().Info(message)) : null;
            menu.Opened += (s, e) => { SetContextTarget(menuRow); timing?.Opened(); };
            menu.Closed += (s, e) => { menuRow = null; SetContextTarget(null); timing?.Cancel(); };
            if (timing != null) list.Unloaded += (s, e) => timing.Cancel();
            Guid target = Guid.Empty;
            var offered = NavigatorLaunchAction.Unavailable;
            bool setFavorite = false, setHidden = false;
            launch.Click += (s, e) => Safe(() => gameActions.Launch(target, offered));
            edit.Click += (s, e) => Safe(() => EditGame(target));
            var nativeActions = new[] {
                new { Item = shortcut, Name = "HeliumCharlo_CreateShortcut", Icon = "DesktopShortcutIcon", Available = (Func<Game, bool>)(_ => true) },
                new { Item = folder, Name = "HeliumCharlo_OpenInstallLocation", Icon = "OpenFolderIcon", Available = (Func<Game, bool>)CanOpenInstallDirectory },
                new { Item = manual, Name = "HeliumCharlo_OpenManual", Icon = "ManualIcon", Available = (Func<Game, bool>)CanOpenManual },
                new { Item = installSize, Name = "HeliumCharlo_CalculateInstallSize", Icon = "InstallSizeIcon", Available = (Func<Game, bool>)CanOpenInstallDirectory },
                new { Item = remove, Name = "HeliumCharlo_RemoveGame", Icon = "RemoveGameIcon",
                    Available = (Func<Game, bool>)CanManageGame },
                new { Item = uninstall, Name = "HeliumCharlo_UninstallGame", Icon = "HeliumCharlo_UninstallIcon",
                    Available = (Func<Game, bool>)(g => g.IsInstalled && !g.IsCustomGame && CanManageGame(g)) }
            };
            foreach (var action in nativeActions)
                action.Item.Click += (s, e) => Safe(() => gameActions.RunNative(target, NativeGameCommand(action.Name), action.Available));
            favorite.Click += (s, e) => Safe(() => {
                var id = target;
                ApplyGameMetadataChange(id, () => gameActions.SetFavorite(id, setFavorite));
            });
            hidden.Click += (s, e) => Safe(() => {
                var id = target;
                ApplyGameMetadataChange(id, () => gameActions.SetHidden(id, setHidden));
            });
            list.ContextMenuOpening += (s, e) => {
                timing?.Begin();
                sidebarClickTimer.Stop();
                // Keyboard invocation uses the selected occurrence even when the pointer is over another row.
                GameRow row;
                using (NavigatorMenuTiming.Measure(timing, NavigatorMenuTiming.Phase.Target))
                    row = e.CursorLeft < 0 || e.CursorTop < 0 ? list.SelectedItem as GameRow
                        : RowUnderPointer(Mouse.DirectlyOver as DependencyObject)?.DataContext as GameRow;
                if (row == null) {
                    timing?.Cancel();
                    e.Handled = true;
                    return;
                }
                menuRow = row;
                target = row.Id;
                using (NavigatorMenuTiming.Measure(timing, NavigatorMenuTiming.Phase.NativeActions))
                    offered = gameActions.LaunchAction(target);
                var gameId = target;
                Game game;
                using (NavigatorMenuTiming.Measure(timing, NavigatorMenuTiming.Phase.Metadata))
                    game = database.Games.Get(gameId);
                using (NavigatorMenuTiming.Measure(timing, NavigatorMenuTiming.Phase.NativeActions))
                    launch.Header = NavigatorGameActions.LaunchHeader(game, offered);
                launch.IsEnabled = offered != NavigatorLaunchAction.Unavailable;
                NavigatorMenuIcons.Set(this, launch, offered == NavigatorLaunchAction.Install ? "InstallIcon" : "PlayIcon", timing);
                foreach (var item in auxiliaryActions) menu.Items.Remove(item);
                auxiliaryActions = gameActions.CreateAuxiliaryActionItems(game,
                    error => LogManager.GetLogger().Warn("Navigator game action error: " + error.GetType().Name), timing);
                var auxiliaryIndex = menu.Items.IndexOf(auxiliarySeparator);
                foreach (var item in auxiliaryActions) menu.Items.Insert(auxiliaryIndex++, item);
                auxiliarySeparator.Visibility = auxiliaryActions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                PopulateGameLinks(links, game, timing);
                foreach (var action in nativeActions) {
                    using (NavigatorMenuTiming.Measure(timing, NavigatorMenuTiming.Phase.NativeActions)) {
                        var command = NativeGameCommand(action.Name);
                        action.Item.Visibility = game != null && command != null && action.Available(game)
                            ? Visibility.Visible : Visibility.Collapsed;
                        action.Item.IsEnabled = action.Item.Visibility == Visibility.Visible && command.CanExecute(game);
                    }
                    if (action.Item.Visibility == Visibility.Visible)
                        NavigatorMenuIcons.Set(this, action.Item, action.Icon, timing);
                }
                NavigatorPluginMenu.Populate(extensions, this, game, () => api.Addons.Plugins,
                    database.Games.Get, error => LogManager.GetLogger().Warn("Navigator extension menu error: " + error.GetType().Name), timing);
                extensionsSeparator.Visibility = extensions.Visibility;
                filesSeparator.Visibility = links.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
                manageSeparator.Visibility = nativeActions.Take(4).Any(action => action.Item.Visibility == Visibility.Visible)
                    || links.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
                removeSeparator.Visibility = remove.Visibility == Visibility.Visible || uninstall.Visibility == Visibility.Visible
                    ? Visibility.Visible : Visibility.Collapsed;
                setFavorite = game?.Favorite != true;
                setHidden = game?.Hidden != true;
                favorite.Header = setFavorite ? "Add to Favorites" : "Remove from Favorites";
                hidden.Header = setHidden ? "Hide this game" : "Unhide this game";
                NavigatorMenuIcons.Set(this, favorite, setFavorite ? "AddFavoritesIcon" : "RemoveFavoritesIcon", timing);
                NavigatorMenuIcons.Set(this, hidden, setHidden ? "HideIcon" : "UnHideIcon", timing);
                NavigatorMenuIcons.Set(this, edit, "EditGameIcon", timing);
                favorite.IsEnabled = hidden.IsEnabled = game != null;
                var categoryIds = new HashSet<Guid>(game?.CategoryIds ?? Enumerable.Empty<Guid>());
                categories.Items.Clear();
                foreach (var category in NavigatorMenuTiming.ReadMetadata(database.Categories.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase), timing)) {
                    var id = category.Id;
                    AddMetadataChoice(categories, category.Name, categoryIds.Contains(id), gameId,
                        () => gameActions.ToggleCategory(gameId, database.Categories.Get(id)));
                }
                if (categories.Items.Count == 0)
                    categories.Items.Add(new MenuItem { Header = "No categories defined", IsEnabled = false });
                categories.IsEnabled = completion.IsEnabled = game != null;

                completion.Items.Clear();
                var statusId = game?.CompletionStatusId;
                AddMetadataChoice(completion, "None", statusId == Guid.Empty, gameId,
                    () => gameActions.SetCompletionStatus(gameId, Guid.Empty, null));
                foreach (var item in NavigatorMenuTiming.ReadMetadata(database.CompletionStatuses.OrderBy(status => status.Name, StringComparer.CurrentCultureIgnoreCase), timing)) {
                    var id = item.Id;
                    if (id == Guid.Empty) continue;
                    AddMetadataChoice(completion, item.Name, statusId == id, gameId,
                        () => gameActions.SetCompletionStatus(gameId, id, database.CompletionStatuses.Get(id)));
                }
                timing?.Prepared();
            };
            list.PreviewKeyDown += (s, e) => {
                if (Keyboard.Modifiers == ModifierKeys.None && HandleNavigatorArrow(e.Key)) {
                    e.Handled = true;
                    return;
                }
                if (!(list.SelectedItem is GameRow row)) return;
                if (e.Key == Key.Enter) {
                    StartSelected();
                    e.Handled = true;
                } else if (e.Key == Key.F3 && Keyboard.Modifiers == ModifierKeys.None && gameActions.HasNativeEditor) {
                    e.Handled = true;
                    Safe(() => EditGame(row.Id));
                }
            };
        }
        private void SetContextTarget(GameRow row)
        {
            if (contextTargetRow == row) return;
            if (contextTargetRow != null) contextTargetRow.IsContextTarget = false;
            contextTargetRow = row;
            if (row != null) row.IsContextTarget = true;
        }

        private ICommand NativeGameCommand(string name) => (FindNamed(window, name) as Button)?.Command;

        private static bool CanManageGame(Game game) =>
            !game.IsRunning && !game.IsLaunching && !game.IsInstalling && !game.IsUninstalling;

        private bool CanOpenInstallDirectory(Game game) =>
            game.IsInstalled && !string.IsNullOrWhiteSpace(game.InstallDirectory) &&
            NavigatorGameActions.HasExistingDirectory(api.ExpandGameVariables(game, game.InstallDirectory));

        private bool CanOpenManual(Game game) =>
            !string.IsNullOrWhiteSpace(game.Manual) &&
            NavigatorGameActions.HasExistingManual(api.ExpandGameVariables(game, game.Manual));

        private void PopulateGameLinks(MenuItem menu, Game game, NavigatorMenuTiming timing)
        {
            menu.Items.Clear();
            if (game != null && game.Links != null) {
                var id = game.Id;
                foreach (var link in game.Links) {
                    if (link == null || string.IsNullOrWhiteSpace(link.Name) || string.IsNullOrWhiteSpace(link.Url) ||
                        NavigatorGameActions.WebLink(api.ExpandGameVariables(game, link.Url)) == null) continue;
                    var name = link.Name;
                    var url = link.Url;
                    var item = new MenuItem { Header = name.Replace("_", "__") };
                    item.Click += (s, e) => Safe(() => {
                        var current = api.Database.Games.Get(id);
                        if (current?.Links?.Any(entry => entry != null && entry.Name == name && entry.Url == url) != true) return;
                        var destination = NavigatorGameActions.WebLink(api.ExpandGameVariables(current, url));
                        if (destination != null)
                            Process.Start(new ProcessStartInfo(destination.AbsoluteUri) { UseShellExecute = true });
                    });
                    menu.Items.Add(item);
                }
            }
            menu.Visibility = menu.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (menu.Items.Count > 0) NavigatorMenuIcons.Set(this, menu, "LinksIcon", timing);
        }
        private bool HandleNavigatorArrow(Key key)
        {
            if (view == null || (key != Key.Up && key != Key.Down && key != Key.Left && key != Key.Right) ||
                !(Keyboard.FocusedElement is Visual focus)) return false;
            var focusedRow = RowUnderPointer(focus)?.DataContext as GameRow;
            NavigatorGroupExpander header = null;
            if (focusedRow == null) {
                for (DependencyObject element = focus; element != null && element != list;
                    element = VisualTreeHelper.GetParent(element)) {
                    if (element is NavigatorGroupExpander expander) { header = expander; break; }
                }
                if (header == null && focus != list) return false;
            }
            var selectedRow = list.SelectedItem as GameRow;
            var row = header == null && selectedRow != null ? focusedRow ?? selectedRow : null;
            var group = row?.GroupIdentity ?? (header?.DataContext as CollectionViewGroup)?.Name as NavigatorGroupIdentity;
            var mode = EffectiveGrouping;
            if (key == Key.Left || key == Key.Right) {
                if (mode == 0 || group == null) return false;
                var expander = header ?? FindGroupExpander(list, group);
                if (expander == null) return false;
                var expanded = key == Key.Right;
                if (!expanded && header == null) expander.Focus();
                expander.IsExpanded = expanded;
                return true;
            }
            var next = groupState.NextVisibleOccurrence(mode, view.Cast<GameRow>(), item => item.GroupIdentity,
                row, header == null ? null : group, key == Key.Down);
            if (next == null) return true;
            var reopenPanel = neutralOrganization != null && prefs.SidebarClickAction == 1;
            list.SelectedItem = next;
            if (reopenPanel) OpenGridPanel(next.Id);
            list.ScrollIntoView(next);
            if (list.ItemContainerGenerator.ContainerFromItem(next) is ListBoxItem container) container.Focus();
            else Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                if (list.IsKeyboardFocusWithin && ReferenceEquals(list.SelectedItem, next) &&
                    list.ItemContainerGenerator.ContainerFromItem(next) is ListBoxItem realized) realized.Focus();
            }));
            return true;
        }
        private void AddMetadataChoice(MenuItem parent, string name, bool selected, Guid gameId, Func<bool> change)
        {
            var item = new MenuItem { Header = name.Replace("_", "__"), IsCheckable = true, IsChecked = selected };
            item.Click += (s, e) => Safe(() => ApplyGameMetadataChange(gameId, change));
            parent.Items.Add(item);
        }
        private void ApplyGameMetadataChange(Guid gameId, Func<bool> change)
        {
            var desktopView = library.ActiveDesktopView;
            var wasSelected = library.IsSelected(gameId);
            var priorRow = list.SelectedItem as GameRow;
            var priorGroup = priorRow?.Id == gameId ? priorRow.GroupIdentity : null;
            if (!change() || !wasSelected) return;

            // Native regrouping can clear selection. Wait for the new filtered view before restoring it.
            pendingMetadataSelection?.Abort();
            pendingMetadataSelection = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                pendingMetadataSelection = null;
                if (!active || library.ActiveDesktopView != desktopView) return;
                Safe(() => {
                    var selected = library.SelectedIds();
                    if (Logic.ShouldRestoreSelection(gameId, selected,
                        () => library.FilteredGames.Any(game => game.Id == gameId))) SelectGame(gameId);
                    if (library.IsSelected(gameId)) Refresh(gameId, priorGroup);
                });
            }));
        }
        private void SidebarDown(object sender, MouseButtonEventArgs args)
        {
            sidebarClickTimer.Stop();
            sidebarDownItem = null;
            if (args.ClickCount != 1 || Keyboard.Modifiers != ModifierKeys.None) return;
            var source = args.OriginalSource as DependencyObject;
            var item = RowUnderPointer(source);
            if (item == null || IsInteractiveChild(source, item)) return;
            sidebarDownItem = item;
            sidebarDownPosition = args.GetPosition(list);
        }
        private void SidebarUp(object sender, MouseButtonEventArgs args)
        {
            var item = sidebarDownItem;
            sidebarDownItem = null;
            if (item == null || args.ClickCount != 1 || Keyboard.Modifiers != ModifierKeys.None) return;
            var source = args.OriginalSource as DependencyObject;
            if (RowUnderPointer(source) != item || IsInteractiveChild(source, item)) return;
            var position = args.GetPosition(list);
            if (Math.Abs(position.X - sidebarDownPosition.X) > SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(position.Y - sidebarDownPosition.Y) > SystemParameters.MinimumVerticalDragDistance) return;
            if (!(item.DataContext is GameRow row) ||
                !library.IsSelected(row.Id)) return;
            pendingSidebarId = row.Id;
            sidebarClickTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(200, (int)GetDoubleClickTime()) + 60);
            sidebarClickTimer.Start();
        }
        private void SelectGame(Guid id)
        {
            EndNeutralSelection();
            navigatorSelectionId = id; navigatorSelectionAt = DateTime.UtcNow;
            api.MainView.SelectGame(id);
        }
        private void Navigate(Guid id, int action)
        {
            // Selection is already synchronized. Click actions only open views from Grid.
            if (library.ActiveDesktopView != DesktopView.Grid) return;
            if (action == 0) OpenNativeDetails(id);
            else OpenGridPanel(id);
        }
        private void OpenNativeDetails(Guid id)
        {
            if (!active || library.ActiveDesktopView != DesktopView.Grid ||
                !library.IsSelected(id)) return;
            var switchButton = FindNamed(window, "HeliumCharlo_SwitchDetails") as Button;
            if (switchButton?.Command == null || !switchButton.Command.CanExecute(null)) return;
            if (prefs.PreserveGridScroll) CaptureGridScroll();
            navigatedDetails = true;
            panelRequested = false;
            switchButton.Command.Execute(null);
            RecomputeLayout();
        }
        private void OpenGridPanel(Guid id)
        {
            if (!active || library.ActiveDesktopView != DesktopView.Grid ||
                !library.IsSelected(id)) return;
            var host = FindNamed(window, "HeliumCharlo_Navigator");
            var command = host?.Tag as ICommand;
            var selected = host?.DataContext;
            if (command == null || selected == null || !command.CanExecute(selected)) return;
            // The theme binds this parameter to MainViewModel.SelectedGame, as the grid info button does.
            panelRequested = true;
            panelRequestedAt = DateTime.UtcNow;
            command.Execute(selected);
            RecomputeLayout();
        }
        private bool ReturnToGrid()
        {
            if (!active || library.ActiveDesktopView != DesktopView.Details) return false;
            var switchButton = FindNamed(window, "HeliumCharlo_SwitchGrid") as Button;
            if (switchButton?.Command == null || !switchButton.Command.CanExecute(null)) return false;
            switchButton.Command.Execute(null);
            navigatedDetails = false;
            RecomputeLayout();
            return true;
        }
        private void CaptureGridScroll()
        {
            var grid = FindNamed(window, "PART_ViewGrid") as Control;
            var games = grid?.Template?.FindName("PART_ListGames", grid) as DependencyObject;
            var scroll = FindScroll(games);
            gridIds = scroll == null ? null : library.SortedFilteredIds();
            if (gridIds == null) return;
            gridSort = library.SortOrder;
            gridSortDirection = library.SortDirection;
            gridGrouping = library.Grouping;
            gridOffset = scroll.VerticalOffset;
        }
        private void RestoreGridScroll()
        {
            if (!active || library.ActiveDesktopView != DesktopView.Grid || gridIds == null) return;
            var currentIds = library.SortedFilteredIds();
            if (currentIds == null || !gridIds.SequenceEqual(currentIds) ||
                gridSort != library.SortOrder ||
                gridSortDirection != library.SortDirection ||
                gridGrouping != library.Grouping) { gridIds = null; return; }
            var grid = FindNamed(window, "PART_ViewGrid") as Control;
            var games = grid?.Template?.FindName("PART_ListGames", grid) as DependencyObject;
            FindScroll(games)?.ScrollToVerticalOffset(gridOffset);
            gridIds = null;
        }
        private static ScrollViewer FindScroll(DependencyObject node)
        {
            if (node is ScrollViewer scroll) return scroll;
            if (node == null) return null;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) {
                var found = FindScroll(VisualTreeHelper.GetChild(node, i));
                if (found != null) return found;
            }
            return null;
        }
        private void StartSelected() { if (list.SelectedItem is GameRow row) Safe(() => api.StartGame(row.Id)); }
        private void OnLoaded(object sender, RoutedEventArgs args)
        {
            if (active) return; active = true;
            plugin.SelectionChanged += NativeSelectionChanged;
            plugin.SettingsChanged += SettingsUpdated;
            completionStatusBrushes = CompletionStatusIndicators.CreateBrushes(prefs);
            api.Database.Games.ItemUpdated += GamesUpdated;
            api.Database.Games.ItemCollectionChanged += GamesChanged;
            api.Database.Series.ItemUpdated += MetadataUpdated;
            api.Database.Categories.ItemUpdated += MetadataUpdated;
            api.Database.Platforms.ItemUpdated += MetadataUpdated;
            api.Database.Genres.ItemUpdated += MetadataUpdated;
            api.Database.Tags.ItemUpdated += MetadataUpdated;
            api.Database.Sources.ItemUpdated += MetadataUpdated;
            api.Database.CompletionStatuses.ItemUpdated += MetadataUpdated;
            api.Database.AgeRatings.ItemUpdated += MetadataUpdated;
            api.Database.Regions.ItemUpdated += MetadataUpdated;
            api.Database.Features.ItemUpdated += MetadataUpdated;
            api.Database.Companies.ItemUpdated += MetadataUpdated;
            api.Database.Series.ItemCollectionChanged += MetadataChanged;
            api.Database.Categories.ItemCollectionChanged += MetadataChanged;
            api.Database.Platforms.ItemCollectionChanged += MetadataChanged;
            api.Database.Genres.ItemCollectionChanged += MetadataChanged;
            api.Database.Tags.ItemCollectionChanged += MetadataChanged;
            api.Database.Sources.ItemCollectionChanged += MetadataChanged;
            api.Database.CompletionStatuses.ItemCollectionChanged += MetadataChanged;
            api.Database.AgeRatings.ItemCollectionChanged += MetadataChanged;
            api.Database.Regions.ItemCollectionChanged += MetadataChanged;
            api.Database.Features.ItemCollectionChanged += MetadataChanged;
            api.Database.Companies.ItemCollectionChanged += MetadataChanged;
            lastDesktopView = library.ActiveDesktopView;
            organizationSelection.ObserveOrganization(library.ViewState(NavigatorGrouping));
            InputManager.Current.PreProcessInput += BeforeOrganizationInput;
            window = Window.GetWindow(this);
            if (window != null) {
                window.SizeChanged += WindowSizeChanged;
                window.LocationChanged += WindowLocationChanged;
                window.PreviewKeyDown += WindowPreviewKeyDown;
                window.KeyDown += WindowKeyDown;
                navigationWindowSource = PresentationSource.FromVisual(window) as HwndSource;
                navigationWindowSource?.AddHook(WindowBackMessage);
            }
            RecomputeLayout();
            Interlocked.Exchange(ref dirty, 1); Refresh(); RefreshGlobalFilterUi(); timer.Start();
        }
        private void OnUnloaded(object sender, RoutedEventArgs args)
        {
            sortGroupPopup.IsOpen = false;
            filtersPopup.IsOpen = false;
            if (list.ContextMenu != null) list.ContextMenu.IsOpen = false;
            SetContextTarget(null);
            if (!active) return; active = false; timer.Stop(); searchTimer.Stop(); coverClickTimer.Stop(); sidebarClickTimer.Stop(); sidebarDownItem = null; panelRequested = false; UnbindGridClicks();
            if (navigationWindowSource?.IsDisposed == false)
                navigationWindowSource.RemoveHook(WindowBackMessage);
            navigationWindowSource = null;
            EndNeutralSelection();
            plugin.SelectionChanged -= NativeSelectionChanged;
            InputManager.Current.PreProcessInput -= BeforeOrganizationInput;
            organizationSelection.Cancel();
            pendingOrganizationRestore?.Abort();
            pendingOrganizationRestore = null;
            pendingMetadataSelection?.Abort();
            pendingMetadataSelection = null;
            pendingViewSelection?.Abort();
            pendingViewSelection = null;
            gridIds = null;
            plugin.SettingsChanged -= SettingsUpdated;
            api.Database.Games.ItemUpdated -= GamesUpdated;
            api.Database.Games.ItemCollectionChanged -= GamesChanged;
            api.Database.Series.ItemUpdated -= MetadataUpdated;
            api.Database.Categories.ItemUpdated -= MetadataUpdated;
            api.Database.Platforms.ItemUpdated -= MetadataUpdated;
            api.Database.Genres.ItemUpdated -= MetadataUpdated;
            api.Database.Tags.ItemUpdated -= MetadataUpdated;
            api.Database.Sources.ItemUpdated -= MetadataUpdated;
            api.Database.CompletionStatuses.ItemUpdated -= MetadataUpdated;
            api.Database.AgeRatings.ItemUpdated -= MetadataUpdated;
            api.Database.Regions.ItemUpdated -= MetadataUpdated;
            api.Database.Features.ItemUpdated -= MetadataUpdated;
            api.Database.Companies.ItemUpdated -= MetadataUpdated;
            api.Database.Series.ItemCollectionChanged -= MetadataChanged;
            api.Database.Categories.ItemCollectionChanged -= MetadataChanged;
            api.Database.Platforms.ItemCollectionChanged -= MetadataChanged;
            api.Database.Genres.ItemCollectionChanged -= MetadataChanged;
            api.Database.Tags.ItemCollectionChanged -= MetadataChanged;
            api.Database.Sources.ItemCollectionChanged -= MetadataChanged;
            api.Database.CompletionStatuses.ItemCollectionChanged -= MetadataChanged;
            api.Database.AgeRatings.ItemCollectionChanged -= MetadataChanged;
            api.Database.Regions.ItemCollectionChanged -= MetadataChanged;
            api.Database.Features.ItemCollectionChanged -= MetadataChanged;
            api.Database.Companies.ItemCollectionChanged -= MetadataChanged;
            if (window != null) {
                window.SizeChanged -= WindowSizeChanged;
                window.LocationChanged -= WindowLocationChanged;
                window.PreviewKeyDown -= WindowPreviewKeyDown;
                window.KeyDown -= WindowKeyDown;
            }
            if (reopenButton != null) { reopenButton.Click -= ReopenClicked; reopenButton.Visibility = Visibility.Collapsed; reopenButton = null; }
            window = null;
            navigatedDetails = false;
            RestoreDetails();
            ShowNativeList();
            Save();
        }
        private void SettingsUpdated()
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(SettingsUpdated)); return; }
            if (!active) return;
            var brushes = CompletionStatusIndicators.CreateBrushes(prefs);
            if (brushes.Count != 0 || completionStatusBrushes.Count != 0)
                foreach (var row in rows) row.RefreshCompletionStatusBrush(brushes);
            completionStatusBrushes = brushes;
            prefs.Width = Logic.ClampWidth(prefs.Width);
            ApplySize(); RecomputeLayout();
            PopulateOrganizationChoices();
            filterPanel.InvalidateLayout();
            Safe(RefreshGlobalFilterUi);
            if (groupState.Mode != EffectiveGrouping) {
                groupState.Mode = EffectiveGrouping;
                Interlocked.Exchange(ref dirty, 1);
                Refresh();
            }
        }
        private void MetadataUpdated<T>(object sender, ItemUpdatedEventArgs<T> args) where T : DatabaseObject { filterOptionsDirty = true; Interlocked.Exchange(ref dirty, 1); }
        private void MetadataChanged<T>(object sender, ItemCollectionChangedEventArgs<T> args) where T : DatabaseObject { filterOptionsDirty = true; Interlocked.Exchange(ref dirty, 1); }
        private void GamesUpdated(object sender, ItemUpdatedEventArgs<Game> args)
        {
            lock (updateGate) foreach (var update in args.UpdatedItems) {
                pendingGameIds.Add(update.NewData.Id);
                if (update.OldData.ReleaseYear != update.NewData.ReleaseYear) filterOptionsDirty = true;
            }
        }
        private void GamesChanged(object sender, ItemCollectionChangedEventArgs<Game> args)
        {
            filterOptionsDirty = true;
            Interlocked.Exchange(ref dirty, 1);
        }
        private void NativeSelectionChanged(OnGameSelectedEventArgs args)
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => NativeSelectionChanged(args))); return; }
            if (!active) return;
            Safe(() => {
                var target = library.ActiveDesktopView;
                if (neutralOrganization != null && target != DesktopView.Grid) EndNeutralSelection();
                if (args.NewValue?.Count > 0 && KeepNeutralAfterNativeUpdate()) return;
                bool enteringDetails = lastDesktopView == DesktopView.Grid && target == DesktopView.Details;
                bool returningToGrid = lastDesktopView == DesktopView.Details && target == DesktopView.Grid;
                var previousId = args.OldValue?.Count == 1 ? args.OldValue[0].Id : Guid.Empty;
                var sameGrid = lastDesktopView == DesktopView.Grid && target == DesktopView.Grid;
                if (organizationSelection.ObserveSelection(library.ViewState(NavigatorGrouping), sameGrid,
                    previousId, args.NewValue?.Count > 0) && pendingOrganizationRestore == null) {
                    pendingOrganizationRestore = Dispatcher.BeginInvoke(DispatcherPriority.Loaded,
                        new Action(RestoreOrganizationSelection));
                }
                if ((enteringDetails || returningToGrid) && previousId != Guid.Empty && !(args.NewValue?.Count > 0)) {
                    if (enteringDetails && !navigatedDetails && prefs.PreserveGridScroll) CaptureGridScroll();
                    pendingViewSelection?.Abort();
                    // Playnite clears selection while changing GamesViewType. Apply the previous
                    // selection once the new view has processed its bindings and layout.
                    pendingViewSelection = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                        pendingViewSelection = null;
                        if (!active || library.ActiveDesktopView != target) return;
                        Safe(() => {
                            RecomputeLayout();
                            if (Logic.ShouldRestoreSelection(previousId, library.SelectedIds(),
                                () => library.FilteredGames.Any(game => game.Id == previousId))) {
                                SelectGame(previousId);
                            }
                            SyncSelection(false);
                            if (returningToGrid && prefs.PreserveGridScroll) RestoreGridScroll();
                        });
                    }));
                    return;
                }
                SelectionChanged();
            });
        }
        private void RestoreOrganizationSelection()
        {
            pendingOrganizationRestore = null;
            if (!active) return;
            Safe(() => {
                var id = organizationSelection.Take(library.ActiveDesktopView == DesktopView.Grid,
                    library.SelectedIds(), candidate => library.FilteredGames.Any(game => game.Id == candidate));
                if (id == Guid.Empty) return;
                SelectGame(id);
                Refresh();
                if (prefs.AutomaticallyRevealSelectedGame) RevealSelected(library.SelectedIds());
            });
        }
        private void BeforeOrganizationInput(object sender, PreProcessInputEventArgs args)
        {
            var input = args.StagingItem.Input.RoutedEvent;
            // Navigator popups can have their own HWND, outside the main window hook.
            if (input == Mouse.PreviewMouseUpEvent && args.StagingItem.Input is MouseButtonEventArgs back &&
                back.ChangedButton == MouseButton.XButton1 && window?.IsActive == true) {
                Safe(() => { if (DismissNavigatorPopup()) back.Handled = true; });
                return;
            }
            if (input != Mouse.PreviewMouseDownEvent && input != Keyboard.PreviewKeyDownEvent) return;
            if (filtersPopup.IsOpen && args.StagingItem.Input is MouseButtonEventArgs mouse &&
                mouse.ChangedButton == MouseButton.Left &&
                filtersButton.InputHitTest(mouse.GetPosition(filtersButton)) != null &&
                filtersPopup.Child is UIElement panel && panel.InputHitTest(mouse.GetPosition(panel)) == null) {
                // Consume this press before Popup auto-dismissal can turn it into an opener click.
                args.Cancel();
                filtersPopup.IsOpen = false;
                return;
            }
            // Native toolbar menus also run on this Dispatcher. A new gesture owns the selection.
            organizationSelection.Cancel();
            pendingMetadataSelection?.Abort();
            pendingMetadataSelection = null;
            organizationSelection.ObserveOrganization(library.ViewState(NavigatorGrouping));
        }
        private void SelectionChanged()
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(SelectionChanged)); return; }
            if (active) Safe(() => {
                var selected = library.SelectedIds();
                var fromNavigator = DateTime.UtcNow - navigatorSelectionAt < TimeSpan.FromMilliseconds(750) &&
                    selected.Contains(navigatorSelectionId);
                if (prefs.AutomaticallyRevealSelectedGame && !fromNavigator) RevealSelected(selected);
                else SyncSelection(false);
            });
        }
        public override void GameContextChanged(Game oldContext, Game newContext) { SelectionChanged(); }
        private void Refresh(Guid metadataGameId = default(Guid), NavigatorGroupIdentity priorGroup = null)
        {
            if (!active || IsCollapsed() || Visibility != Visibility.Visible) return;
            Safe(() => {
                var refreshStart = diagnostics.Enabled ? Stopwatch.GetTimestamp() : 0;
                var games = library.FilteredGames.ToList();
                // Filter membership, native sequence, and view state are separate change signals.
                var orderIds = games.Select(g => g.Id).ToArray();
                var orderChanged = NavigatorRefreshDecision.OrderChanged(orderIds, lastOrderIds);
                var changed = Interlocked.Exchange(ref dirty, 0) != 0;
                var membershipChanged = diagnostics.Enabled && orderChanged &&
                    NavigatorRefreshDecision.MembershipChanged(orderIds, lastOrderIds);
                var grouping = EffectiveGrouping;
                var activityGroups = grouping == (int)NavigatorGroupPolicy.RecentHybrid ||
                    grouping == (int)NavigatorGroupPolicy.RecentDetailed;
                var timeSensitive = activityGroups || SortMode == NavigatorSortMode.LastPlayed;
                var now = DateTime.Now;
                var activityChanged = timeSensitive && (now >= nextActivityChange || now < lastRefreshTime);
                lastRefreshTime = now;
                var viewState = library.ViewState(NavigatorGrouping);
                organizationSelection.ObserveOrganization(viewState);
                var viewStateChanged = NavigatorRefreshDecision.ViewStateChanged(viewState, lastViewState);
                changed |= activityChanged;
                if (!changed && !orderChanged && !viewStateChanged)
                    changed = UpdateGameRows(games, grouping, timeSensitive, activityGroups, now);
                else ClearPendingGameUpdates();
                var rebuild = changed || orderChanged || viewStateChanged;
                var diagnosticState = diagnostics.Enabled
                    ? diagnostics.Capture(() => library.DiagnosticViewState(NavigatorGrouping)) : null;
                if (!rebuild) {
                    SyncSelection(false);
                    diagnostics.Record(diagnosticState, changed, membershipChanged, orderChanged,
                        viewStateChanged, false,
                        diagnostics.Enabled ? NavigatorDiagnostics.MillisecondsSince(refreshStart) : 0, 0, 0);
                    return;
                }
                lastOrderIds = orderIds;
                lastViewState = viewState;
                NavigatorGameTitle.Dismiss(list);
                if (list.ContextMenu?.IsOpen == true) list.ContextMenu.IsOpen = false;
                var selectedRow = list.SelectedItem as GameRow;
                var scrollOffset = FindScroll(list)?.VerticalOffset ?? 0;
                var effectiveGrouping = grouping;
                groupState.Mode = effectiveGrouping;
                var projectionStart = diagnostics.Enabled ? Stopwatch.GetTimestamp() : 0;
                nextActivityChange = activityGroups ? NavigatorProjection.NextActivityMonth(now) : DateTime.MaxValue;
                if (timeSensitive)
                    foreach (var game in games) TrackActivityChange(game, now, activityGroups);
                var projected = NavigatorProjection.Build(library.Sources(games, effectiveGrouping), effectiveGrouping,
                    library.ResolveIcon, now, SortMode, prefs.SortDescending);
                var movedSelected = selectedRow != null && library.IsSelected(selectedRow.Id) &&
                    NavigatorRefreshDecision.SelectedGroupMoved(selectedRow.Id, selectedRow.GroupIdentity, projected);
                rows = projected.Select(row => {
                    var model = new GameRow {
                        Id = row.Id, Name = row.Name, Key = row.Key, Group = row.Group, GroupIdentity = row.GroupIdentity, IconPath = row.IconPath, ActivityTicks = row.ActivityTicks, GroupOrder = row.GroupOrder,
                        IsInstalled = row.IsInstalled, Favorite = row.Favorite, SortValue = row.SortValue, SortText = row.SortText
                    };
                    model.ApplyCompletionStatus(row.CompletionStatusId, completionStatusBrushes);
                    return model;
                }).ToList();
                var projectionMs = diagnostics.Enabled ? NavigatorDiagnostics.MillisecondsSince(projectionStart) : 0;
                var viewStart = diagnostics.Enabled ? Stopwatch.GetTimestamp() : 0;
                syncing = true;
                try {
                    view = new ListCollectionView(rows);
                    if (effectiveGrouping != 0) view.GroupDescriptions.Add(new PropertyGroupDescription("GroupIdentity"));
                    list.ItemsSource = view; ApplySearch();
                    if (selectedRow != null) {
                        var occurrence = rows.FirstOrDefault(row => row.Id == selectedRow.Id && Equals(row.GroupIdentity, selectedRow.GroupIdentity) && view.Contains(row));
                        if (occurrence != null && library.IsSelected(occurrence.Id)) list.SelectedItem = occurrence;
                    }
                } finally { syncing = false; }
                SyncSelection(false); status.Text = ""; reportedError = false;
                var generation = ++rebuildGeneration;
                var currentView = view;
                var revealRequest = revealAfterExplicitReorganization;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                    if (!active || generation != rebuildGeneration || !ReferenceEquals(view, currentView)) return;
                    if (revealRequest != null) {
                        if (ReferenceEquals(revealAfterExplicitReorganization, revealRequest))
                            revealAfterExplicitReorganization = null;
                        var selected = library.SelectedIds();
                        selected.IntersectWith(revealRequest);
                        if (selected.Count != 0 && currentView.Cast<GameRow>().Any(row => selected.Contains(row.Id))) {
                            RevealSelected(selected);
                            return;
                        }
                    }
                    if (metadataGameId != Guid.Empty && library.IsSelected(metadataGameId)) {
                        var row = FindRevealRow(new HashSet<Guid> { metadataGameId }, priorGroup);
                        if (row != null && (!Equals(row.GroupIdentity, priorGroup) ||
                            !groupState.IsExpanded(effectiveGrouping, row.GroupIdentity))) {
                            RevealRow(row);
                            return;
                        }
                        if (row != null) SelectNavigatorRow(row);
                    }
                    if (movedSelected) {
                        var selected = library.SelectedIds();
                        if (selected.Contains(selectedRow.Id) && currentView.Cast<GameRow>().Any(row => row.Id == selectedRow.Id)) {
                            RevealSelected(new HashSet<Guid> { selectedRow.Id });
                            return;
                        }
                    }
                    FindScroll(list)?.ScrollToVerticalOffset(scrollOffset);
                }));
                diagnostics.Record(diagnosticState, changed, membershipChanged, orderChanged,
                    viewStateChanged, true,
                    diagnostics.Enabled ? NavigatorDiagnostics.MillisecondsSince(refreshStart) : 0,
                    projectionMs, diagnostics.Enabled ? NavigatorDiagnostics.MillisecondsSince(viewStart) : 0);
            });
        }
        private Guid[] TakePendingGameUpdates()
        {
            lock (updateGate) {
                var ids = pendingGameIds.ToArray();
                pendingGameIds.Clear();
                return ids;
            }
        }
        private void ClearPendingGameUpdates() { TakePendingGameUpdates(); }
        private void TrackActivityChange(Game game, DateTime now, bool activityGroups)
        {
            var next = NavigatorProjection.NextActivityChange(game.LastActivity, now, activityGroups);
            if (next < nextActivityChange) nextActivityChange = next;
        }

        private bool UpdateGameRows(IReadOnlyList<Game> games, int grouping, bool timeSensitive, bool activityGroups, DateTime now)
        {
            var pending = TakePendingGameUpdates();
            if (pending.Length == 0) return false;
            var pendingSet = new HashSet<Guid>(pending);
            var byId = games.Where(game => pendingSet.Contains(game.Id)).ToDictionary(game => game.Id);
            var occurrences = rows.Where(row => pendingSet.Contains(row.Id)).ToLookup(row => row.Id);
            foreach (var id in pending) {
                var existing = occurrences[id].ToList();
                if (existing.Count == 0 || !byId.TryGetValue(id, out var game)) continue;
                if (timeSensitive) TrackActivityChange(game, now, activityGroups);
                var projected = NavigatorProjection.Build(library.Sources(new[] { game }, grouping),
                    grouping, library.ResolveIcon, now, SortMode, prefs.SortDescending);
                var prior = existing.Select(row => new NavigatorProjectedRow {
                    Id = row.Id, Name = row.Name, Key = row.Key, Group = row.Group, GroupIdentity = row.GroupIdentity,
                    IconPath = row.IconPath, IsInstalled = row.IsInstalled, Favorite = row.Favorite,
                    ActivityTicks = row.ActivityTicks, GroupOrder = row.GroupOrder, SortValue = row.SortValue, SortText = row.SortText
                });
                var kind = NavigatorRefreshDecision.ClassifyRows(prior, projected);
                if (kind == NavigatorRowChange.Structural) return true;
                var visual = kind == NavigatorRowChange.Visual;
                var indicatorChanged = false;
                var completionStatusId = projected[0].CompletionStatusId;
                foreach (var row in existing) {
                    indicatorChanged |= row.ApplyCompletionStatus(completionStatusId, completionStatusBrushes);
                    if (!visual) continue;
                    row.IsInstalled = game.IsInstalled;
                    row.Favorite = game.Favorite;
                }
                if (visual || indicatorChanged)
                    diagnostics.VisualUpdate(existing.Count);
            }
            return false;
        }
        private void ApplySearch()
        {
            if (view == null) return;
            NavigatorGameTitle.Dismiss(list);
            var key = NavigatorProjection.SearchKey(search.Text);
            var wasSyncing = syncing;
            syncing = true;
            try { view.Filter = obj => NavigatorProjection.Matches(((GameRow)obj).Key, key); view.Refresh(); }
            finally { syncing = wasSyncing; }
            if (contextTargetRow != null && !view.Contains(contextTargetRow)) list.ContextMenu.IsOpen = false;
            count.Text = NavigatorProjection.DistinctGameCount(view.Cast<GameRow>().Select(r => r.Id)) + " games";
            status.Text = view.IsEmpty ? "No games found. Check the global filters too." : "";
            SyncSelection(false);
        }
        private void ApplyGlobalFilterChange(Func<FilterPresetSettings, FilterPresetSettings> change)
        {
            var current = api.MainView.GetCurrentFilterSettings() ?? new FilterPresetSettings();
            var next = change(current);
            if (NavigatorFilterComposer.Same(current, next)) return;
            organizationSelection.Cancel();
            // A temporary, unsaved preset with null view options changes filters without changing native sort or grouping.
            api.MainView.ApplyFilterPreset(NavigatorFilterComposer.TemporaryPreset(next));
            Interlocked.Exchange(ref dirty, 1);
            RefreshGlobalFilterUi();
            Refresh();
        }
        private static string FriendlySort(string value)
        {
            if (value == "LastActivity") return "Last Played";
            if (value == "PlayCount") return "Most Played";
            return System.Text.RegularExpressions.Regex.Replace(value ?? "Name", "(?<=[a-z])(?=[A-Z])", " ");
        }
        private void PopulateOrganizationChoices()
        {
            updatingSortGroupUi = true;
            try {
                NavigatorOrganizationControls.Choices(groupOptions, prefs.VisibleGroupingModes, true, NavigatorGrouping);
                NavigatorOrganizationControls.Choices(sortOptions, prefs.VisibleSortingModes, false, (int)SortMode);
            } finally { updatingSortGroupUi = false; }
            UpdateSortGroupUi();
        }
        private void UpdateSortGroupUi()
        {
            if (sortSummary == null) return;
            var recent = NavigatorGrouping == 4;
            var mode = SortMode;
            var sort = mode == NavigatorSortMode.FollowingPlaynite ? FriendlySort(library.SortOrder) : NavigatorOrganization.Sort((int)mode).Label;
            var direction = mode == NavigatorSortMode.FollowingPlaynite ? library.SortDirection :
                (prefs.SortDescending ? "Descending" : "Ascending");
            var inherited = mode == NavigatorSortMode.FollowingPlaynite;
            sortSummary.Text = recent && inherited ? "Recent Activity · Newest first" :
                NavigatorOrganization.Group(NavigatorGrouping).Label + " · " + sort + " · " + direction;
            updatingSortGroupUi = true;
            try {
                // Hidden active modes stay represented until another mode is explicitly chosen.
                var group = NavigatorOrganization.Group(NavigatorGrouping);
                if (!groupOptions.IsKeyboardFocusWithin && !groupOptions.Items.Contains(group)) NavigatorOrganizationControls.Choices(groupOptions, prefs.VisibleGroupingModes, true, NavigatorGrouping);
                if (!groupOptions.IsKeyboardFocusWithin) groupOptions.SelectedItem = group;
                if (!sortOptions.IsKeyboardFocusWithin) sortOptions.SelectedItem = NavigatorOrganization.Sort((int)mode);
                orderSection.Visibility = inherited ? Visibility.Collapsed : Visibility.Visible;
                orderAscending.IsChecked = !prefs.SortDescending;
                orderDescending.IsChecked = prefs.SortDescending;
            } finally { updatingSortGroupUi = false; }
        }
        private enum GroupingOrigin { Selector, RecentShortcut }

        private void ChangeGrouping(NavigatorGroupingMode mode, GroupingOrigin origin)
        {
            var id = (int)mode;
            if (updatingSortGroupUi || id == NavigatorGrouping) return;
            if (origin == GroupingOrigin.Selector) {
                RequestRevealAfterExplicitReorganization();
                if (prefs.ApplySortGroupToPlaynite) Safe(() => ApplyNativeOrganization(() => library.ApplyGrouping(id)));
                shortcutGroupingOverride = null;
                prefs.Grouping = id;
            } else {
                shortcutGroupingOverride = Logic.ShortcutGroupingOverride(prefs.Grouping, id);
            }
            if (mode != NavigatorGroupingMode.RecentActivity) previousGrouping = id;
            groupState.Mode = EffectiveGrouping;
            Interlocked.Exchange(ref dirty, 1);
            Refresh();
            UpdateShortcutState();
            UpdateSortGroupUi();
            if (origin == GroupingOrigin.Selector) Save();
        }

        private void SetSortMode(NavigatorSortMode mode)
        {
            if (updatingSortGroupUi) return;
            Safe(() => {
                RequestRevealAfterExplicitReorganization();
                prefs.SortMode = (int)mode;
                if (prefs.ApplySortGroupToPlaynite) ApplyNativeOrganization(() => library.ApplySorting(mode, prefs.SortDescending));
                Interlocked.Exchange(ref dirty, 1); Refresh(); Save();
                UpdateSortGroupUi();
            });
        }
        private void SetSortDirection(bool descending)
        {
            if (updatingSortGroupUi || SortMode == NavigatorSortMode.FollowingPlaynite) return;
            Safe(() => {
                RequestRevealAfterExplicitReorganization();
                prefs.SortDescending = descending;
                if (prefs.ApplySortGroupToPlaynite) ApplyNativeOrganization(() => library.ApplySorting(SortMode, descending));
                Interlocked.Exchange(ref dirty, 1); Refresh(); Save();
                UpdateSortGroupUi();
            });
        }
        private void RequestRevealAfterExplicitReorganization()
        {
            var selected = library.SelectedIds();
            revealAfterExplicitReorganization = selected.Count == 0 ? null : selected;
        }
        private void ApplyNativeOrganization(Action apply)
        {
            organizationSelection.ObserveOrganization(library.ViewState(NavigatorGrouping));
            apply();
        }
        private void SortGroupPopupPreviewKeyDown(object sender, KeyEventArgs args)
        {
            CloseSortGroupOnEscape(args);
        }
        private void WindowPreviewKeyDown(object sender, KeyEventArgs args)
        {
            CloseSortGroupOnEscape(args);
            if (args.Key != Key.F3 || !gameActions.HasNativeEditor ||
                library.ActiveDesktopView != DesktopView.Details || !CanHandleWindowKey(args)) return;
            var selected = library.SelectedIds();
            if (selected.Count != 1) return;
            args.Handled = true;
            Safe(() => EditGame(selected.Single()));
        }
        private void WindowKeyDown(object sender, KeyEventArgs args)
        {
            // Focused controls and Playnite get the first opportunity to handle Escape.
            if (args.Key != Key.Escape || !CanHandleWindowKey(args)) return;
            Safe(() => args.Handled = BackToLibrary());
        }
        private bool BackToLibrary() => Logic.RouteLibraryBack(library.ActiveDesktopView == DesktopView.Details,
            navigatedDetails, ReturnToGrid, ClearGridDetailsSelection);

        private IntPtr WindowBackMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (!active || window?.IsActive != true ||
                !Logic.IsBackReleaseOrCommand(message, wParam.ToInt64(), lParam.ToInt64())) return IntPtr.Zero;
            var consumed = false;
            Safe(() => consumed = DismissMouseBack());
            if (!consumed) return IntPtr.Zero;
            // Handling the release prevents DefWindowProc from issuing BrowseBack for the same press.
            handled = true;
            return new IntPtr(1);
        }

        private bool DismissNavigatorPopup()
        {
            if (list.ContextMenu?.IsOpen == true) { list.ContextMenu.IsOpen = false; return true; }
            if (sortGroupPopup.IsOpen) { DismissSortGroupLevel(); return true; }
            if (filtersPopup.IsOpen) { filtersPopup.IsOpen = false; return true; }
            return false;
        }

        private bool DismissMouseBack()
        {
            if (DismissNavigatorPopup()) return true;
            // Switching views can leave keyboard focus on a detached Grid item until WPF restores it.
            if (Keyboard.FocusedElement is TextBoxBase || Keyboard.FocusedElement is PasswordBox ||
                Keyboard.FocusedElement is MenuItem) return false;
            return CanHandleWindowInput(Mouse.DirectlyOver ?? window) && BackToLibrary();
        }
        private bool ClearGridDetailsSelection()
        {
            if (library.ActiveDesktopView != DesktopView.Grid || IsCollapsed() ||
                detailsBorder?.IsVisible != true || nativeGridList?.IsVisible != true ||
                nativeGridList.SelectedItems.Count == 0) return false;
            var closePanel = (FindNamed(window, "HeliumCharlo_CloseGridDetails") as Button)?.Command;
            if (closePanel?.CanExecute(null) != true) return false;
            PreservePanelAnchor();

            pendingViewSelection?.Abort();
            pendingViewSelection = null;
            pendingOrganizationRestore?.Abort();
            pendingOrganizationRestore = null;
            pendingMetadataSelection?.Abort();
            pendingMetadataSelection = null;
            organizationSelection.Cancel();
            revealAfterExplicitReorganization = null;
            sidebarClickTimer.Stop();
            coverClickTimer.Stop();
            sidebarDownItem = coverDownItem = null;

            // The Grid's native two-way selection binding updates Playnite and its details panel.
            neutralOrganization = library.ViewState(NavigatorGrouping);
            neutralFilters = api.MainView.GetCurrentFilterSettings();
            nativeGridList.UnselectAll();
            panelRequested = false;
            closePanel.Execute(null);
            RecomputeLayout();
            SyncSelection(false);
            return true;
        }
        private bool KeepNeutralAfterNativeUpdate()
        {
            if (neutralOrganization == null) return false;
            if (pendingNeutralSelection != null) return true;
            var organization = library.ViewState(NavigatorGrouping);
            var filters = api.MainView.GetCurrentFilterSettings();
            if (!NavigatorRefreshDecision.NativeOrganizationChanged(organization, neutralOrganization) &&
                organization.PresetId == neutralOrganization.PresetId &&
                NavigatorFilterComposer.Same(filters, neutralFilters)) {
                EndNeutralSelection();
                return false;
            }

            neutralOrganization = organization;
            neutralFilters = filters;
            // A filter preset can select the first game before its native ListBox binding settles.
            pendingNeutralSelection = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                pendingNeutralSelection = null;
                if (!active || neutralOrganization == null || library.ActiveDesktopView != DesktopView.Grid) return;
                nativeGridList?.UnselectAll();
                SyncSelection(false);
            }));
            return true;
        }
        private void EndNeutralSelection()
        {
            neutralOrganization = null;
            neutralFilters = null;
            pendingNeutralSelection?.Abort();
            pendingNeutralSelection = null;
        }
        private bool CanHandleWindowKey(KeyEventArgs args)
        {
            return !args.Handled && !args.IsRepeat && CanHandleWindowInput(Keyboard.FocusedElement ?? args.OriginalSource as IInputElement);
        }
        private bool CanHandleWindowInput(IInputElement focused)
        {
            if (!active || Keyboard.Modifiers != ModifierKeys.None ||
                window?.IsActive != true || filtersPopup.IsOpen || sortGroupPopup.IsOpen ||
                list.ContextMenu?.IsOpen == true || Mouse.Captured != null) return false;

            return focused is Visual visual && PresentationSource.FromVisual(visual) == PresentationSource.FromVisual(window) &&
                !(focused is TextBoxBase || focused is PasswordBox || focused is MenuItem);
        }
        private void EditGame(Guid id)
        {
            var owner = window;
            var focused = Keyboard.FocusedElement;
            gameActions.Edit(id);

            // The native modal can return focus to a control from the view that opened Details.
            if (!active || owner?.IsActive != true || library.ActiveDesktopView != DesktopView.Details) return;
            if (Keyboard.FocusedElement is UIElement current && current.IsVisible && owner.IsKeyboardFocusWithin) return;
            if (focused is UIElement previous && previous.IsVisible && previous.Focus()) return;
            owner.Focus();
        }
        private void CloseSortGroupOnEscape(KeyEventArgs args)
        {
            if (!sortGroupPopup.IsOpen || args.Key != Key.Escape) return;
            DismissSortGroupLevel();
            args.Handled = true;
        }
        private void DismissSortGroupLevel()
        {
            if (groupOptions.IsDropDownOpen || sortOptions.IsDropDownOpen)
                groupOptions.IsDropDownOpen = sortOptions.IsDropDownOpen = false;
            else DismissSortGroup();
        }
        private void DismissSortGroup()
        {
            sortGroupPopup.IsOpen = false;
            sortGroupButton.Focus();
        }
        private void RefreshGlobalFilterUi()
        {
            if (!active || IsCollapsed() || Visibility != Visibility.Visible) return;
            var current = api.MainView.GetCurrentFilterSettings() ?? new FilterPresetSettings();
            readyState.Observe(current);
            var hasFilters = NavigatorFilterComposer.HasActiveFilters(current);
            filterIndicator.Text = hasFilters ? "•" : "";
            filtersButton.ToolTip = hasFilters ? "Library Filters (active)" : "Library Filters";
            readyButton.Foreground = (Brush)root.Resources[readyState.IsActive(current) ? "SteamActiveBrush" : "SteamIconBrush"];
            readyButton.IsEnabled = !readyState.IsActive(current) || readyState.OwnsRestriction;
            readyButton.ToolTip = readyButton.IsEnabled ? "Ready to Play: installed games" :
                "Installed filter is managed by Playnite; edit it in Library Filters";
            if (filtersPopup.IsOpen) {
                filterPanel.Refresh(current, filterOptionsDirty);
                clearAllFilters.IsEnabled = filterPanel.HasManagedSelection;
                filterOptionsDirty = false;
            }
            UpdateShortcutState();
        }
        private void UpdateShortcutState()
        {
            recentButton.Foreground = (Brush)root.Resources[NavigatorGrouping == 4 ? "SteamActiveBrush" : "SteamIconBrush"];
            homeButton.Foreground = (Brush)root.Resources[active && library.ActiveDesktopView == DesktopView.Grid ? "SteamActiveBrush" : "SteamIconBrush"];
        }
        private void RevealSelected(HashSet<Guid> selected)
        {
            if (view == null || IsCollapsed() || Visibility != Visibility.Visible) return;
            var row = FindRevealRow(selected, null);
            if (row != null) RevealRow(row);
        }
        private GameRow FindRevealRow(HashSet<Guid> selected, NavigatorGroupIdentity priorGroup) =>
            groupState.FindRevealOccurrence(EffectiveGrouping,
                view.Cast<GameRow>().Where(item => selected.Contains(item.Id)), item => item.GroupIdentity, priorGroup);

        private void RevealRow(GameRow row)
        {
            var mode = EffectiveGrouping;
            if (mode != 0) {
                groupState.SetExpanded(mode, row.GroupIdentity, true);
                var visibleGroup = FindGroupExpander(list, row.GroupIdentity);
                if (visibleGroup != null) visibleGroup.IsExpanded = true;
            }
            SelectNavigatorRow(row);
            list.ScrollIntoView(row);
            var currentView = view;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                if (!active || !ReferenceEquals(view, currentView) || !view.Contains(row) ||
                    !ReferenceEquals(list.SelectedItem, row) || !library.IsSelected(row.Id)) return;
                if (mode != 0) {
                    var group = FindGroupExpander(list, row.GroupIdentity);
                    if (group != null) group.IsExpanded = true;
                }
                list.ScrollIntoView(row);
            }));
        }
        private void SelectNavigatorRow(GameRow row)
        {
            var wasSyncing = syncing;
            syncing = true;
            try { list.SelectedItem = row; }
            finally { syncing = wasSyncing; }
        }
        private static NavigatorGroupExpander FindGroupExpander(DependencyObject root, NavigatorGroupIdentity name)
        {
            if (root is NavigatorGroupExpander expander &&
                Equals((expander.DataContext as CollectionViewGroup)?.Name, name)) return expander;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) {
                var match = FindGroupExpander(VisualTreeHelper.GetChild(root, i), name);
                if (match != null) return match;
            }
            return null;
        }
        private void SyncSelection(bool scroll)
        {
            if (syncing || view == null) return;
            var selected = library.SelectedIds();
            var current = list.SelectedItem as GameRow;
            if (current != null && selected.Contains(current.Id) && view.Contains(current)) return;
            var row = view.Cast<GameRow>().FirstOrDefault(r => selected.Contains(r.Id));
            syncing = true;
            try { list.SelectedItem = row; if (scroll && row != null) list.ScrollIntoView(row); }
            finally { syncing = false; }
        }
        private void ApplySize()
        {
            if (active && (library.ActiveDesktopView == DesktopView.List ||
                (library.ActiveDesktopView == DesktopView.Details && !navigatedDetails))) {
                sortGroupPopup.IsOpen = false;
                filtersPopup.IsOpen = false;
                Visibility = Visibility.Collapsed;
                Width = 0;
                if (reopenButton != null) reopenButton.Visibility = Visibility.Collapsed;
                return;
            }
            Visibility = Visibility.Visible;
            bool collapsed = IsCollapsed();
            if (collapsed) { sortGroupPopup.IsOpen = false; filtersPopup.IsOpen = false; list.ContextMenu.IsOpen = false; }
            Width = collapsed ? 0 : prefs.Width;
            tools.Visibility = status.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            list.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            grip.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            toggle.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            if (reopenButton != null) reopenButton.Visibility = collapsed ? Visibility.Visible : Visibility.Collapsed;
            homeButton.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            UpdateShortcutState();
        }
        private void ReopenClicked(object sender, RoutedEventArgs args)
        {
            prefs.Collapsed = false;
            ApplySize(); RecomputeLayout(); Save(); Refresh();
        }
        private void BindReopenButton(DependencyObject host)
        {
            var found = FindNamed(host, "HeliumCharlo_Reopen") as Button;
            if (ReferenceEquals(reopenButton, found)) return;
            if (reopenButton != null) { reopenButton.Click -= ReopenClicked; reopenButton.Visibility = Visibility.Collapsed; }
            reopenButton = found;
            if (reopenButton != null) reopenButton.Click += ReopenClicked;
        }
        private bool IsCollapsed() => prefs.Collapsed;
        private void WindowSizeChanged(object sender, SizeChangedEventArgs args)
        {
            RecomputeLayout();
            if (filtersPopup.IsOpen) filterPanel.Position(filtersPopup, window);
        }
        private void WindowLocationChanged(object sender, EventArgs args) => filtersPopup.IsOpen = false;
        [DllImport("user32.dll")]
        private static extern uint GetDoubleClickTime();
        private void BindGridClicks(Control gridView)
        {
            var found = gridView?.Template?.FindName("PART_ListGames", gridView) as ListBox;
            if (ReferenceEquals(nativeGridList, found)) return;
            UnbindGridClicks();
            nativeGridList = found;
            if (nativeGridList == null) return;
            nativeGridList.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(GridCoverDown), true);
            nativeGridList.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler(GridCoverUp), true);
        }
        private void UnbindGridClicks()
        {
            coverClickTimer.Stop();
            coverDownItem = null;
            if (nativeGridList == null) return;
            nativeGridList.RemoveHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(GridCoverDown));
            nativeGridList.RemoveHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler(GridCoverUp));
            nativeGridList = null;
        }
        private static bool IsInteractiveChild(DependencyObject source, DependencyObject item)
        {
            for (var current = source; current != null && current != item; current = VisualTreeHelper.GetParent(current))
                if (current is ButtonBase || current is TextBox) return true;
            return false;
        }
        private void GridCoverDown(object sender, MouseButtonEventArgs args)
        {
            coverClickTimer.Stop();
            coverDownItem = null;
            if (args.ClickCount != 1 ||
                library.ActiveDesktopView != DesktopView.Grid || Keyboard.Modifiers != ModifierKeys.None) return;
            var source = args.OriginalSource as DependencyObject;
            var item = source == null ? null : ItemsControl.ContainerFromElement(nativeGridList, source) as ListBoxItem;
            if (item == null) return;
            EndNeutralSelection();
            if (IsInteractiveChild(source, item)) return;
            coverDownItem = item;
            coverDownPosition = args.GetPosition(nativeGridList);
        }
        private void GridCoverUp(object sender, MouseButtonEventArgs args)
        {
            var item = coverDownItem;
            coverDownItem = null;
            if (item == null || args.ClickCount != 1 ||
                library.ActiveDesktopView != DesktopView.Grid) return;
            var source = args.OriginalSource as DependencyObject;
            if (source == null || ItemsControl.ContainerFromElement(nativeGridList, source) != item) return;
            var position = args.GetPosition(nativeGridList);
            if (Math.Abs(position.X - coverDownPosition.X) > SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(position.Y - coverDownPosition.Y) > SystemParameters.MinimumVerticalDragDistance) return;
            var selected = library.SelectedGames;
            if (selected == null || selected.Count() != 1) return;
            pendingCoverId = selected.First().Id;
            coverClickTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(200, (int)GetDoubleClickTime()) + 60);
            coverClickTimer.Start();
        }
        private static FrameworkElement FindNamed(DependencyObject node, string name)
        {
            if (node == null) return null;
            if (node is FrameworkElement element && element.Name == name) return element;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) {
                var found = FindNamed(VisualTreeHelper.GetChild(node, i), name);
                if (found != null) return found;
            }
            return null;
        }
        private void RestoreDetails()
        {
            if (observedOverview != null) observedOverview.IsVisibleChanged -= PanelVisibilityChanged;
            observedOverview = null;
            pendingPanelAnchor?.Abort();
            pendingPanelAnchor = null;
            if (detailsBorder != null) {
                detailsBorder.ClearValue(VisibilityProperty);
                if (detailsVisibilityBinding != null) BindingOperations.SetBinding(detailsBorder, VisibilityProperty, detailsVisibilityBinding);
            }
            detailsBorder = null;
            detailsVisibilityBinding = null;
        }
        private void PanelVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
        {
            if (!(bool)args.NewValue) PreservePanelAnchor();
        }
        private void PreservePanelAnchor()
        {
            if (!active || !prefs.PreserveGridScroll || library.ActiveDesktopView != DesktopView.Grid ||
                pendingPanelAnchor != null) return;
            var games = nativeGridList;
            var anchor = NavigatorGridAnchor.Capture(games);
            if (anchor == null) return;
            pendingPanelAnchor = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => {
                pendingPanelAnchor = null;
                if (active && library.ActiveDesktopView == DesktopView.Grid && ReferenceEquals(games, nativeGridList))
                    anchor.Restore(games);
            }));
        }
        private void ShowNativeList()
        {
            if (nativeDetailsList != null) nativeDetailsList.ClearValue(VisibilityProperty);
            nativeDetailsList = null;
        }
        private void RecomputeLayout()
        {
            if (!active) return;
            if (lastDesktopView != library.ActiveDesktopView) {
                if (library.ActiveDesktopView != DesktopView.Grid) EndNeutralSelection();
                organizationSelection.Cancel();
                sidebarClickTimer.Stop();
                coverClickTimer.Stop();
                sidebarDownItem = null;
                if (lastDesktopView == DesktopView.Details)
                    navigatedDetails = false;
                if (library.ActiveDesktopView == DesktopView.List) gridIds = null;
                lastDesktopView = library.ActiveDesktopView;
            }
            var host = window ?? Window.GetWindow(this);
            if (host == null) return;
            BindReopenButton(host);
            ApplySize();
            if (navigatedDetails && library.ActiveDesktopView == DesktopView.Details) {
                nativeDetailsList = FindNamed(host, "HeliumCharlo_NativeDetailsList");
                if (nativeDetailsList != null) nativeDetailsList.Visibility = Visibility.Collapsed;
            } else ShowNativeList();
            var gridView = FindNamed(host, "PART_ViewGrid") as Control;
            BindGridClicks(gridView);
            // Do not alter the converter's XAML or the overview itself. Its host border owns the space.
            if (gridView == null || library.ActiveDesktopView != DesktopView.Grid) { RestoreDetails(); return; }
            var overview = gridView.Template?.FindName("PART_ControlGameView", gridView) as FrameworkElement;
            var border = overview == null ? null : VisualTreeHelper.GetParent(overview) as FrameworkElement;
            if (border == null) return;
            if (!ReferenceEquals(detailsBorder, border)) { RestoreDetails(); detailsBorder = border; detailsVisibilityBinding = BindingOperations.GetBindingBase(border, VisibilityProperty); }
            if (!ReferenceEquals(observedOverview, overview)) {
                if (observedOverview != null) observedOverview.IsVisibleChanged -= PanelVisibilityChanged;
                observedOverview = overview;
                overview.IsVisibleChanged += PanelVisibilityChanged;
            }
            compact = Logic.Compact(prefs.LayoutMode, compact, gridView.ActualWidth);
            if (panelRequested && overview.Visibility == Visibility.Collapsed &&
                DateTime.UtcNow - panelRequestedAt > TimeSpan.FromSeconds(2)) panelRequested = false;
            if (compact && !panelRequested) border.Visibility = Visibility.Collapsed;
            else {
                border.ClearValue(VisibilityProperty);
                if (detailsVisibilityBinding != null) BindingOperations.SetBinding(border, VisibilityProperty, detailsVisibilityBinding);
            }
        }
        private void Save() => plugin.SaveSettings();
        private void Safe(Action action)
        {
            try { action(); }
            catch (Exception e) {
                Interlocked.Exchange(ref dirty, 1);
                status.Text = "Could not refresh the game list. Check playnite.log (Helium Charlo).";
                if (!reportedError) LogManager.GetLogger().Error(e, "Helium Charlo: navigator error.");
                reportedError = true;
            }
        }
    }
}
