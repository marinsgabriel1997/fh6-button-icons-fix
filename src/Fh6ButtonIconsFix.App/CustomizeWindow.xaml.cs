using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fh6ButtonIconsFix.Core;
using Fh6ButtonIconsFix.Core.Profiles;
using Fh6ButtonIconsFix.Core.Symbols;
using Microsoft.Win32;

namespace Fh6ButtonIconsFix.App;

/// <summary>
/// Lets the player give the buttons of a profile made on this PC their own pictures and names: a thin front
/// end over <see cref="ProfileCustomizer"/>. A picture is saved as soon as it is picked; the names are saved
/// when the window closes.
/// </summary>
public partial class CustomizeWindow : Window
{
    private sealed record Row(string SymbolId, Image Image, TextBox Name, Button UseBuiltIn);

    private readonly WheelProfile _profile;
    private readonly SymbolSet _symbols;
    private readonly List<Row> _rows = [];
    private readonly Dictionary<string, string> _initialNames = [];

    private CustomizeWindow(WheelProfile profile, SymbolSet symbols)
    {
        InitializeComponent();
        DarkTitleBar.Apply(this);
        _profile = profile;
        _symbols = symbols;
        HeadingText.Text = "Customize " + profile.Model;

        // One row per symbol: two buttons with the same symbol share its picture and name.
        foreach (var group in profile.Buttons.GroupBy(b => b.SymbolId))
            AddRow(group.Key, string.Join(", ", group.Select(b => b.Number)), group.First().Label);

        Closing += (_, _) => SaveNames();
    }

    /// <summary>True when a picture or a name changed, so the caller reloads the profiles.</summary>
    public bool Changed { get; private set; }

    /// <summary>Shows the window for a profile made on this PC. Returns whether anything changed.</summary>
    public static bool Show(Window owner, WheelProfile profile, SymbolSet symbols)
    {
        AppLog.Info("customize", $"Customize opened for profile '{profile.Id}'");
        var window = new CustomizeWindow(profile, symbols) { Owner = owner };
        window.ShowDialog();
        AppLog.Info("customize", $"Customize closed for profile '{profile.Id}' (changed: {window.Changed})");
        return window.Changed;
    }

    private string BuiltInLabel(string symbolId) =>
        SymbolSet.TryGet(symbolId, out var symbol) ? symbol.Label(_profile.Style) : symbolId;

    // Every row has the same fixed height and columns, and "Use built-in" keeps its space when hidden,
    // so nothing moves when a picture is picked or removed.
    private void AddRow(string symbolId, string numbers, string currentLabel)
    {
        var builtIn = BuiltInLabel(symbolId);
        var grid = new Grid { Height = 64 };
        foreach (var width in new[] { new GridLength(64), new GridLength(150), new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });

        // A tile a little lighter than the game's dark backgrounds: dark buttons and light edges both show on it.
        var image = new Image { Width = 44, Height = 44 };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var tile = new Border
        {
            Width = 52, Height = 52, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromRgb(0x3C, 0x3E, 0x46)),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = image,
        };
        grid.Children.Add(tile);

        var caption = new TextBlock { Style = (Style)FindResource("BodyText"), FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        caption.Inlines.Add(new System.Windows.Documents.Run("Button " + numbers) { FontWeight = FontWeights.SemiBold });
        caption.Inlines.Add(new System.Windows.Documents.LineBreak());
        caption.Inlines.Add(new System.Windows.Documents.Run(builtIn) { Foreground = (Brush)FindResource("TextSecondaryBrush") });
        Grid.SetColumn(caption, 1);
        grid.Children.Add(caption);

        var custom = currentLabel == builtIn ? "" : currentLabel;
        _initialNames[symbolId] = custom;
        var name = new TextBox
        {
            Text = custom, MaxLength = ProfileLoader.MaxLabelLength, FontSize = 13.5,
            // The theme's text box applies its padding twice (border and content host), so this is half the wanted space.
            Padding = new Thickness(5, 4, 5, 4),
            VerticalAlignment = VerticalAlignment.Center, ToolTip = $"Your name for this button, such as “Left paddle”. Empty keeps “{builtIn}”.",
        };
        System.Windows.Automation.AutomationProperties.SetName(name, $"Name of button {numbers}");
        Grid.SetColumn(name, 2);
        grid.Children.Add(name);

        var choose = new Button { Content = "Choose picture", Style = (Style)FindResource("SecondaryButton"), FontSize = 13, Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(choose, 3);
        grid.Children.Add(choose);

        var useBuiltIn = new Button { Content = "Use built-in", Style = (Style)FindResource("LinkButton"), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(useBuiltIn, 4);
        grid.Children.Add(useBuiltIn);

        var row = new Row(symbolId, image, name, useBuiltIn);
        choose.Click += (_, _) => ChoosePicture(row);
        useBuiltIn.Click += (_, _) => UseBuiltIn(row);
        _rows.Add(row);
        Rows.Children.Add(grid);
        RefreshRow(row);
    }

    private void RefreshRow(Row row)
    {
        var custom = ProfileCustomizer.CustomIconPath(_profile, row.SymbolId);
        row.Image.Source = LoadImage(custom ?? _symbols.PngPath(row.SymbolId, _profile.Style));
        row.UseBuiltIn.Visibility = custom is null ? Visibility.Hidden : Visibility.Visible;
    }

    private void ChoosePicture(Row row)
    {
        var dialog = new OpenFileDialog { Title = "Choose a picture for this button", Filter = "PNG images (*.png)|*.png", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            ProfileCustomizer.SetIcon(_profile, row.SymbolId, dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            AppLog.Error("customize", $"Could not use {dialog.FileName} for '{row.SymbolId}'", ex);
            DialogWindow.Notice(this, "Couldn't use that picture", ex.Message);
            return;
        }

        PictureChanged(row);
    }

    private void UseBuiltIn(Row row)
    {
        try
        {
            ProfileCustomizer.ClearIcon(_profile, row.SymbolId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error("customize", $"Could not remove the picture of '{row.SymbolId}'", ex);
            DialogWindow.Notice(this, "Couldn't remove the picture", ex.Message);
            return;
        }

        PictureChanged(row);
    }

    private void PictureChanged(Row row)
    {
        Changed = true;
        RefreshRow(row);
        NoteText.Text = "Saved. Install the icons again from the launcher to see the new picture in the game.";
    }

    private void SaveNames()
    {
        var names = _rows.ToDictionary(r => r.SymbolId, r => r.Name.Text.Trim());
        if (names.All(n => _initialNames[n.Key] == n.Value))
            return;

        try
        {
            ProfileCustomizer.SetLabels(_profile, names);
            Changed = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or System.Text.Json.JsonException)
        {
            AppLog.Error("customize", $"Could not save the names of profile '{_profile.Id}'", ex);
            DialogWindow.Notice(this, "Couldn't save the names", ex.Message);
        }
    }

    private void OnDone(object sender, RoutedEventArgs e) => Close();

    // Read through a stream and without the image cache: the same path gets a new picture when the player picks one.
    private static BitmapImage? LoadImage(string path)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(File.ReadAllBytes(path));
            image.DecodePixelWidth = 128;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            AppLog.Warn("customize", $"Could not show {path}", ex);
            return null;
        }
    }
}
