using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using Fh6ButtonIconsFix.Core;
using Fh6ButtonIconsFix.Core.Builder;
using Fh6ButtonIconsFix.Core.Catalog;
using Fh6ButtonIconsFix.Core.Install;
using Fh6ButtonIconsFix.Core.Profiles;
using Fh6ButtonIconsFix.Core.Symbols;
using Microsoft.Win32;

namespace Fh6ButtonIconsFix.App;

/// <summary>The launcher window: a thin front end over Core. Every game-file operation runs on a background thread.</summary>
public partial class MainWindow : Window
{
    private const int StripCount = 8;

    // Window width from which the wheel card moves to a second column, as in the prototype.
    private const double WideLayoutWidth = 900;

    private const string MappedGroup = "Mapped";
    private const string ConnectedGroup = "Connected";

    /// <summary>
    /// One line of the wheel list: one mapping of a wheel, a connected wheel without a mapping, or a profile that
    /// failed to load. A mapping line has its <paramref name="Profile"/>; a connected wheel without a mapping has an
    /// entry with no mappings; one the catalog does not know has no model and is keyed by <paramref name="DeviceId"/>,
    /// so it stays selected across refreshes. <paramref name="Tag"/> is the secondary text at the right of the line
    /// (the mapping's credit, or "Not mapped yet").
    /// </summary>
    private sealed record WheelItem(string Group, string Display, CatalogEntry? Entry, ProfileLoadResult? Invalid, string Tag = "", string? DeviceId = null, WheelProfile? Profile = null);

    private sealed record PreviewItem(BitmapImage Image, string Caption);

    private readonly AppStore _store;
    private readonly Installer _installer;
    private readonly ConnectedWheels _wheels;
    private InstallStatus? _status;
    private string? _error;
    private string _progress = "";
    private bool _busy;
    private int _statusRequest;
    private bool _noWheels;
    private int _iconCount;
    private bool _showAllIcons;
    private bool _wideLayout;
    private WheelCatalog _catalog = WheelCatalog.Empty;
    private IReadOnlyList<string> _catalogErrors = [];
    private IReadOnlyList<WheelProfile> _profiles = [];
    private IReadOnlyList<WheelDevice> _devices = [];
    private int _programmaticChange;
    private bool _userPicked;
    private IReadOnlyList<ProfileLoadResult> _loadResults = [];
    private BuilderView? _builderView;

    /// <summary>True while the builder is shown in place of the status and game cards.</summary>
    private bool IsMapping => _builderView is not null;

    public MainWindow()
    {
        InitializeComponent();
        DarkTitleBar.Apply(this);

        _store = App.Store;
        _installer = new Installer(_store, new GameProcess());

        var version = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        var plus = version.IndexOf('+');
        VersionText.Text = "Version " + (plus >= 0 ? version[..plus] : version);
        BackupPath.Text = _store.RootFolder;

        _wheels = new ConnectedWheels(Dispatcher);
        _devices = _wheels.List();
        _wheels.Changed += OnWheelsChanged;
        Closed += (_, _) => _wheels.Dispose();

        LoadProfiles();
        LogWheels("at start");
        ApplyAutoSelection();
        UpdateUi();
        Loaded += async (_, _) => await DetectInstallsAsync();
    }

    private GameInstall? SelectedInstall => InstallBox.SelectedItem as GameInstall;

    private WheelItem? SelectedWheel => ProfileBox.SelectedItem as WheelItem;

    /// <summary>The mapping that is previewed and installed: the selected line's profile; null for an unmapped or invalid line.</summary>
    private WheelProfile? ActiveProfile => SelectedWheel?.Profile;

    // ---- Game folder ----

