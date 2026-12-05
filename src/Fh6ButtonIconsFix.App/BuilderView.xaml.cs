using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Fh6ButtonIconsFix.Core;
using Fh6ButtonIconsFix.Core.Builder;
using Fh6ButtonIconsFix.Core.Catalog;
using Fh6ButtonIconsFix.Core.Profiles;
using Fh6ButtonIconsFix.Core.Symbols;

namespace Fh6ButtonIconsFix.App;

/// <summary>
/// The profile builder, shown inside the main window while it is in mapping mode: a front end over
/// <see cref="ProfileBuilder"/>. It draws the current step, polls the wheel while a capture step is showing,
/// and hands every decision to the builder. The host listens to <see cref="Left"/> to leave mapping mode.
/// </summary>
public partial class BuilderView : UserControl
{
    // The Wheel step is where the style is picked for a wheel the catalog does not know.
    // With a catalog model the step is skipped as soon as the wheel is connected.
    private static readonly string[] StepNamesWithModel = ["Buttons", "Shifter", "Extra buttons", "Save"];
    private static readonly string[] StepNamesWithoutModel = ["Button symbols", "Buttons", "Shifter", "Extra buttons", "Save"];

    private readonly ProfileBuilder _builder;
    private readonly ConnectedWheels _wheels;
    private readonly SymbolSet _symbols;
    private readonly string _profilesRoot;
    private readonly string? _gameVersion;
    private readonly Func<WheelDevice, CatalogModel?> _modelOf;
    // Normal priority: at the default Background priority WPF defers the ticks while input is pending, and with the wheel connected the reads dropped to a few per second, missing quick presses.
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan? _lastTick;
    private BuilderStep? _loggedStep;
    private readonly Dictionary<string, BitmapImage> _images = [];

    private IReadOnlyList<WheelDevice> _devices = [];
    private string? _deviceId;
    private string? _preferredDeviceId;
    private string _autoName = "";
    // The skip button turns accent-coloured when the same item has waited this long without a capture.
    private static readonly TimeSpan SkipHighlightAfter = TimeSpan.FromSeconds(4);
    private string? _waitingItem;
    private TimeSpan _waitingSince;
    private bool _skipHighlighted;
    private bool _skipHighlightLogged;
    private Button? _skipButton;
    private string? _capturedNote;
    private bool _saved;
    private SharePayload? _share;
    private TextBlock? _shareNote;
    private System.Windows.Documents.Run? _shownAs;
    private TextBlock? _saveHint;

    /// <param name="modelOf">The catalog model of a device, or null when the catalog does not know it.</param>
    /// <param name="preferredDeviceId">The device to preselect when several are connected, or null.</param>
    public BuilderView(ProfileBuilder builder, ConnectedWheels wheels, SymbolSet symbols, string profilesRoot, string? gameVersion,
        Func<WheelDevice, CatalogModel?> modelOf, string? preferredDeviceId)
    {
        InitializeComponent();
        _builder = builder;
        _wheels = wheels;
        _symbols = symbols;
        _profilesRoot = profilesRoot;
        _gameVersion = gameVersion;
        _modelOf = modelOf;
        _preferredDeviceId = preferredDeviceId;

        _devices = wheels.List();
        EnsureDevice();
        wheels.Changed += OnWheelsChanged;
        _timer.Tick += (_, _) => OnTick();

        Render();
    }

    /// <summary>Raised when the player leaves the builder: after Cancel was confirmed, or from the share screen.</summary>
    public event EventHandler? Left;

    /// <summary>The id of the saved profile, or null when nothing was saved.</summary>
    public string? SavedId => _builder.SavedId;

    /// <summary>Stops polling and detaches from the wheel events. Call before removing the view.</summary>
    public void Stop()
    {
        _timer.Stop();
        _wheels.Changed -= OnWheelsChanged;
    }

    /// <summary>True when the player may leave now: nothing to lose, already saved, or they confirmed.</summary>
    public bool ConfirmLeave()
    {
        if (_saved || !HasRecordedButtons())
            return true;
        var leave = DialogWindow.Confirm(OwnerWindow, "Leave without saving?", "The buttons you recorded will be lost.", "Leave");
        AppLog.Info("builder", $"Leave prompt answered: {(leave ? "Leave" : "Cancel")}");
        return leave;
    }

    private Window OwnerWindow => Window.GetWindow(this) ?? Application.Current.MainWindow;

    // ---- Devices ----

    // Keeps the picked device while it is connected; otherwise picks the preselected one if it is connected, else
    // the only one. With several devices and none preselected, the player picks one in the device selector.
    private void EnsureDevice()
    {
        if (_deviceId is not null && _devices.Any(d => d.Id == _deviceId))
            return;
        var pick = _devices.FirstOrDefault(d => d.Id == _preferredDeviceId) ?? (_devices.Count == 1 ? _devices[0] : null);
        SelectDevice(pick);
    }

