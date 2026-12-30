using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ReciteWords.Storage;
using ReciteWords.Models;
using ReciteWords.ViewModels;
using ReciteWords.Views;

namespace ReciteWords.Tests;

internal static partial class Program
{
    static void VerifyDefinitionHoverShortcuts(MainWindow window, MainViewModel vm, TestPlayer player)
    {
        var border = (Border)window.FindName("DefinitionBorder");
        var definition = (DefinitionView)window.FindName("Definition");
        var editor = (RichTextBox)definition.FindName("ContentEditor");
        var scroller = (ScrollViewer)definition.FindName("Scroller");
        var outside = (Button)window.FindName("UnknownButton");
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
        try
        {
            Check("definition wheel reveals once and then scrolls both ways, not outside", () => {
                Reset();
                RaiseShortcutWheel(outside, -120);
                Equal(false, vm.DefinitionVisible);
                foreach (int delta in new[] { -120, 120 })
                {
                    if (vm.DefinitionVisible) { vm.RevealDefinition(); Pump(); }
                    Equal(true, RaiseShortcutWheel(border, delta));
                    Equal(true, vm.DefinitionVisible);
                    Equal(0.0, scroller.VerticalOffset);
                }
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
                Equal("cognizant", vm.CurrentWord!.Text);
                RaiseShortcutWheel(outside, 120);
                Equal(bottom, scroller.VerticalOffset);
                vm.SelectedFilter = ReviewFilter.Mastered; Pump();
                Equal(null, vm.CurrentWord);
                RaiseShortcutWheel(border, -120);
                Equal(false, vm.DefinitionVisible);
            });
            Check("definition arrow handler reveals and scrolls only with pointer inside, independent of keyboard focus", () => {
                Reset();
                var filter = (ComboBox)window.FindName("ReviewFilterCombo");
                filter.Focus(); Pump();
                int filterIndex = filter.SelectedIndex;
                Equal(false, window.TryHandleDefinitionArrow(Key.Down, false));
                Equal(false, vm.DefinitionVisible);
                foreach (Key key in new[] { Key.Up, Key.Down })
                {
                    if (vm.DefinitionVisible) { vm.RevealDefinition(); Pump(); }
                    Equal(true, window.TryHandleDefinitionArrow(key, true));
                    Pump();
                    Equal(true, vm.DefinitionVisible);
                    Equal(0.0, scroller.VerticalOffset);
                }
                Equal(true, window.TryHandleDefinitionArrow(Key.Down, true)); Pump();
                double down = scroller.VerticalOffset;
                Equal(true, down > 0);
                Equal(true, window.TryHandleDefinitionArrow(Key.Down, true)); Pump();
                Equal(true, scroller.VerticalOffset > down);
                Equal(true, window.TryHandleDefinitionArrow(Key.Up, true)); Pump();
                Equal(true, Math.Abs(scroller.VerticalOffset - down) < 0.01);
                Equal(false, window.TryHandleDefinitionArrow(Key.Up, false)); Pump();
                Equal(down, scroller.VerticalOffset);
                Equal(false, window.TryHandleDefinitionArrow(Key.Left, true));
                Equal(true, filter.IsKeyboardFocused);
                Equal(filterIndex, filter.SelectedIndex);
                scroller.ScrollToBottom(); Pump();
                double bottom = scroller.VerticalOffset;
                Equal(true, window.TryHandleDefinitionArrow(Key.Down, true)); Pump();
                Equal(bottom, scroller.VerticalOffset);
                Equal("cognizant", vm.CurrentWord!.Text);
                if (scroller.Focusable)
                {
                    Equal(true, scroller.Focus()); Pump();
                    Equal(true, window.TryHandleDefinitionArrow(Key.Up, false)); Pump();
                    Equal(bottom, scroller.VerticalOffset);
                }
                vm.SelectedFilter = ReviewFilter.Mastered; Pump();
                Equal(null, vm.CurrentWord);
                Equal(true, window.TryHandleDefinitionArrow(Key.Down, true)); Pump();
                Equal(false, vm.DefinitionVisible);
            });
            Check("definition double clicks navigate when hidden or visible and keep progress unchanged", () => {
                Reset();
                RaiseShortcutDoubleClick(border, MouseButton.Right);
                Equal("cognizant", vm.CurrentWord!.Text);
                Equal(true, RaiseShortcutDoubleClick(border, MouseButton.Left));
                Equal("address", vm.CurrentWord!.Text);
                Equal(false, vm.DefinitionVisible);
                vm.RevealDefinition(); Pump();
                Equal(true, RaiseShortcutDoubleClick(editor, MouseButton.Right));
                Equal("cognizant", vm.CurrentWord!.Text);
                Equal(false, vm.DefinitionVisible);
                vm.RevealDefinition(); Pump();
                scroller.ScrollToBottom(); Pump();
                Equal(true, scroller.VerticalOffset > 0);
                RaiseShortcutDoubleClick(editor, MouseButton.Left);
                Equal("address", vm.CurrentWord!.Text);
                Equal(false, vm.DefinitionVisible);
                Equal(0.0, scroller.VerticalOffset);
                while (vm.NextCommand.CanExecute(null)) vm.NextCommand.Execute(null);
                Pump();
                Equal("pedagogy", vm.CurrentWord!.Text);
                RaiseShortcutDoubleClick(border, MouseButton.Left);
                Equal("pedagogy", vm.CurrentWord!.Text);
                RaiseShortcutDoubleClick(outside, MouseButton.Right);
                Equal("pedagogy", vm.CurrentWord!.Text);
                Equal(progressBefore, File.ReadAllText(progressPath));
            });
            Check("definition double clicks leave example audio and scrollbar controls alone", () => {
                Reset();
                vm.RevealDefinition(); Pump();
                var speaker = VisualChildren(definition).OfType<Button>().First(b => Equals(b.ToolTip, "例句英音"));
                Equal(true, speaker.IsEnabled);
                Equal(false, RaiseShortcutDoubleClick(speaker, MouseButton.Left));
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
                // A local null disables RichTextBox's implicit editing menu; the default/unset value does not.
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