    private async Task DetectInstallsAsync()
    {
        SetBusy(true, "Looking for Forza Horizon 6");
        var installs = new List<GameInstall>();
        try
        {
            var (detected, last) = await Task.Run(() =>
            {
                string? lastFolder = null;
                try
                {
                    lastFolder = _store.LastGameFolder;
                }
                catch (InstallException)
                {
                    // A damaged state file is reported when the status is computed.
                }

                var list = GameLocator.Detect().ToList();
                var lastInstall = lastFolder is null ? null : GameLocator.FromFolder(lastFolder, GameStore.Manual);
                return (list, lastInstall);
            });
            installs.AddRange(detected);
            foreach (var found in detected)
                AppLog.Info("games", $"Detected install: {found.Store}, {found.ContentPath}, version {found.Version}");
            AppLog.Info("games", $"Last used folder: {last?.ContentPath ?? "none"}; {detected.Count} install(s) detected");
            if (last is not null && !installs.Any(i => SamePath(i.ContentPath, last.ContentPath)))
                installs.Add(last);

            InstallBox.ItemsSource = installs;
            InstallBox.SelectedItem = last is null
                ? installs.FirstOrDefault()
                : installs.First(i => SamePath(i.ContentPath, last.ContentPath));
        }
        catch (Exception ex)
        {
            AppLog.Error("games", "Detecting the installs failed", ex);
            ShowError(ex);
        }
        finally
        {
            SetBusy(false);
        }

        await RefreshStatusAsync();
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Pick the Forza Horizon 6 Content folder" };
        if (dialog.ShowDialog(this) != true)
        {
            AppLog.Info("games", "Browse cancelled");
            return;
        }

        var install = GameLocator.FromFolder(dialog.FolderName, GameStore.Manual);
        AppLog.Info("games", $"Browse picked {dialog.FolderName}: {(install is null ? "not a game folder" : $"version {install.Version}")}");
        if (install is null)
        {
            DialogWindow.Notice(this, "Not a Forza Horizon 6 folder", "Pick the game's Content folder.");
            return;
        }

        var installs = (InstallBox.ItemsSource as IEnumerable<GameInstall>)?.ToList() ?? [];
        var existing = installs.FirstOrDefault(i => SamePath(i.ContentPath, install.ContentPath));
        if (existing is null)
        {
            installs.Add(install);
            InstallBox.ItemsSource = installs;
            existing = install;
        }

        InstallBox.SelectedItem = existing;
    }

    private async void OnInstallChanged(object sender, SelectionChangedEventArgs e)
    {
        AppLog.Info("games", $"Selected install: {(SelectedInstall is { } sel ? $"{sel.Store}, {sel.ContentPath}, version {sel.Version}" : "none")}");
        await RefreshStatusAsync();
    }

    // ---- Wheels and profiles ----

    private void LoadProfiles(string? selectProfileId = null)
    {
        var catalogResult = WheelCatalog.Load(Path.Combine(AppContext.BaseDirectory, WheelCatalog.FileName));
        _catalog = catalogResult.Catalog ?? WheelCatalog.Empty;
        _catalogErrors = catalogResult.Errors;
        AppLog.Info("symbols", $"Symbols folder: {Path.Combine(AppContext.BaseDirectory, SymbolSet.FolderName)} (exists: {Directory.Exists(Path.Combine(AppContext.BaseDirectory, SymbolSet.FolderName))}), {SymbolSet.All.Count} symbols known");

        var results = ProfileLoader.LoadAll(
            Path.Combine(AppContext.BaseDirectory, "profiles"),
            Path.Combine(_store.RootFolder, "profiles"),
            new SymbolSet(Path.Combine(AppContext.BaseDirectory, SymbolSet.FolderName)));
        _loadResults = results;
        _profiles = results.Where(r => r.Profile is not null).Select(r => r.Profile!).ToList();
        RefreshWheelList(selectProfileId);
    }

    // Rebuilds the list from what is loaded and what is connected, then keeps the player's choice when it still
    // exists. Without a choice of the player, the automatic selection runs again.
    private void RefreshWheelList(string? selectProfileId = null)
    {
        var previous = SelectedWheel;

        // Order: every connected device (one line per catalog model, one per unknown device), the other mapped
        // wheels, then the invalid profiles, which stay visible so their errors can be read.
        var view = _catalog.Group(_profiles);
        var items = new List<WheelItem>();
        var shown = new HashSet<CatalogEntry>();
        foreach (var device in _devices.Where(d => ConnectedModel(d) is null))
            items.Add(new WheelItem(ConnectedGroup, device.Name, new CatalogEntry(device.Name, null, []), null, "Not mapped yet", device.Id));
        foreach (var model in _devices.Select(ConnectedModel).OfType<CatalogModel>().Distinct())
        {
            var mapped = view.Mapped.FirstOrDefault(e => e.Model == model);
            if (mapped is not null)
            {
                shown.Add(mapped);
                items.AddRange(MappingItems(ConnectedGroup, mapped));
            }
            else
            {
                items.Add(new WheelItem(ConnectedGroup, model.DisplayName, new CatalogEntry(model.DisplayName, model, []), null, Tag: "Not mapped yet"));
            }
        }

        foreach (var entry in view.Mapped.Where(e => !shown.Contains(e)))
            items.AddRange(MappingItems(MappedGroup, entry));
        items.AddRange(_loadResults.Where(r => !r.IsValid).Select(r => new WheelItem(MappedGroup, r.FolderName + " (invalid)", null, r)));
        _noWheels = !items.Any(i => i.Profile is not null || i.Invalid is not null); // unmapped connected devices do not count

        var collection = new ListCollectionView(items);
        collection.GroupDescriptions.Add(new PropertyGroupDescription(nameof(WheelItem.Group)));
        Programmatic(() =>
        {
            ProfileBox.ItemsSource = collection;
            ProfileBox.SelectedItem = null;
        });

        if (selectProfileId is not null && SelectProfile(selectProfileId))
            return;
        if (_userPicked && previous is not null && items.FirstOrDefault(i => SameWheel(i, previous)) is { } same)
        {
            Select(same);
            return;
        }

        AutoSelect();
    }