    private void SelectDevice(WheelDevice? device)
    {
        _deviceId = device?.Id;
        AppLog.Info("builder", device is null
            ? "Source disconnected (no device selected)"
            : $"Source connected: {device.Name}, VID {device.Vid:X4} PID {device.Pid:X4}, {device.Controller.ButtonCount} buttons");
        if (device is not null && !HasRecordedButtons())
            FollowDevice(device);
        _builder.SetSource(device is null ? null : new WgiButtonSource(device.Controller));
        SkipWheelStep();
    }

    // While nothing is recorded, the model follows the device: a catalog model locks the style and skips the Wheel
    // step; an unknown device goes back to the style step and offers its Windows name as the wheel name.
    private void FollowDevice(WheelDevice device)
    {
        var model = _modelOf(device);
        if (!Equals(model, _builder.Model))
        {
            _builder.SelectModel(model);
            if (model is null)
            {
                while (_builder.Step != BuilderStep.Wheel && _builder.Back())
                {
                }
            }
        }

        // A name the player typed is not replaced.
        if (model is null && (string.IsNullOrWhiteSpace(_builder.ModelName) || _builder.ModelName == _autoName))
        {
            _autoName = device.Name;
            _builder.ModelName = device.Name;
        }
    }

    // The model comes from the device, so the Wheel step has nothing left to ask once a wheel is connected.
    private void SkipWheelStep()
    {
        if (_builder.Model is not null && _builder.Step == BuilderStep.Wheel && _builder.CanContinue)
            _builder.Next();
    }

    private void OnWheelsChanged(object? sender, EventArgs e)
    {
        _devices = _wheels.List();
        AppLog.Info("builder", $"Wheels changed while mapping: {_devices.Count} connected ({string.Join(", ", _devices.Select(d => d.Name))})");
        EnsureDevice();
        if (!_saved)
            Render();
    }

