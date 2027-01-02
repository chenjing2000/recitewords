using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Globalization;
using System.Windows.Threading;
using Microsoft.Win32;
using ReciteWords.ViewModels;
using ReciteWords.Platform;
namespace ReciteWords.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel vm;
    private readonly DispatcherTimer warningTimer = new DispatcherTimer() { Interval = TimeSpan.FromSeconds(5) };
    public MainWindow(MainViewModel vm)
    {
        this.vm = vm; InitializeComponent(); DataContext = vm;
        DefinitionBorder.MinHeight = 5 * FontSize;
        vm.FolderRequested += ChooseFolder; vm.WarningChanged += OnWarningChanged;
        vm.PropertyChanged += OnViewModelChanged;
        warningTimer.Tick += (_, _) => { warningTimer.Stop(); vm.ClearWarning(); };
        if (vm.HasWarning) OnWarningChanged(this, EventArgs.Empty);
        SourceInitialized += (_, _) => WindowBounds.ApplySavedBounds(this, vm.Settings);
        Loaded += (_, _) => { UpdateFilterWidth(); UpdateMinimumSize(); };
        LayoutRoot.LayoutUpdated += (_, _) => UpdateMinimumSize();
        Closing += OnClosing;
        PreviewKeyDown += OnGlobalKeyDown;
        PreviewKeyUp += OnGlobalKeyUp;
        PreviewMouseDown += OnShortcutMouseDown;
        PreviewMouseWheel += OnShortcutMouseWheel;
        Closed += (_, _) => { warningTimer.Stop(); vm.PropertyChanged -= OnViewModelChanged; vm.FolderRequested -= ChooseFolder; vm.WarningChanged -= OnWarningChanged; vm.Dispose(); };
    }
    private enum ShortcutRegion { None, Background, Definition }
    private const int WheelDetent = 120;
    private int backgroundWheelRemainder;

    private static DependencyObject? ShortcutParent(DependencyObject element) =>
        element is Visual visual ? VisualTreeHelper.GetParent(visual) : (element as FrameworkContentElement)?.Parent;

    private ShortcutRegion GetShortcutRegion(DependencyObject? hit)
    {
        bool onControl = false;
        for (var element = hit; element != null; element = ShortcutParent(element))
        {
            if (element == DefinitionBorder) return ShortcutRegion.Definition;
            if (element == LayoutRoot || element == this)
                return onControl ? ShortcutRegion.None : ShortcutRegion.Background;
            if (element is Control or TextBlock) onControl = true;
        }
        return ShortcutRegion.None;
    }

    private DependencyObject? PointerHit()
    {
        if (!IsMouseOver) return null;
        var position = Mouse.GetPosition(this);
        if (!new Rect(RenderSize).Contains(position)) return null;
        return ShortcutHit(position);
    }

    internal DependencyObject? ShortcutHit(Point position)
    {
        // Keep disabled controls in the hit test, but exclude invisible visuals.
        // WPF can retain visual geometry for collapsed controls after a layout change.
        DependencyObject? hit = null;
        VisualTreeHelper.HitTest(this,
            element => element is UIElement { IsVisible: false }
                ? HitTestFilterBehavior.ContinueSkipSelfAndChildren : HitTestFilterBehavior.Continue,
            result => { hit = result.VisualHit; return HitTestResultBehavior.Stop; },
            new PointHitTestParameters(position));
        return hit;
    }

    private DependencyObject? MouseEventHit(MouseEventArgs e)
    {
        // Leave captured mouse operations (scrollbar drags, dropdowns, etc.) alone.
        if (Mouse.Captured != null) return null;
        return ReferenceEquals(e.OriginalSource, Mouse.DirectlyOver)
            ? PointerHit() : e.OriginalSource as DependencyObject;
    }

    private void OnShortcutMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var region = GetShortcutRegion(MouseEventHit(e));
        if (region != ShortcutRegion.Background) backgroundWheelRemainder = 0;
        if (region == ShortcutRegion.None || e.Delta == 0) return;
        e.Handled = true;
        if (region == ShortcutRegion.Definition)
        {
            if (vm.DefinitionVisible) Definition.ScrollWheel(e);
            return;
        }

        // Accumulate high-resolution wheel deltas; each detent moves exactly one word.
        long total = (long)backgroundWheelRemainder + e.Delta;
        int steps = (int)(total / WheelDetent);
        backgroundWheelRemainder = (int)(total % WheelDetent);
        var command = steps < 0 ? vm.NextCommand : vm.PreviousCommand;
        for (int i = 0; i < Math.Abs(steps) && command.CanExecute(null); i++) command.Execute(null);
    }

    private void OnShortcutMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ClickCount != 2) return;
        var hit = MouseEventHit(e);
        var region = GetShortcutRegion(hit);
        if (region == ShortcutRegion.None) return;
        if (region == ShortcutRegion.Definition &&
            (IsDefinitionControl(hit) || IsDefinitionControl(e.OriginalSource as DependencyObject))) return;
        e.Handled = true;
        vm.RevealCommand.Execute(null);
    }

    private bool IsDefinitionControl(DependencyObject? element)
    {
        for (; element != null && element != DefinitionBorder; element = ShortcutParent(element))
            if (element is ButtonBase or ScrollBar) return true;
        return false;
    }

    private bool ShouldHandleArrow(ShortcutRegion region) =>
        !WordListCombo.IsDropDownOpen && !ReviewFilterCombo.IsDropDownOpen &&
        (region != ShortcutRegion.None || DefinitionBorder.IsKeyboardFocusWithin);

    internal bool TryHandleShortcutArrow(Key key, DependencyObject? hit)
    {
        if (key is not (Key.Up or Key.Down)) return false;
        var region = GetShortcutRegion(hit);
        if (!ShouldHandleArrow(region)) return false;
        if (region == ShortcutRegion.Background)
        {
            var command = key == Key.Down ? vm.NextCommand : vm.PreviousCommand;
            if (command.CanExecute(null)) command.Execute(null);
        }
        else if (region == ShortcutRegion.Definition && vm.DefinitionVisible)
            Definition.ScrollLine(key == Key.Down);
        // When focus remains inside the definition but the pointer has left, consume
        // the key without scrolling; the definition reacts only to its own hover region.
        return true;
    }

    private void OnGlobalKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space)
        {
            e.Handled = true;
            if (!e.IsRepeat) vm.RevealCommand.Execute(null);
        }
        else if (e.Key is Key.Up or Key.Down && TryHandleShortcutArrow(e.Key, PointerHit()))
            e.Handled = true;
    }

    private void OnGlobalKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space || (e.Key is Key.Up or Key.Down && ShouldHandleArrow(GetShortcutRegion(PointerHit()))))
            e.Handled = true;
    }
    private void UpdateFilterWidth()
    {
        var space = new FormattedText(" ", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily, FontStyle, FontWeight, FontStretch), FontSize, Brushes.Black,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var indent = new Thickness(space.WidthIncludingTrailingWhitespace, 0, 0, 0);
        if (!Equals(Resources["FilterTextIndent"], indent)) Resources["FilterTextIndent"] = indent;
        double textWidth = 0;
        foreach (var filter in vm.Filters)
        {
            var text = new FormattedText(filter.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily, FontStyle, FontWeight, FontStretch), FontSize, Brushes.Black,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            textWidth = Math.Max(textWidth, text.WidthIncludingTrailingWhitespace);
        }
        ReviewFilterCombo.Width = Math.Ceiling(Math.Max(79, textWidth + indent.Left + 24));
    }
    private void UpdateMinimumSize()
    {
        if (!IsLoaded || LayoutRoot.ActualWidth <= 0) return;
        double reviewWidth = 0;
        foreach (var column in ReviewControls.ColumnDefinitions)
        {
            if (column.Width.IsStar) reviewWidth += column.MinWidth;
            else if (column.Width.IsAuto) reviewWidth += ReviewFilterCombo.Width;
            else reviewWidth += column.Width.Value;
        }
        double chromeWidth = ActualWidth - LayoutRoot.ActualWidth;
        double chromeHeight = ActualHeight - LayoutRoot.ActualHeight;
        double phoneticWidth = LayoutRoot.ActualWidth;
        // 按当前窗口宽度省略超长音标，为两个喇叭和间距保留 74 DIP。
        double labelWidth = Math.Max(0, (phoneticWidth - 74) / 2);
        if (UkPhoneticLabel.MaxWidth != labelWidth) UkPhoneticLabel.MaxWidth = labelWidth;
        if (UsPhoneticLabel.MaxWidth != labelWidth) UsPhoneticLabel.MaxWidth = labelWidth;
        double fixedHeight = 0;
        for (int index = 0; index < LayoutRoot.RowDefinitions.Count; index++)
            if (index != 3) fixedHeight += LayoutRoot.RowDefinitions[index].ActualHeight;
        // 保持固定行高度，释义外框至少为正文的 5em。
        double contentWidth = Math.Max(222, reviewWidth);
        double minimumWidth = Math.Ceiling(contentWidth + chromeWidth);
        double minimumHeight = Math.Ceiling(fixedHeight + DefinitionBorder.MinHeight + chromeHeight);
        if (MinWidth != minimumWidth) MinWidth = minimumWidth;
        if (MinHeight != minimumHeight) MinHeight = minimumHeight;
    }
    private void ChooseFolder(object? sender, EventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择单词本所在文件夹", Multiselect = false };
        if (Directory.Exists(vm.Settings.Folder)) dialog.InitialDirectory = vm.Settings.Folder;
        if (dialog.ShowDialog(this) == true) vm.SelectFolder(dialog.FolderName);
    }
    private void OnWarningChanged(object? sender, EventArgs e) { warningTimer.Stop(); warningTimer.Start(); }
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!vm.DefinitionVisible) Definition.ResetScroll();
        UpdateFilterWidth(); UpdateMinimumSize();
    }
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        vm.Settings.Left = bounds.Left; vm.Settings.Top = bounds.Top; vm.Settings.Width = bounds.Width; vm.Settings.Height = bounds.Height; vm.SaveSettings();
    }
}