    // One line per mapping of the entry, in the entry's order (official first), tagged with its credit.
    private static IEnumerable<WheelItem> MappingItems(string group, CatalogEntry entry) =>
        entry.Mappings.Select(m => new WheelItem(group, entry.DisplayName, entry, null, ItemTag(m), Profile: m));

    private static string ItemTag(WheelProfile p)
    {
        var parts = new List<string>();
        if (Credit(p) is { Length: > 0 } credit)
            parts.Add("by " + credit);
        if (p.Source == ProfileSource.Local)
            parts.Add("made on this PC");
        return string.Join(" · ", parts);
    }

    // The same line of the list across rebuilds: items are new objects each time.
    private static bool SameWheel(WheelItem a, WheelItem b) =>
        a.Profile is not null ? b.Profile?.Id == a.Profile.Id
        : a.DeviceId is not null ? b.DeviceId == a.DeviceId
        : a.Invalid is not null ? b.Invalid?.FolderName == a.Invalid.FolderName
        : a.Entry is not null && b.Entry is not null && (a.Entry.Model is not null ? a.Entry.Model == b.Entry.Model : a.Entry.DisplayName == b.Entry.DisplayName);

    /// <summary>Runs a selection change that did not come from the player, so it does not count as their choice.</summary>
    private void Programmatic(Action change)
    {
        _programmaticChange++;
        try
        {
            change();
        }
        finally
        {
            _programmaticChange--;
        }
    }

    private static string DescribeItem(WheelItem? item) =>
        item is null ? "none"
        : item.Profile is { } p ? $"{item.Display}, profile '{p.Id}' ({p.Source})"
        : item.Invalid is { } bad ? $"invalid profile {bad.FolderName}"
        : $"{item.Display}, not mapped";

    private void Select(WheelItem? item)
    {
        AppLog.Info("wheels", $"Wheel selected automatically: {DescribeItem(item)}");
        Programmatic(() => ProfileBox.SelectedItem = item);
        RefreshPreview();
        UpdateUi();
    }

    // ItemsSource is a grouped ListCollectionView, which is not an IEnumerable<WheelItem>.
    private IEnumerable<WheelItem> WheelItems => ProfileBox.ItemsSource?.OfType<WheelItem>() ?? [];

    /// <summary>Selects the line of this profile. Returns false when no line has it.</summary>
    private bool SelectProfile(string profileId)
    {
        var item = WheelItems.FirstOrDefault(i => i.Profile?.Id == profileId);
        if (item is null)
            return false;
        Select(item);
        return true;
    }

    private static string Credit(WheelProfile p) =>
        p.Authors.Count == 0 ? "" : string.Join(", ", p.Authors.Select(a => "@" + a));