    // The selector appears whenever more than one device is connected.
    private void RenderDevicePanel()
    {
        DevicePanel.Children.Clear();
        var needed = !_saved && _devices.Count > 1;
        DevicePanel.Visibility = needed ? Visibility.Visible : Visibility.Collapsed;
        if (!needed)
            return;

        DevicePanel.Children.Add(Text("Which one is your wheel? In the game it must be Device 1.", "SecondaryText", size: 12.5, margin: new Thickness(0, 0, 0, 6)));
        var combo = new ComboBox { ItemsSource = _devices.Select(d => d.Name).ToList(), FontSize = 13 };
        combo.SelectedIndex = _devices.ToList().FindIndex(d => d.Id == _deviceId);
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0)
            {
                AppLog.Info("builder", $"Device picked by the user: {_devices[combo.SelectedIndex].Name}");
                _preferredDeviceId = _devices[combo.SelectedIndex].Id;
                SelectDevice(_devices[combo.SelectedIndex]);
                Render();
            }
        };
        DevicePanel.Children.Add(combo);
    }

    // ---- Polling ----

    private bool IsPolling => !_saved && _builder.Step switch
    {
        BuilderStep.Buttons => true,
        BuilderStep.Shifter => true,
        BuilderStep.Extras => true,
        _ => false,
    };

    private string Signature() =>
        $"{_builder.Current}|{_builder.LastCaptured}|{_builder.Message}|{_builder.Results.Count}|{_builder.PendingExtra}|{_builder.Extras.Count}";

    private void OnTick()
    {
        var now = _clock.Elapsed;
        if (_lastTick is { } last && now - last > TimeSpan.FromMilliseconds(100))
            AppLog.Warn("builder", $"Reads were {(now - last).TotalMilliseconds:F0} ms apart while polling (step {_builder.Step})");
        _lastTick = now;

        var before = Signature();
        var current = _builder.Current;
        var lastBefore = _builder.LastCaptured;
        var messageBefore = _builder.Message;
        var pendingBefore = _builder.PendingExtra;
        _builder.Poll(now);
        if (_builder.LastCaptured is { } captured && captured != lastBefore && current is not null)
        {
            _capturedNote = $"{LabelOf(current)}: {captured}";
            AppLog.Info("builder", $"Captured {current}: {captured}");
        }

        if (_builder.Message is { } message && message != messageBefore)
        {
            AppLog.Info("builder", $"Capture rejected (current {current ?? "extra"}): {message}");
            ResetWaiting();
        }

        if (_builder.PendingExtra is { } pending && pending != pendingBefore)
            AppLog.Info("builder", $"Extra button {pending} pressed; waiting for a symbol");
        if (Signature() != before)
            Render();
        UpdateSkipHighlight(now);
    }

    // Counts how long the current item has been waiting. Only the button's Tag changes, so the view is not re-rendered.
    private void UpdateSkipHighlight(TimeSpan now)
    {
        var item = _builder.Current;
        if (item is null || _skipButton is null)
            return;
        if (item != _waitingItem)
        {
            _waitingItem = item;
            _waitingSince = now;
            _skipHighlighted = false;
            _skipHighlightLogged = false;
            _skipButton.Tag = null;
            return;
        }

        if (_skipHighlighted || now - _waitingSince < SkipHighlightAfter)
            return;
        _skipHighlighted = true;
        _skipButton.Tag = "highlight";
        if (!_skipHighlightLogged)
        {
            _skipHighlightLogged = true;
            AppLog.Info("builder", $"Skip button highlighted after {SkipHighlightAfter.TotalSeconds:F0} s waiting for {item}");
        }
    }

    // Starts the wait over: a new item, a rejected press or a step change.
    private void ResetWaiting()
    {
        _waitingItem = null;
        _skipHighlighted = false;
        _skipButton?.ClearValue(Button.TagProperty);
    }

    // ---- Navigation ----

    private void OnNext(object sender, RoutedEventArgs e)
    {
        if (_saved)
        {
            AppLog.Info("builder", "Back to the launcher clicked");
            Left?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (_builder.Step == BuilderStep.Save)
        {
            SaveProfile();
            return;
        }

        if (_builder.CanContinue && _builder.Next())
        {
            AppLog.Info("builder", "Next clicked");
            _capturedNote = null;
            Render();
        }
    }

    private void OnBack(object sender, RoutedEventArgs e)
    {
        if (_builder.Back())
        {
            AppLog.Info("builder", "Back clicked");
            _capturedNote = null;
            Render();
        }
    }

    // Recorded buttons are not lost silently; closing the main window asks the same question through ConfirmLeave.
    private void OnCancel(object sender, RoutedEventArgs e)
    {
        AppLog.Info("builder", "Cancel clicked");
        if (ConfirmLeave())
            Left?.Invoke(this, EventArgs.Empty);
    }

    private bool HasRecordedButtons() => _builder.Results.Values.Any(r => r is not SkippedResult) || _builder.Extras.Count > 0;

    private void SaveProfile()
    {
        try
        {
            var path = _builder.Save(_profilesRoot);
            AppLog.Info("builder", $"Profile saved: id '{_builder.SavedId}', path {path}, {_builder.Results.Count(r => r.Value is ButtonResult) + _builder.Extras.Count} buttons, {_builder.Results.Count(r => r.Value is SkippedResult)} skipped");
            _share = MappingShare.Build(_builder.BuildProfileJson(), _builder.DisplayName, _builder.Credit.Trim());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error("builder", "Saving the profile failed", ex);
            DialogWindow.Notice(OwnerWindow, "Could not save the profile", ex.Message);
            return;
        }

        _saved = true;
        Render();
    }

    // ---- Rendering ----

    private void Render()
    {
        if (_loggedStep != _builder.Step)
        {
            _loggedStep = _builder.Step;
            ResetWaiting();
            AppLog.Info("builder", $"Step: {_builder.Step} (model {_builder.Model?.DisplayName ?? "none"}, style {_builder.Style})");
        }

        if (_builder.LastCaptured is null)
            _capturedNote = null;
        _skipButton = null;
        _shownAs = null;
        _shareNote = null;
        _saveHint = null;
        RenderHeading();
        RenderStepper();
        RenderDevicePanel();
        Body.Children.Clear();
        if (_saved)
        {
            RenderShare();
        }
        else
        {
            switch (_builder.Step)
            {
                case BuilderStep.Wheel: RenderWheelStep(); break;
                case BuilderStep.Buttons: RenderCapture(_builder.StepItems); break;
                case BuilderStep.Shifter: RenderCapture(_builder.StepItems); break;
                case BuilderStep.Extras: RenderExtrasStep(); break;
                default: RenderSaveStep(); break;
            }
        }

        UpdateFooter();
        if (IsPolling)
        {
            if (!_timer.IsEnabled)
                _lastTick = null;
            _timer.Start();
        }
        else
        {
            _timer.Stop();
            _lastTick = null;
        }
    }

    private void UpdateFooter()
    {
        if (_saved)
        {
            CancelButton.Visibility = BackButton.Visibility = Visibility.Collapsed;
            NextButton.Content = "Back to the launcher";
            NextButton.IsEnabled = true;
            return;
        }

        CancelButton.Visibility = Visibility.Visible;
        BackButton.Visibility = (int)_builder.Step <= FirstStepIndex ? Visibility.Collapsed : Visibility.Visible;
        NextButton.Content = _builder.Step == BuilderStep.Save ? "Save profile" : "Next";
        NextButton.IsEnabled = _builder.CanContinue;
        UpdateSaveHint();
    }

    // Says why Save profile is disabled. Mirrors the builder's rule: a mapped button is a non-skipped result or an extra.
    private void UpdateSaveHint()
    {
        if (_saveHint is null)
            return;
        // Same rule as the builder's save check: D-pad directions alone do not make a profile.
        var hasButtons = _builder.Results.Values.Any(r => r is ButtonResult) || _builder.Extras.Count > 0;
        var hasName = _builder.Model is not null || !string.IsNullOrWhiteSpace(_builder.ModelName);
        var hint = !hasButtons ? "Map at least one button to save: go back to Buttons and press it on your wheel."
            : !hasName ? "Name the wheel to save."
            : null;
        _saveHint.Text = hint ?? "";
        _saveHint.Visibility = hint is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // The first step the player sees: with a catalog model the Wheel step is skipped, so Back stops at Buttons.
    private int FirstStepIndex => _builder.Model is null ? 0 : 1;

    // "CREATE A PROFILE" followed by the wheel being mapped, once there is one.
    private void RenderHeading()
    {
        var device = _devices.FirstOrDefault(d => d.Id == _deviceId);
        var name = device is null ? null : _builder.Model?.DisplayName ?? device.Name;
        Heading.Text = name is null ? "CREATE A PROFILE" : $"CREATE A PROFILE · {name.ToUpperInvariant()}";
    }

    private void RenderStepper()
    {
        Stepper.Children.Clear();
        var names = _builder.Model is null ? StepNamesWithoutModel : StepNamesWithModel;
        var current = Math.Max(0, (int)_builder.Step - FirstStepIndex);
        for (var i = 0; i < names.Length; i++)
        {
            var done = _saved || i < current;
            var on = !_saved && i == current;
            var circle = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(1),
                BorderBrush = on ? Brush("AccentBrush") : done ? Brush("SuccessBrush") : Brush("ButtonLineBrush"),
                Background = on ? Brush("AccentBrush") : done ? Brush("CardBrush") : Brushes.Transparent,
                Child = new TextBlock
                {
                    Text = done ? "✓" : (i + 1).ToString(),
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = on ? Brush("TextOnAccentBrush") : done ? Brush("SuccessBrush") : Brush("TextSecondaryBrush"),
                },
            };
            var name = new TextBlock
            {
                Text = names[i],
                FontSize = 13,
                FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = on ? Brush("TextBrush") : Brush("TextSecondaryBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(7, 0, 0, 0),
            };
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 6) };
            item.Children.Add(circle);
            item.Children.Add(name);
            Stepper.Children.Add(item);
        }
    }

    // ---- First step: wheel ----

    // Shown while the builder is on its Wheel step. With a catalog model it only waits for a connected wheel;
    // for a wheel the catalog does not know it is also where the button symbols are picked.
    private void RenderWheelStep()
    {
        AddBody(Lead("The game only shows button numbers, like “Button 3”. This builder finds out which button "
            + "of your wheel has each number. You do it once; other players with the same wheel can use your profile."));

        if (_devices.Count == 0)
        {
            var device = new StackPanel();
            device.Children.Add(CardLabel("Wheel"));
            device.Children.Add(Text("No wheel found. Connect your wheel to start.", "BodyText", brush: "WarningBrush"));
            // Windows can list a wheel only after its first input.
            device.Children.Add(Hint("It shows up here after a few seconds. If it is plugged in but not found, press any button on it."));
            AddBody(Card(device));
        }

        if (_builder.Model is not null)
            return;

        var style = new StackPanel();
        style.Children.Add(CardLabel("Button symbols on your wheel"));
        var options = new UniformGrid { Columns = 2 };
        options.Children.Add(StyleOption(SymbolStyle.PlayStation, "PlayStation style", "Cross, Circle, Square, Triangle and the PS button."));
        options.Children.Add(StyleOption(SymbolStyle.Xbox, "Xbox style", "A, B, X, Y and the Xbox button."));
        style.Children.Add(options);
        style.Children.Add(Hint("Plus, Minus, the dial, the D-pad and the shifter look the same on both."));
        AddBody(Card(style));
    }

    private Button StyleOption(SymbolStyle style, string title, string note)
    {
        var icons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        foreach (var id in new[] { "cross", "circle", "square", "triangle", "home" })
            icons.Children.Add(SymbolImage(id, 30, style, new Thickness(0, 0, 6, 0)));
        var content = new StackPanel();
        content.Children.Add(icons);
        content.Children.Add(Text(title, "BodyText", weight: FontWeights.Bold));
        content.Children.Add(Text(note, "SecondaryText", size: 12.5, margin: new Thickness(0, 4, 0, 0)));
        var button = new Button
        {
            Style = (Style)FindResource("ChoiceButton"),
            Content = content,
            Tag = _builder.Style == style ? "on" : null,
            IsEnabled = _builder.Model is null,
            Margin = new Thickness(0, 0, style == SymbolStyle.PlayStation ? 10 : 0, 0),
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        button.Click += (_, _) =>
        {
            AppLog.Info("builder", $"Style picked: {style}");
            _builder.SetStyle(style);
            Render();
        };
        return button;
    }

    // ---- Steps 2 and 3: capture ----

    private void RenderCapture(IReadOnlyList<Symbol> items)
    {
        var current = items.FirstOrDefault(s => s.Id == _builder.Current);
        var done = items.Count(s => _builder.Results.ContainsKey(s.Id));

        var panel = new Grid();
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (current is not null)
        {
            panel.Children.Add(SymbolImage(current.Id, 96, margin: new Thickness(0, 0, 18, 0)));
            var ask = new TextBlock { FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Brush("TextBrush"), TextWrapping = TextWrapping.Wrap };
            ask.Inlines.Add("Press ");
            ask.Inlines.Add(new System.Windows.Documents.Run(current.Label(_builder.Style)) { Foreground = Brush("AccentBrush") });
            ask.Inlines.Add(" on your wheel");
            text.Children.Add(ask);
            if (_capturedNote is not null)
                text.Children.Add(Text("✓ " + _capturedNote, "BodyText", weight: FontWeights.SemiBold, brush: "SuccessBrush", margin: new Thickness(0, 6, 0, 0)));
            if (_builder.Message is not null)
                text.Children.Add(Text(_builder.Message, "BodyText", brush: "ErrorBrush", margin: new Thickness(0, 6, 0, 0)));
            else
                text.Children.Add(Listening());
            var skip = new Button
            {
                Content = "My wheel doesn't have it",
                Style = (Style)FindResource("SkipButton"),
                Tag = _skipHighlighted && _waitingItem == current.Id ? "highlight" : null,
            };
            skip.Click += (_, _) =>
            {
                AppLog.Info("builder", $"Skipped {_builder.Current}");
                _builder.Skip();
                _capturedNote = null;
                ResetWaiting();
                Render();
            };
            _skipButton = skip;
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0) };
            actions.Children.Add(skip);
            if (_builder.Step == BuilderStep.Shifter)
            {
                skip.Margin = new Thickness(0, 0, 8, 0);
                var noShifter = new Button { Content = "No shifter", Style = (Style)FindResource("SecondaryButton") };
                noShifter.Click += (_, _) =>
                {
                    AppLog.Info("builder", "No shifter clicked");
                    _builder.NoShifter();
                    _builder.Next();
                    _capturedNote = null;
                    ResetWaiting();
                    Render();
                };
                actions.Children.Add(noShifter);
            }

            text.Children.Add(actions);
        }
        else
        {
            text.Children.Add(Text("All set", "TitleText", size: 19));
            text.Children.Add(Hint("Click any button below to map it again."));
        }

        Grid.SetColumn(text, 1);
        panel.Children.Add(text);

        var bar = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.Children.Add(Text($"{done} of {items.Count}", "CaptionText", margin: new Thickness(0, 0, 10, 0)));
        var progress = new ProgressBar { Maximum = items.Count, Value = done, VerticalAlignment = VerticalAlignment.Center, Height = 4 };
        Grid.SetColumn(progress, 1);
        bar.Children.Add(progress);
        Grid.SetRow(bar, 1);
        Grid.SetColumnSpan(bar, 2);
        panel.Children.Add(bar);
        AddBody(Card(panel));

        var list = FlowGrid(198);
        foreach (var item in items)
        {
            _builder.Results.TryGetValue(item.Id, out var result);
            var skipped = result is SkippedResult;
            var info = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
            info.Children.Add(Text(item.Label(_builder.Style), "BodyText", size: 13));
            info.Children.Add(Text(result?.Describe() ?? "—", "CaptionText", brush: result is null or SkippedResult ? "TextSecondaryBrush" : "SuccessBrush"));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(SymbolImage(item.Id, 30));
            row.Children.Add(info);
            var cell = new Button
            {
                Style = (Style)FindResource("ListItemButton"),
                Content = row,
                Margin = new Thickness(0, 0, 6, 6),
                Tag = item.Id == _builder.Current ? "current" : null,
                Opacity = skipped ? 0.55 : 1,
                ToolTip = $"Map {item.Label(_builder.Style)} again",
            };
            var id = item.Id;
            cell.Click += (_, _) =>
            {
                AppLog.Info("builder", $"Selected {id} to map again");
                ResetWaiting();
                _builder.Select(id);
                _capturedNote = null;
                Render();
            };
            list.Children.Add(cell);
        }

        AddBody(list);
    }

    private TextBlock Listening()
    {
        var text = Text("Listening…", "SecondaryText", margin: new Thickness(0, 6, 0, 0));
        text.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.45, TimeSpan.FromSeconds(1))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
        });
        return text;
    }

    // ---- Step 4: extras ----

    private void RenderExtrasStep()
    {
        AddBody(Lead("Does your wheel have buttons that were not on the list? "
            + "Press each one and pick a symbol for it. Skip this if there are none."));

        var text = new StackPanel();
        if (_builder.PendingExtra is not { } pending)
        {
            text.Children.Add(Text("Press a button that is not mapped yet", "TitleText", size: 19));
            if (_builder.Message is not null)
                text.Children.Add(Text(_builder.Message, "BodyText", brush: "ErrorBrush", margin: new Thickness(0, 6, 0, 0)));
            else
                text.Children.Add(Listening());
        }
        else
        {
            text.Children.Add(Text($"Button {pending}: pick a symbol", "TitleText", size: 19));
            var palette = new WrapPanel { Margin = new Thickness(0, 10, 0, 10) };
            foreach (var symbol in _builder.AvailableExtraSymbols)
            {
                var pick = new Button
                {
                    Style = (Style)FindResource("ListItemButton"),
                    Content = SymbolImage(symbol.Id, 30),
                    Padding = new Thickness(4),
                    Margin = new Thickness(0, 0, 6, 6),
                    ToolTip = symbol.Label(_builder.Style),
                };
                var id = symbol.Id;
                pick.Click += (_, _) =>
                {
                    AppLog.Info("builder", $"Extra button {_builder.PendingExtra} assigned to {id}");
                    _builder.AssignExtra(id);
                    Render();
                };
                palette.Children.Add(pick);
            }

            text.Children.Add(palette);
            var cancel = new Button { Content = "Cancel", Style = (Style)FindResource("LinkButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-6, 0, 0, 0) };
            cancel.Click += (_, _) =>
            {
                AppLog.Info("builder", $"Extra button {_builder.PendingExtra} cancelled");
                _builder.CancelExtra();
                Render();
            };
            text.Children.Add(cancel);
        }

        AddBody(Card(text));

        var list = FlowGrid(250);
        foreach (var extra in _builder.Extras)
        {
            var info = new StackPanel { Margin = new Thickness(10, 0, 10, 0) };
            info.Children.Add(Text(LabelOf(extra.SymbolId), "BodyText", size: 13));
            info.Children.Add(Text($"Button {extra.Number}", "CaptionText", brush: "SuccessBrush"));
            var remove = new Button { Content = "Remove", Style = (Style)FindResource("LinkButton"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            var number = extra.Number;
            remove.Click += (_, _) =>
            {
                AppLog.Info("builder", $"Extra button {number} removed");
                _builder.RemoveExtra(number);
                Render();
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(SymbolImage(extra.SymbolId, 30));
            row.Children.Add(info);
            row.Children.Add(remove);
            list.Children.Add(new Border
            {
                Child = row,
                Background = Brush("CardBrush"),
                BorderBrush = Brush("LineBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 6, 6, 6),
                Margin = new Thickness(0, 0, 6, 6),
            });
        }

        AddBody(list);
    }

    // ---- Step 5: save ----

    private void RenderSaveStep()
    {
        var card = new StackPanel();
        card.Children.Add(CardLabel("Wheel model"));
        if (_builder.Model is { } model)
        {
            card.Children.Add(Text(model.DisplayName, "BodyText", size: 16, weight: FontWeights.SemiBold));
        }
        else
        {
            var input = new TextBox { Text = _builder.ModelName };
            input.TextChanged += (_, _) =>
            {
                _builder.ModelName = input.Text;
                if (_shownAs is not null)
                    _shownAs.Text = _builder.DisplayName;
                UpdateFooter();
            };
            var shown = Text("", "SecondaryText", size: 12.5, margin: new Thickness(0, 8, 0, 0));
            _shownAs = new System.Windows.Documents.Run(_builder.DisplayName) { Foreground = Brush("TextBrush"), FontWeight = FontWeights.Bold };
            shown.Inlines.Add("Shown in the list as ");
            shown.Inlines.Add(_shownAs);
            shown.Inlines.Add(". The platforms come from the button symbols you picked.");
            card.Children.Add(input);
            card.Children.Add(shown);
            input.ToolTip = "For example: Fanatec CSL Steering Wheel P1";
        }

        var creditLabel = CardLabel("Credit as (optional)");
        creditLabel.Margin = new Thickness(0, 16, 0, 8);
        card.Children.Add(creditLabel);
        var credit = new TextBox { Text = _builder.Credit, ToolTip = "Your GitHub user name or a nickname" };
        credit.TextChanged += (_, _) => _builder.Credit = credit.Text.Trim();
        card.Children.Add(credit);
        var versionNote = _gameVersion is { } version ? $" Your game version ({version}) is saved with the mapping." : "";
        card.Children.Add(Hint("Shown as “Mapped by” next to the wheel." + versionNote + " Use your GitHub user name or a nickname."));
        AddBody(Card(card));

        // Summary
        var rows = new List<(int Sort, string Id, int? Number)>();
        foreach (var (id, result) in _builder.Results)
        {
            if (result is ButtonResult b)
                rows.Add((b.Number, id, b.Number));
            else if (result is PovResult)
                rows.Add((1000, id, null));
        }

        rows.AddRange(_builder.Extras.Select(e => (e.Number, e.SymbolId, (int?)e.Number)));
        rows.Sort((x, y) => x.Sort != y.Sort ? x.Sort.CompareTo(y.Sort) : string.CompareOrdinal(x.Id, y.Id));
        var skipped = _builder.Results.Values.Count(r => r is SkippedResult);

        var summary = new StackPanel();
        summary.Children.Add(CardLabel($"{rows.Count} buttons mapped" + (skipped > 0 ? $" · {skipped} skipped" : "")));
        var grid = new WrapPanel();
        foreach (var (_, id, number) in rows)
        {
            var caption = new TextBlock { FontSize = 11, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = Brush("TextSecondaryBrush"), Margin = new Thickness(0, 2, 0, 0) };
            if (number is { } n)
            {
                caption.Inlines.Add(new System.Windows.Documents.Run(n.ToString()) { FontWeight = FontWeights.Bold, Foreground = Brush("TextBrush") });
                caption.Inlines.Add($" · {LabelOf(id)}");
            }
            else
            {
                caption.Inlines.Add(new System.Windows.Documents.Run(LabelOf(id)) { FontWeight = FontWeights.Bold, Foreground = Brush("TextBrush") });
            }

            var figure = new StackPanel { Width = 84, Margin = new Thickness(0, 0, 6, 10) };
            figure.Children.Add(SymbolImage(id, 52));
            figure.Children.Add(caption);
            grid.Children.Add(figure);
        }

        summary.Children.Add(grid);
        AddBody(Card(summary));

        _saveHint = Text("", "CaptionText", brush: "WarningBrush");
        AddBody(_saveHint);
    }

    // ---- After saving ----

    private void RenderShare()
    {
        var saved = new StackPanel();
        saved.Children.Add(Text("✓ Profile saved", "TitleText", size: 19));
        saved.Children.Add(Hint($"{_builder.DisplayName} now works on this PC. Install the icons from the launcher to see it in the game."));
        AddBody(Card(saved));

        // Optional: the player's own pictures and names for this profile.
        var customize = new Grid();
        customize.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        customize.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var customizeText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        customizeText.Children.Add(CardLabel("Make it look like your wheel (optional)"));
        customizeText.Children.Add(Lead("Use your own pictures and names for the buttons, such as the real shape of a paddle."));
        customize.Children.Add(customizeText);
        var customizeButton = new Button { Content = "Customize", Style = (Style)FindResource("SecondaryButton"), FontSize = 13, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        customizeButton.Click += (_, _) => CustomizeSaved();
        Grid.SetColumn(customizeButton, 1);
        customize.Children.Add(customizeButton);
        AddBody(Card(customize));

        var share = new StackPanel();
        share.Children.Add(CardLabel("Share it with other players"));
        share.Children.Add(Lead("Send the mapping to the developer. It is checked and added to the next "
            + "version, so everyone with this wheel gets it."));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        var send = new Button { Content = "Send to the developer", Style = (Style)FindResource("PrimaryButton"), FontSize = 14, Padding = new Thickness(18, 9, 18, 9), Margin = new Thickness(0, 0, 8, 0) };
        send.Click += (_, _) => SendToDeveloper();
        var copy = new Button { Content = "Copy mapping", Style = (Style)FindResource("SecondaryButton"), FontSize = 14, Padding = new Thickness(18, 9, 18, 9) };
        copy.Click += (_, _) =>
            SetNote(CopyToClipboard() ? "Mapping copied. Paste it on Discord or in an e-mail if you don't use GitHub." : null);
        actions.Children.Add(send);
        actions.Children.Add(copy);
        share.Children.Add(actions);
        _shareNote = Text("", "BodyText", size: 13, brush: "SuccessBrush", margin: new Thickness(0, 10, 0, 0));
        _shareNote.Visibility = Visibility.Collapsed;
        share.Children.Add(_shareNote);
        share.Children.Add(Hint("What is sent (nothing personal besides the credit name):"));
        share.Children.Add(new TextBox
        {
            Text = _share!.Json,
            IsReadOnly = true,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 11.5,
            Foreground = Brush("TextSecondaryBrush"),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 6, 0, 0),
            MaxHeight = 220,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        });
        AddBody(Card(share));
    }

    // The saved profile is read back from disk, so the window edits exactly what the launcher will load.
    private void CustomizeSaved()
    {
        var result = ProfileLoader.Load(Path.Combine(_profilesRoot, _builder.SavedId!), _symbols, ProfileSource.Local);
        if (result.Profile is not { } profile)
        {
            AppLog.Error("builder", $"The saved profile could not be read back: {string.Join(" | ", result.Errors)}");
            DialogWindow.Notice(OwnerWindow, "Could not open the profile", string.Join(Environment.NewLine, result.Errors));
            return;
        }

        CustomizeWindow.Show(OwnerWindow, profile, _symbols);
    }

    private void SendToDeveloper()
    {
        var share = _share!;
        AppLog.Info("builder", $"Send to the developer clicked (mapping in URL: {share.MappingInUrl})");
        // A mapping too long for the link is not in it: it has to be pasted from the clipboard.
        var copied = !share.MappingInUrl && CopyToClipboard();
        try
        {
            MainWindow.OpenLink(share.IssueUrl);
        }
        catch (Win32Exception ex)
        {
            AppLog.Error("builder", "Could not open the browser", ex);
            DialogWindow.Notice(OwnerWindow, "Could not open the browser", ex.Message);
            return;
        }

        SetNote(share.MappingInUrl
            ? "Opens a GitHub issue with the mapping filled in. Sign in and click Submit."
            : copied
                ? "The mapping is too long for the link, so it was copied. Paste it into the Mapping field of the issue."
                : "The mapping is too long for the link. Click Copy mapping, then paste it into the Mapping field of the issue.");
    }

    private bool CopyToClipboard()
    {
        try
        {
            Clipboard.SetText(_share!.ClipboardText);
            AppLog.Info("builder", "Mapping copied to the clipboard");
            return true;
        }
        catch (ExternalException)
        {
            // Another program is holding the clipboard for a moment.
            AppLog.Warn("builder", "The clipboard was not reachable");
            SetNote("Could not reach the clipboard. Try again.");
            return false;
        }
    }

    private void SetNote(string? text)
    {
        if (_shareNote is null || text is null)
            return;
        _shareNote.Text = text;
        _shareNote.Visibility = Visibility.Visible;
    }

    // ---- Building blocks ----

    private string LabelOf(string symbolId) => SymbolSet.TryGet(symbolId, out var symbol) ? symbol.Label(_builder.Style) : symbolId;

    private Brush Brush(string key) => (Brush)FindResource(key);

    private void AddBody(UIElement element)
    {
        if (element is FrameworkElement fe && fe.Margin == default)
            fe.Margin = new Thickness(0, 0, 0, 14);
        Body.Children.Add(element);
    }

    // Equal-width cells that fill each row: the column count follows the width, so the list re-flows on resize.
    // The cells carry a 6 px right margin; the negative margin here keeps the last column flush with the cards.
    private static UniformGrid FlowGrid(double minSlot)
    {
        var grid = new UniformGrid { Columns = 1, Margin = new Thickness(0, 0, -6, 8) };
        grid.SizeChanged += (_, e) =>
        {
            var columns = Math.Max(1, (int)(e.NewSize.Width / minSlot));
            if (grid.Columns != columns)
                grid.Columns = columns;
        };
        return grid;
    }

    private Border Card(UIElement child) => new() { Style = (Style)FindResource("Card"), Child = child };

    private TextBlock CardLabel(string text) =>
        new() { Text = text.ToUpperInvariant(), Style = (Style)FindResource("CardLabelText"), Margin = new Thickness(0, 0, 0, 8) };

    private TextBlock Lead(string text) => Text(text, "SecondaryText");

    private TextBlock Hint(string text) => Text(text, "SecondaryText", size: 12.5, margin: new Thickness(0, 8, 0, 0));

    private TextBlock Text(string text, string style, double size = 0, FontWeight? weight = null, string? brush = null, Thickness? margin = null)
    {
        var block = new TextBlock { Text = text, Style = (Style)FindResource(style) };
        if (size > 0)
            block.FontSize = size;
        if (weight is { } w)
            block.FontWeight = w;
        if (brush is not null)
            block.Foreground = Brush(brush);
        if (margin is { } m)
            block.Margin = m;
        return block;
    }

    private Image SymbolImage(string id, double size, SymbolStyle? style = null, Thickness margin = default)
    {
        var path = _symbols.PngPath(id, style ?? _builder.Style);
        if (!_images.TryGetValue(path, out var source))
        {
            source = new BitmapImage();
            source.BeginInit();
            source.CacheOption = BitmapCacheOption.OnLoad;
            source.UriSource = new Uri(path);
            source.DecodePixelWidth = 192;
            source.EndInit();
            source.Freeze();
            _images[path] = source;
        }

        var image = new Image { Source = source, Width = size, Height = size, Margin = margin, HorizontalAlignment = HorizontalAlignment.Left };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }
}
