using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ReciteWords.Storage;
using ReciteWords.Models;
using ReciteWords.ViewModels;
using ReciteWords.Views;

namespace ReciteWords.Tests;

internal static partial class Program
{
    static void VerifyRegionShortcuts(MainWindow window, MainViewModel vm, TestPlayer player)
    {
        var background = (Grid)window.FindName("LayoutRoot");
        var border = (Border)window.FindName("DefinitionBorder");
        var definition = (DefinitionView)window.FindName("Definition");
        var editor = (RichTextBox)definition.FindName("ContentEditor");
        var scroller = (ScrollViewer)definition.FindName("Scroller");
        var outside = (Button)window.FindName("UnknownButton");
        var filter = (ComboBox)window.FindName("ReviewFilterCombo");
        var entry = vm.SelectedWordList!;
        string progressPath = ProgressRepository.ProgressPath(entry.Path);
        string progressBefore = File.ReadAllText(progressPath);
        string audioFolder = Path.Combine(Path.GetDirectoryName(entry.Path)!, "sample", "audio_sentences");
        Directory.CreateDirectory(audioFolder);
        string exampleAudio = Path.Combine(audioFolder, "cognizant_e01_uk.wav");
        File.WriteAllBytes(exampleAudio, Array.Empty<byte>());
        double initialHeight = window.Height;
        void Reset()
        {
            vm.OpenWordList(entry); Pump();
            window.Height = window.MinHeight + 100; Pump(); window.UpdateLayout();
            Equal("cognizant", vm.CurrentWord!.Text);
            Equal(false, vm.DefinitionVisible);
        }
        DependencyObject Hit(FrameworkElement element, double x, double y) =>
            VisualTreeHelper.HitTest(window, element.TranslatePoint(new Point(x, y), window))?.VisualHit
                ?? throw new Exception("Expected a hit in the window client area");
        DependencyObject Center(FrameworkElement element) => Hit(element, element.ActualWidth / 2, element.ActualHeight / 2);
        DependencyObject MarginHit() => Hit(background, -8, background.ActualHeight / 2);
        DependencyObject GapHit()
        {
            var review = (Grid)window.FindName("ReviewControls");
            var oldPoint = filter.TranslatePoint(new Point(filter.ActualWidth + 6, filter.ActualHeight / 2), window);
            var oldHit = VisualTreeHelper.HitTest(window, oldPoint)?.VisualHit;
            double gapX = review.ColumnDefinitions[0].ActualWidth + review.ColumnDefinitions[1].ActualWidth / 2;
            var point = review.TranslatePoint(new Point(gapX, review.ActualHeight / 2), window);
            var hit = Hit(review, gapX, review.ActualHeight / 2);
            string Chain(DependencyObject? element)
            {
                var chain = new List<string>();
                for (; element != null; element = element is Visual visual ? VisualTreeHelper.GetParent(visual) : null)
                    chain.Add(element.GetType().Name + ":" + (element as FrameworkElement)?.Name);
                return string.Join(" -> ", chain);
            }
            Console.WriteLine($"Gap diagnostics: filter width {filter.ActualWidth}, columns {review.ColumnDefinitions[0].ActualWidth}/{review.ColumnDefinitions[1].ActualWidth}, old point {oldPoint}, actual point {point}, old hit {Chain(oldHit)}, new hit {Chain(hit)}; dropdown {filter.IsDropDownOpen}");
            return hit;
        }
        try
        {
            Check("background wheel navigates one word per detent and preserves progress", () => {
                Reset();
                Equal(true, RaiseShortcutWheel(background, 120));
                Equal("cognizant", vm.CurrentWord!.Text);
                Equal(true, RaiseShortcutWheel(window, -120));
                Equal("address", vm.CurrentWord!.Text);
                vm.RevealDefinition(); Pump();
                RaiseShortcutWheel(background, -120);
                Equal("aware", vm.CurrentWord!.Text);
                Equal(false, vm.DefinitionVisible);
                RaiseShortcutWheel(background, 240);
                Equal("cognizant", vm.CurrentWord!.Text);
                RaiseShortcutWheel(background, -60);
                Equal("cognizant", vm.CurrentWord!.Text);
                RaiseShortcutWheel(background, -60);
                Equal("address", vm.CurrentWord!.Text);
                Equal(false, RaiseShortcutWheel(outside, 120));
                Equal("address", vm.CurrentWord!.Text);
                while (vm.NextCommand.CanExecute(null)) vm.NextCommand.Execute(null);
                Pump();
                Equal("pedagogy", vm.CurrentWord!.Text);
                RaiseShortcutWheel(background, -120);
                Equal("pedagogy", vm.CurrentWord!.Text);
                Equal(progressBefore, File.ReadAllText(progressPath));
            });
            Check("definition wheel only scrolls visible text and never reveals or navigates", () => {
                Reset();
                foreach (int delta in new[] { -120, 120 })
                {
                    Equal(true, RaiseShortcutWheel(border, delta));
                    Equal(false, vm.DefinitionVisible);
                    Equal(0.0, scroller.VerticalOffset);
                    Equal("cognizant", vm.CurrentWord!.Text);
                }
                vm.RevealDefinition(); Pump();
                Equal(true, scroller.ScrollableHeight > 0);
                RaiseShortcutWheel(editor, -120);
                double down = scroller.VerticalOffset;
                Equal(true, down > 0);
                RaiseShortcutWheel(editor, 120);
                Equal(true, scroller.VerticalOffset < down);
                scroller.ScrollToBottom(); Pump();
                double bottom = scroller.VerticalOffset;
                RaiseShortcutWheel(editor, -120);
                Equal(bottom, scroller.VerticalOffset);
                RaiseShortcutWheel(outside, 120);
                Equal(bottom, scroller.VerticalOffset);
                Equal("cognizant", vm.CurrentWord!.Text);
                vm.SelectedFilter = ReviewFilter.Mastered; Pump();
                Equal(null, vm.CurrentWord);
                RaiseShortcutWheel(border, -120);
                RaiseShortcutWheel(background, -120);
                Equal(false, vm.DefinitionVisible);
                Equal(null, vm.CurrentWord);
            });
            Check("real margin and gap hits navigate, actual control hits and open dropdowns do not", () => {
                Reset();
                filter.Focus(); Pump();
                int selected = filter.SelectedIndex;
                Equal(true, window.TryHandleShortcutArrow(Key.Down, MarginHit())); Pump();
                Equal("address", vm.CurrentWord!.Text);
                Equal(true, window.TryHandleShortcutArrow(Key.Up, GapHit())); Pump();
                Equal("cognizant", vm.CurrentWord!.Text);
                Equal(selected, filter.SelectedIndex);
                Equal(true, filter.IsKeyboardFocused);
                var heading = VisualChildren(window).OfType<TextBlock>().First(t => t.Text == "cognizant");
                var uk = (TextBlock)window.FindName("UkPhoneticLabel");
                var disabledSpeaker = (Button)window.FindName("WordUsButton");
                Equal(false, disabledSpeaker.IsEnabled);
                foreach (var control in new FrameworkElement[] { outside, filter, (ComboBox)window.FindName("WordListCombo"),
                    (Button)window.FindName("FolderButton"), heading, uk, disabledSpeaker })
                    Equal(false, window.TryHandleShortcutArrow(Key.Down, Center(control)));
                Equal(false, window.TryHandleShortcutArrow(Key.Down, null));
                Equal(false, window.TryHandleShortcutArrow(Key.Right, MarginHit()));
                Equal(false, window.TryHandleShortcutArrow(Key.Left, GapHit()));
                Equal("cognizant", vm.CurrentWord!.Text);
                filter.IsDropDownOpen = true; Pump();
                Equal(false, window.TryHandleShortcutArrow(Key.Down, MarginHit()));
                Equal("cognizant", vm.CurrentWord!.Text);
                filter.IsDropDownOpen = false; Pump();
                Equal(true, window.TryHandleShortcutArrow(Key.Down, MarginHit())); Pump();
                Equal("address", vm.CurrentWord!.Text);
                Equal(false, vm.DefinitionVisible);
                Equal(progressBefore, File.ReadAllText(progressPath));
            });
            Check("definition arrows only scroll visible text, including with focus elsewhere", () => {
                Reset();
                filter.Focus(); Pump();
                int selected = filter.SelectedIndex;
                foreach (Key key in new[] { Key.Up, Key.Down })
                {
                    Equal(true, window.TryHandleShortcutArrow(key, Center(border))); Pump();
                    Equal(false, vm.DefinitionVisible);
                    Equal("cognizant", vm.CurrentWord!.Text);
                }
                vm.RevealDefinition(); Pump();
                Equal(true, window.TryHandleShortcutArrow(Key.Down, Center(border))); Pump();
                double down = scroller.VerticalOffset;
                Equal(true, down > 0);
                Equal(true, window.TryHandleShortcutArrow(Key.Down, Center(border))); Pump();
                Equal(true, scroller.VerticalOffset > down);
                Equal(true, window.TryHandleShortcutArrow(Key.Up, Center(border))); Pump();
                Equal(true, Math.Abs(scroller.VerticalOffset - down) < 0.01);
                Equal(false, window.TryHandleShortcutArrow(Key.Up, Center(outside))); Pump();
                Equal(down, scroller.VerticalOffset);
                Equal(true, filter.IsKeyboardFocused);
                Equal(selected, filter.SelectedIndex);
                scroller.ScrollToBottom(); Pump();
                double bottom = scroller.VerticalOffset;
                Equal(true, window.TryHandleShortcutArrow(Key.Down, Center(border))); Pump();
                Equal(bottom, scroller.VerticalOffset);
                if (scroller.Focusable)
                {
                    Equal(true, scroller.Focus()); Pump();
                    Equal(true, window.TryHandleShortcutArrow(Key.Up, Center(outside))); Pump();
                    Equal(bottom, scroller.VerticalOffset);
                }
                Equal("cognizant", vm.CurrentWord!.Text);
                vm.SelectedFilter = ReviewFilter.Mastered; Pump();
                Equal(null, vm.CurrentWord);
                Equal(true, window.TryHandleShortcutArrow(Key.Down, Center(border))); Pump();
                Equal(false, vm.DefinitionVisible);
            });
            Check("left double click toggles definitions in both regions, right double click does nothing", () => {
                Reset();
                int plays = player.Played.Count;
                foreach (UIElement target in new UIElement[] { window, background, border })
                {
                    Equal(true, RaiseShortcutDoubleClick(target, MouseButton.Left));
                    Equal(true, vm.DefinitionVisible);
                    scroller.ScrollToBottom(); Pump();
                    Equal(true, RaiseShortcutDoubleClick(target, MouseButton.Left));
                    Equal(false, vm.DefinitionVisible);
                    Equal(0.0, scroller.VerticalOffset);
                    Equal(false, RaiseShortcutDoubleClick(target, MouseButton.Right));
                    Equal(false, vm.DefinitionVisible);
                    Equal("cognizant", vm.CurrentWord!.Text);
                }
                RaiseShortcutDoubleClick(border, MouseButton.Left);
                Equal(true, vm.DefinitionVisible);
                Equal(true, RaiseShortcutDoubleClick(editor, MouseButton.Left));
                Equal(false, vm.DefinitionVisible);
                Equal(false, RaiseShortcutDoubleClick(outside, MouseButton.Left));
                Equal(false, vm.DefinitionVisible);
                Equal("cognizant", vm.CurrentWord!.Text);
                Equal(plays, player.Played.Count);
                Equal(progressBefore, File.ReadAllText(progressPath));
            });
            Check("definition double clicks leave example audio and scrollbar controls alone", () => {
                Reset();
                vm.RevealDefinition(); Pump();
                var speaker = VisualChildren(definition).OfType<Button>().First(b => Equals(b.ToolTip, "例句英音"));
                Equal(true, speaker.IsEnabled);
                Equal(false, RaiseShortcutDoubleClick(speaker, MouseButton.Left));
                var disabled = VisualChildren(definition).OfType<Button>().First(b => Equals(b.ToolTip, "例句美音"));
                Equal(false, disabled.IsEnabled);
                Equal(false, RaiseShortcutDoubleClick(disabled, MouseButton.Left));
                Equal("cognizant", vm.CurrentWord!.Text);
                Equal(true, vm.DefinitionVisible);
                speaker.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump();
                Equal(exampleAudio, player.Played.Last());
                var bar = (ScrollBar)scroller.Template.FindName("PART_VerticalScrollBar", scroller);
                Equal(true, bar.IsVisible);
                Equal(false, RaiseShortcutDoubleClick(bar, MouseButton.Left));
                Equal("cognizant", vm.CurrentWord!.Text);
                Equal(true, vm.DefinitionVisible);
                Equal(progressBefore, File.ReadAllText(progressPath));
            });
            Check("definition editor explicitly suppresses WPF's default context menu", () => {
                Equal(null, editor.ReadLocalValue(ContextMenuService.ContextMenuProperty));
            });
        }
        finally
        {
            vm.OpenWordList(entry); window.Height = initialHeight; Pump();
        }
    }

    static bool RaiseShortcutWheel(UIElement target, int delta)
    {
        var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
        target.RaiseEvent(args);
        bool handled = args.Handled;
        if (!handled) { args.RoutedEvent = Mouse.MouseWheelEvent; target.RaiseEvent(args); }
        Pump();
        return handled;
    }

    static bool RaiseShortcutDoubleClick(UIElement target, MouseButton button)
    {
        var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button) { RoutedEvent = Mouse.PreviewMouseDownEvent };
        // WPF calculates ClickCount from physical input. Set its internal setter for routed-event testing
        // on Windows runners without an interactive desktop; native mouse gestures still need a local check.
        typeof(MouseButtonEventArgs).GetProperty(nameof(MouseButtonEventArgs.ClickCount))!.GetSetMethod(true)!.Invoke(args, new object[] { 2 });
        target.RaiseEvent(args); Pump();
        return args.Handled;
    }
}