    private void OnProfileChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_programmaticChange > 0)
            return;
        _userPicked = true;
        AppLog.Info("wheels", $"Wheel selected by the user: {DescribeItem(SelectedWheel)}");
        RefreshPreview();
        UpdateUi();
    }

    private void RefreshPreview()
    {
        var items = ActiveProfile?.Buttons
            .Select(b => new PreviewItem(LoadIcon(b.IconPath), $"{b.Number}  {b.Label}"))
            .ToList() ?? [];
        PreviewAll.ItemsSource = items;
        PreviewStrip.ItemsSource = items.Take(StripCount).ToList();
        _iconCount = items.Count;
        _showAllIcons = false;
    }

    private static BitmapImage LoadIcon(string path)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        // A profile's own picture can be replaced under the same path, so the image cache is skipped.
        image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        image.UriSource = new Uri(path);
        image.DecodePixelWidth = 128; // the sources are large; the preview is drawn at 48 px
        image.EndInit();
        image.Freeze();
        return image;
    }

    // ---- Connected wheels ----

    private void OnWheelsChanged(object? sender, EventArgs e)
    {
        _devices = _wheels.List();
        LogWheels("changed");
        // The list is locked while mapping; it is rebuilt when mapping ends.
        if (!IsMapping)
            RefreshWheelList();
        UpdateUi();
    }

    private void LogWheels(string when)
    {
        AppLog.Info("wheels", $"Connected wheels ({when}): {_devices.Count}");
        foreach (var d in _devices)
            AppLog.Info("wheels", $"  {d.Name}, VID {d.Vid:X4} PID {d.Pid:X4}, {d.Controller.ButtonCount} buttons, catalog model: {ConnectedModel(d)?.DisplayName ?? "none"}");
    }

    private CatalogModel? ConnectedModel(WheelDevice device) => _catalog.FindByUsb(device.Vid, device.Pid);

    /// <summary>Suggests a wheel until the player picks one. The player's own choice is never changed.</summary>
    private void ApplyAutoSelection()
    {
        if (!_userPicked)
            AutoSelect();
    }

    // The installed profile first, then the first line of the Connected group (known or not, mapped or not), else nothing.
    private void AutoSelect()
    {
        if (_status is { Kind: InstallStatusKind.Patched, ProfileId: { } installed } && SelectProfile(installed))
            return;

        if (WheelItems.FirstOrDefault(i => i.Group == ConnectedGroup) is { } item)
        {
            if (SelectedWheel is null || !SameWheel(SelectedWheel, item))
                Select(item);
            return;
        }

        Select(null);
    }

    // ---- Profile builder (mapping mode) ----

    private void OnCreateProfile(object sender, RoutedEventArgs e) => EnterMapping();

    // The builder replaces the status, game, wheel and create-profile cards. It always maps a connected wheel,
    // whatever is selected in the list; the selected wheel only decides which device is preselected.
    private void EnterMapping()
    {
        if (IsMapping)
            return;

        AppLog.Info("builder", "Create profile clicked; entering mapping mode");
        var installed = SelectedInstall?.Version;
        var version = installed is null or GameLocator.UnknownVersion ? null : installed;
        var builder = new ProfileBuilder(_catalog, _profiles.Select(p => p.Id), version);

        var selected = SelectedWheel;
        var preferredId = selected?.DeviceId
            ?? (selected?.Entry?.Model is { } selectedModel ? _devices.FirstOrDefault(d => ConnectedModel(d) == selectedModel)?.Id : null);

        var symbols = new SymbolSet(Path.Combine(AppContext.BaseDirectory, SymbolSet.FolderName));
        var view = new BuilderView(builder, _wheels, symbols, Path.Combine(_store.RootFolder, "profiles"), version, ConnectedModel, preferredId);
        view.Left += OnBuilderLeft;
        _builderView = view;
        Grid.SetRow(view, 1);
        Layout.Children.Add(view);

        CardsScroll.Visibility = Visibility.Collapsed;
        ApplyLayout();
        UpdateUi();
    }

    private void OnBuilderLeft(object? sender, EventArgs e) => LeaveMapping();

    private void LeaveMapping()
    {
        if (_builderView is not { } view)
            return;

        AppLog.Info("builder", $"Leaving mapping mode (saved profile: {view.SavedId ?? "none"})");
        view.Left -= OnBuilderLeft;
        view.Stop();
        Layout.Children.Remove(view);
        _builderView = null;

        CardsScroll.Visibility = Visibility.Visible;
        ApplyLayout();

        if (view.SavedId is { } savedId)
        {
            _userPicked = true;
            LoadProfiles(savedId);
        }
        else
        {
            RefreshWheelList(); // wheels may have been plugged in or out meanwhile
        }

        UpdateUi();
    }

    // Closing the window while mapping asks the same question as Cancel.
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_builderView is { } view && !view.ConfirmLeave())
        {
            AppLog.Info("app", "Closing the window cancelled while mapping");
            e.Cancel = true;
        }
        base.OnClosing(e);
    }

    // Yes and No both open the installed mapping's issue, where the vote is a reaction.
    private void OnVote(object sender, RoutedEventArgs e)
    {
        if (_profiles.FirstOrDefault(p => p.Id == _status?.ProfileId)?.Issue is { } issue)
        {
            AppLog.Info("ui", $"Vote clicked; opening {issue}");
            OpenLink(issue);
        }
    }

    // ---- Status ----

    private async Task RefreshStatusAsync()
    {
        var install = SelectedInstall;
        var request = ++_statusRequest;
        _status = null;
        _error = null;
        UpdateUi();
        if (install is null)
            return;

        InstallStatus? status = null;
        string? error = null;
        try
        {
            status = await Task.Run(() => _installer.GetStatus(install));
        }
        catch (Exception ex)
        {
            AppLog.Error("status", "The status check failed", ex);
            error = ex is InstallException ? ex.Message : $"Unexpected error: {ex.Message}";
        }

        if (request != _statusRequest)
            return; // a newer selection superseded this check

        AppLog.Info("status", $"Status for the selected install: {(status is null ? $"error: {error}" : $"{status.Kind}")}");

        _status = status;
        _error = error;
        ApplyAutoSelection();
        UpdateUi();
    }

    // ---- Operations ----

    private void OnPrimary(object sender, RoutedEventArgs e) => RunAction((PrimaryButton.Tag as StatusAction)?.Kind);

    private void OnSecondary(object sender, RoutedEventArgs e) => RunAction((SecondaryButton.Tag as StatusAction)?.Kind);

    private async void RunAction(ActionKind? kind)
    {
        AppLog.Info("ui", $"Action clicked: {kind?.ToString() ?? "none"}");
        switch (kind)
        {
            case ActionKind.Browse:
                OnBrowse(this, new RoutedEventArgs());
                break;
            case ActionKind.Install:
                await ApplyAsync();
                break;
            case ActionKind.Restore:
                await RestoreAsync();
                break;
            case ActionKind.Adopt:
                await AdoptAsync();
                break;
            case ActionKind.Retry:
                await RefreshStatusAsync();
                break;
            case ActionKind.CreateProfile:
                EnterMapping();
                break;
        }
    }

    private async Task ApplyAsync()
    {
        var install = SelectedInstall;
        var profile = ActiveProfile;
        if (install is null || profile is null || !ConfirmFaq())
        {
            AppLog.Info("install", "Install not started (nothing selected or the FAQ was not confirmed)");
            return;
        }

        await RunOperationAsync("Install", progress =>
        {
            var result = _installer.Apply(install, profile, progress);
            return result.SkippedLanguages.Count == 0
                ? null
                : "The Settings list was not patched for these languages:" + Environment.NewLine
                    + string.Join(", ", result.SkippedLanguages);
        });
    }

    private async Task RestoreAsync()
    {
        var install = SelectedInstall;
        if (install is null)
            return;

        await RunOperationAsync("Restore", progress =>
        {
            _installer.Restore(install, progress);
            return null;
        });
    }

    private async Task AdoptAsync()
    {
        var install = SelectedInstall;
        if (install is null || !ConfirmFaq())
            return;

        if (!DialogWindow.Confirm(this, "Use the current files as originals?",
                "Do this only after a game update or a file verification in the Xbox app or Steam. The current files will be backed up first.",
                "Use current files"))
            return;

        await RunOperationAsync("Adopt", progress =>
        {
            _installer.Adopt(install, progress);
            return null;
        });
    }

    /// <summary>The first time the player changes game files, asks them to confirm the Forza FAQ warning; remembers the answer.</summary>
    private bool ConfirmFaq()
    {
        try
        {
            if (_store.FaqAcknowledgedOn is not null)
                return true;
            if (!DialogWindow.ConfirmFaq(this))
                return false;
            AppLog.Info("ui", "FAQ warning acknowledged");
            _store.FaqAcknowledgedOn = DateOnly.FromDateTime(DateTime.Now);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("ui", "The FAQ acknowledgement failed", ex);
            ShowError(ex);
            return false;
        }
    }

    /// <summary>Runs a Core operation off the UI thread. The operation may return a notice to show afterwards.</summary>
    private async Task RunOperationAsync(string name, Func<IProgress<string>, string?> operation)
    {
        AppLog.Info("ui", $"{name} started");
        var progress = new Progress<string>(message =>
        {
            AppLog.Info("ui", $"{name} progress: {message}");
            _progress = message;
            UpdateUi();
        });
        SetBusy(true);
        string? notice = null;
        try
        {
            notice = await Task.Run(() => operation(progress));
            AppLog.Info("ui", $"{name} finished{(notice is null ? "" : " with a note: " + notice.Replace(Environment.NewLine, " "))}");
        }
        catch (Exception ex)
        {
            AppLog.Error("ui", $"{name} failed", ex);
            ShowError(ex);
        }
        finally
        {
            SetBusy(false);
        }

        if (notice is not null)
            DialogWindow.Notice(this, "Installed with a note", notice);
        await RefreshStatusAsync();
    }

    private void ShowError(Exception ex)
    {
        var text = ex switch
        {
            InstallException { AccessDenied: true } => ex.Message + " Try running fh6-button-icons-fix as administrator.",
            InstallException => ex.Message,
            _ => $"Unexpected error: {ex.Message}",
        };
        DialogWindow.Notice(this, "Something went wrong", text);
    }

    // ---- UI state ----

    private void SetBusy(bool busy, string progress = "")
    {
        _busy = busy;
        _progress = progress;
        UpdateUi();
    }

    /// <summary>Redraws everything that depends on the current state: status card, wheel card and buttons.</summary>
    private void UpdateUi()
    {
        var wheel = SelectedWheel;
        var profile = ActiveProfile;
        var installedHasIssue = _profiles.FirstOrDefault(p => p.Id == _status?.ProfileId)?.Issue is not null;
        var presentation = StatusPresentation.From(new StatusPresentation.Input(
            SelectedInstall is not null, _busy, _progress, _error, _status,
            profile?.Id, profile?.Model, profile is not null,
            wheel is null, wheel?.Entry is { Mappings.Count: 0 } unmapped ? unmapped.Model?.Model ?? unmapped.DisplayName : null, installedHasIssue));

        StatusTitle.Text = presentation.Title;
        StatusBody.Text = presentation.Body;
        StatusBody.Visibility = presentation.Body.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        StatusDot.Fill = StatusStripe.Background = (Brush)FindResource(presentation.Tone switch
        {
            StatusTone.Installed => "SuccessBrush",
            StatusTone.Warning => "WarningBrush",
            StatusTone.Error => "ErrorBrush",
            StatusTone.Busy => "TextSecondaryBrush",
            _ => "AccentBrush",
        });
        VotePanel.Visibility = presentation.ShowVote ? Visibility.Visible : Visibility.Collapsed;
        Busy.Visibility = presentation.Tone == StatusTone.Busy ? Visibility.Visible : Visibility.Collapsed;
        ShowAction(PrimaryButton, presentation.Primary);
        ShowAction(SecondaryButton, presentation.Secondary);
        LayoutActions();

        var install = SelectedInstall;
        InstallBox.IsEnabled = install is not null && !_busy;
        ProfileBox.IsEnabled = CreateProfileButton.IsEnabled = !_busy && !IsMapping;
        ProfilePlaceholder.Visibility = wheel is null ? Visibility.Visible : Visibility.Collapsed;
        BrowseButton.IsEnabled = !_busy;
        NoGameText.Visibility = install is null && !_busy ? Visibility.Visible : Visibility.Collapsed;
        var brush = (Brush)FindResource(install is null ? "WarningBrush" : "TextBrush");
        InstallStore.Foreground = InstallVersion.Foreground = brush;
        InstallStore.Text = install is null ? "—" : install.Store switch
        {
            GameStore.Xbox => "Xbox app",
            GameStore.Steam => "Steam (untested)",
            _ => "Folder picked by hand",
        };
        InstallVersion.Text = install?.Version ?? "—";
        OpenBackupButton.IsEnabled = Directory.Exists(_store.RootFolder);

        var errorLines = new List<string>(_catalogErrors);
        if (_noWheels)
            errorLines.Add("No wheel profiles found next to the app.");
        if (wheel?.Invalid is { } invalid)
            errorLines.AddRange(invalid.Errors);
        var errors = string.Join(Environment.NewLine, errorLines);
        ProfileErrors.Text = errors;
        ProfileErrors.Visibility = errors.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        UpdateMappingRow(wheel);

        // The wide layout has room for every icon, so it always shows the full grid.
        var showAll = _wideLayout || _showAllIcons;
        var previewing = !IsMapping; // the preview is hidden while mapping
        SeeAllButton.Visibility = previewing && !_wideLayout && _iconCount > StripCount ? Visibility.Visible : Visibility.Collapsed;
        SeeAllButton.Content = _showAllIcons ? "Show fewer" : $"See all {_iconCount}";
        PreviewStrip.Visibility = !previewing || showAll ? Visibility.Collapsed : Visibility.Visible;
        PreviewAllScroll.Visibility = previewing && showAll ? Visibility.Visible : Visibility.Collapsed;
        UpdateRows();
    }

    // The line under the wheel list: who made the selected mapping and how many players confirmed it. The Connected tag sits in the card header.
    // Hidden (not Collapsed) keeps the line's space, so the card does not move when the selection changes.
    private void UpdateMappingRow(WheelItem? wheel)
    {
        var entry = wheel?.Entry;
        MappingRow.Visibility = entry is null ? Visibility.Hidden : Visibility.Visible;
        if (entry is null)
        {
            ConnectedTag.Visibility = Visibility.Collapsed;
            return;
        }

        var connected = wheel!.DeviceId is not null || (entry.Model is not null && _devices.Any(d => ConnectedModel(d) == entry.Model));
        ConnectedTag.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;

        MappingText.Inlines.Clear();
        if (ActiveProfile is not { } profile)
        {
            MappingText.Text = "No mapping yet.";
            return;
        }

        var parts = new List<Inline>();
        if (Credit(profile) is { Length: > 0 } credit)
            parts.Add(new Span { Inlines = { new Run("Mapped by "), new Bold(new Run(credit)) } });
        parts.Add(new Run(profile.Confirmations == 0
            ? "not confirmed yet"
            : $"✓ {profile.Confirmations} {(profile.Confirmations == 1 ? "player" : "players")} confirmed"));
        if (profile.GameVersion is not null)
            parts.Add(new Run("game " + profile.GameVersion));
        for (var i = 0; i < parts.Count; i++)
        {
            if (i > 0)
                MappingText.Inlines.Add(new Run(" · "));
            MappingText.Inlines.Add(parts[i]);
        }

        // Inline in the same line, so the row keeps its height and nothing moves. Only profiles made on this PC.
        if (profile.Source == ProfileSource.Local && !_busy && !IsMapping)
        {
            var customize = new Hyperlink(new Run("Customize")) { Cursor = Cursors.Hand };
            customize.Click += OnCustomizeProfile;
            MappingText.Inlines.Add(new Run(" · "));
            MappingText.Inlines.Add(customize);
            var delete = new Hyperlink(new Run("Delete")) { Cursor = Cursors.Hand };
            delete.Click += OnDeleteProfile;
            MappingText.Inlines.Add(new Run(" · "));
            MappingText.Inlines.Add(delete);
        }
    }

    private void OnCustomizeProfile(object sender, RoutedEventArgs e)
    {
        if (_busy || IsMapping || ActiveProfile is not { Source: ProfileSource.Local } profile)
            return;

        var symbols = new SymbolSet(Path.Combine(AppContext.BaseDirectory, SymbolSet.FolderName));
        if (CustomizeWindow.Show(this, profile, symbols))
            LoadProfiles(profile.Id);
        UpdateUi();
    }

    private void OnDeleteProfile(object sender, RoutedEventArgs e)
    {
        if (_busy || IsMapping || ActiveProfile is not { Source: ProfileSource.Local } profile)
            return;

        var name = SelectedWheel?.Entry?.DisplayName ?? profile.Model;
        var message = $"Delete the {name} profile? This can't be undone.";
        if (_status is { Kind: InstallStatusKind.Patched, ProfileId: { } installed } && installed == profile.Id)
            message += Environment.NewLine + Environment.NewLine + "Its icons stay in the game until you click Restore original.";
        if (!DialogWindow.Confirm(this, "Delete this profile?", message, "Delete"))
            return;

        AppLog.Info("profiles", $"Deleting local profile '{profile.Id}'");
        try
        {
            ProfileDeleter.DeleteLocal(profile, Path.Combine(_store.RootFolder, "profiles"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            AppLog.Error("profiles", $"Deleting profile '{profile.Id}' failed", ex);
            DialogWindow.Notice(this, "Couldn't delete the profile", ex.Message);
        }

        // The automatic selection applies again: installed profile, else the connected wheel, else nothing.
        _userPicked = false;
        LoadProfiles();
        UpdateUi();
    }

    private void ShowAction(Button button, StatusAction? action)
    {
        button.Tag = action;
        button.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
        button.Content = action?.Label;
        button.IsEnabled = action is { Enabled: true } && !_busy;
    }

    private void OnSeeAll(object sender, RoutedEventArgs e)
    {
        _showAllIcons = !_showAllIcons;
        UpdateUi();
    }

    // Two buttons sit side by side when there is room, otherwise one above the other.
    private void LayoutActions()
    {
        var primary = PrimaryButton.Visibility == Visibility.Visible;
        var secondary = SecondaryButton.Visibility == Visibility.Visible;
        Actions.Visibility = primary || secondary ? Visibility.Visible : Visibility.Collapsed;
        // Side by side only when each label fits unclipped in its half of the row. Each column is half the row and
        // the second button also loses its 10 px gap margin, so a button must fit in half minus 10. The margins are
        // taken out of the desired size because they change with the layout being decided here.
        var sideBySide = false;
        if (primary && secondary)
        {
            var unbounded = new Size(double.PositiveInfinity, double.PositiveInfinity);
            PrimaryButton.Measure(unbounded);
            SecondaryButton.Measure(unbounded);
            static double Natural(Button b) => b.DesiredSize.Width - b.Margin.Left - b.Margin.Right;
            var widest = Math.Max(Natural(PrimaryButton), Natural(SecondaryButton));
            sideBySide = widest <= Actions.ActualWidth / 2 - 10;
        }
        Actions.ColumnDefinitions[1].Width = sideBySide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(SecondaryButton, sideBySide ? 1 : 0);
        Grid.SetRow(SecondaryButton, sideBySide ? 0 : 1);
        SecondaryButton.Margin = !primary ? default : sideBySide ? new Thickness(10, 0, 0, 0) : new Thickness(0, 10, 0, 0);
    }

    private void OnActionsSizeChanged(object sender, SizeChangedEventArgs e) => LayoutActions();

    // One column on narrow windows. On wide ones the wheel card fills a second column. When the cards do not fit
    // the window height, the cards area scrolls instead of clipping.
    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e) => ApplyLayout();

    // The wide layout is not used while mapping: the builder needs the full width.
    private void ApplyLayout()
    {
        var wide = ActualWidth >= WideLayoutWidth && !IsMapping;
        if (wide == _wideLayout)
            return;

        _wideLayout = wide;
        WideColumn.Width = wide ? new GridLength(1.1, GridUnitType.Star) : new GridLength(0);
        // Wide: the wheel card fills the second column beside the status and game cards and the
        // create-profile card sits under it. Narrow: both stack under the game card.
        Grid.SetColumn(WheelCard, wide ? 1 : 0);
        Grid.SetRow(WheelCard, wide ? 0 : 2);
        Grid.SetRowSpan(WheelCard, wide ? 3 : 1);
        WheelCard.Margin = wide ? new Thickness(18, 0, 0, 0) : default;
        Grid.SetColumn(CreateCard, wide ? 1 : 0);
        CreateCard.Margin = wide ? new Thickness(18, 14, 0, 0) : new Thickness(0, 14, 0, 0);
        UpdateUi();
    }

    // In the wide layout the wheel card takes the free height beside the status and game cards; narrow, every card
    // keeps its own height and the create-profile card sits right under the wheel card.
    private void UpdateRows()
    {
        var stretch = _wideLayout;
        WheelRow.Height = stretch ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        WheelCard.VerticalAlignment = stretch ? VerticalAlignment.Stretch : VerticalAlignment.Top;
    }

    private void OnOpenBackup(object sender, RoutedEventArgs e)
    {
        AppLog.Info("ui", $"Open data folder clicked: {_store.RootFolder}");
        if (Directory.Exists(_store.RootFolder))
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_store.RootFolder}\"") { UseShellExecute = true });
    }

    private void OnHelp(object sender, RoutedEventArgs e) => OpenLink(CoreInfo.RepositoryUrl + "#readme");

    private void OnGitHub(object sender, RoutedEventArgs e) => OpenLink(CoreInfo.RepositoryUrl);

    internal static void OpenLink(string url)
    {
        AppLog.Info("ui", $"Opening link {url}");
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private void OnFaqNavigate(object sender, RequestNavigateEventArgs e)
    {
        OpenLink(e.Uri.AbsoluteUri);
        e.Handled = true;
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);
}
