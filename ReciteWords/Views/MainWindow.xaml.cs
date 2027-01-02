using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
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
        DefinitionBorder.PreviewMouseDown += OnDefinitionMouseDown;
        DefinitionBorder.PreviewMouseWheel += OnDefinitionMouseWheel;
        Closed += (_, _) => { warningTimer.Stop(); vm.PropertyChanged -= OnViewModelChanged; vm.FolderRequested -= ChooseFolder; vm.WarningChanged -= OnWarningChanged; vm.Dispose(); };
    }
    private bool IsPointerOverDefinition() =>
        DefinitionBorder.IsMouseOver && new Rect(DefinitionBorder.RenderSize).Contains(Mouse.GetPosition(DefinitionBorder));

    private void RevealOrScrollDefinition(Action scroll)
    {
        if (!vm.DefinitionVisible) vm.RevealCommand.Execute(null);
        else scroll();
    }

    internal bool TryHandleShortcutArrow(Key key, DependencyObject? hit) => false;

    internal bool TryHandleDefinitionArrow(Key key, bool pointerOverDefinition)
    {
        if (key is not (Key.Up or Key.Down)) return false;
        // Do not let a focused definition scroller move when the pointer has left the definition.
        if (!pointerOverDefinition) return DefinitionBorder.IsKeyboardFocusWithin;
        RevealOrScrollDefinition(() => Definition.ScrollLine(key == Key.Down));
        return true;
    }

    private void OnDefinitionMouseWheel(object sender, MouseWheelEventArgs e)
    {
        // The outer border remains hit-testable when the definition view is collapsed.
        // Mouse capture can route an event here even after the pointer leaves it.
        if (e.Delta == 0 || (Mouse.Captured != null && !IsPointerOverDefinition())) return;
        e.Handled = true;
        RevealOrScrollDefinition(() => Definition.ScrollWheel(e));
    }

    private void OnDefinitionMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || e.ChangedButton is not (MouseButton.Left or MouseButton.Right)
            || (Mouse.Captured != null && !IsPointerOverDefinition())) return;
        if (IsDefinitionControl(e.OriginalSource as DependencyObject)) return;
        // A disabled speaker may not be the input target, but it is still hit-testable visually.
        if (ReferenceEquals(e.OriginalSource, Mouse.DirectlyOver) && IsPointerOverDefinition()
            && IsDefinitionControl(VisualTreeHelper.HitTest(DefinitionBorder, e.GetPosition(DefinitionBorder))?.VisualHit)) return;
        e.Handled = true;
        if (e.ChangedButton == MouseButton.Left) vm.NextCommand.Execute(null);
        else vm.PreviousCommand.Execute(null);
    }

    private bool IsDefinitionControl(DependencyObject? element)
    {
        while (element != null && element != DefinitionBorder)
        {
            if (element is ButtonBase or ScrollBar) return true;
            element = element is Visual visual ? VisualTreeHelper.GetParent(visual) : (element as FrameworkContentElement)?.Parent;
        }
        return false;
    }

    private void OnGlobalKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Left)
        {
            e.Handled = true;
            vm.PreviousCommand.Execute(null);
        }
        else if (e.Key == Key.Right)
        {
            e.Handled = true;
            vm.NextCommand.Execute(null);
        }
        else if (e.Key == Key.Space)
        {
            e.Handled = true;
            if (!e.IsRepeat) vm.RevealCommand.Execute(null);
        }
        else if (e.Key is Key.Up or Key.Down)
        {
            if (TryHandleDefinitionArrow(e.Key, IsPointerOverDefinition())) e.Handled = true;
        }
    }
    private void OnGlobalKeyUp(object sender, KeyEventArgs e)
    {
        // 释放事件也要拦截，避免空格触发焦点按钮的默认操作。
        if (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Space
            || (e.Key is Key.Up or Key.Down && (IsPointerOverDefinition() || DefinitionBorder.IsKeyboardFocusWithin))) e.Handled = true;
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
