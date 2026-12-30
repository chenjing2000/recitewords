using System.Runtime.InteropServices;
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
            WithShortcutPointerRestored(() => {
                window.Activate(); Pump();
                Check("hover wheel reveals once, then scrolls both ways and not outside", () => {
                    Reset();
                    HoverShortcutTarget(outside);
                    RaiseShortcutWheel(outside, -120);
                    Equal(false, vm.DefinitionVisible);
                    HoverShortcutTarget(border);
                    foreach (int delta in new[] { -120, 120 })
                    {
                        if (vm.DefinitionVisible) { vm.RevealDefinition(); Pump(); HoverShortcutTarget(border); }
                        RaiseShortcutWheel(border, delta);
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
                    HoverShortcutTarget(outside);
                    RaiseShortcutWheel(outside, 120);
                    Equal(bottom, scroller.VerticalOffset);
                });
                Check("hover up and down keys reveal and scroll without moving focus or selecting a filter", () => {
                    Reset();
                    var filter = (ComboBox)window.FindName("ReviewFilterCombo");
                    filter.Focus(); Pump();
                    HoverShortcutTarget(border);
                    int filterIndex = filter.SelectedIndex;
                    foreach (Key key in new[] { Key.Up, Key.Down })
                    {
                        if (vm.DefinitionVisible) { vm.RevealDefinition(); Pump(); HoverShortcutTarget(border); }
                        Equal(true, RaiseShortcutKey(window, filter, key));
                        Equal(true, vm.DefinitionVisible);
                        Equal(0.0, scroller.VerticalOffset);
                        Equal(filterIndex, filter.SelectedIndex);
                    }
                    Equal(true, RaiseShortcutKey(window, filter, Key.Down));
                    double down = scroller.VerticalOffset;
                    Equal(true, down > 0);
                    Equal(true, RaiseShortcutKey(window, filter, Key.Up));
                    Equal(true, scroller.VerticalOffset < down);
                    Equal(true, filter.IsKeyboardFocused);
                    Equal(filterIndex, filter.SelectedIndex);
                    vm.RevealDefinition(); Pump();
                    HoverShortcutTarget(filter);
                    Equal(false, RaiseShortcutKey(window, filter, Key.Down));
                    Equal(filterIndex + 1, filter.SelectedIndex);
                    Equal(false, vm.DefinitionVisible);
                    vm.SelectedFilter = ReviewFilter.Mastered; Pump();
                    Equal(null, vm.CurrentWord);
                    HoverShortcutTarget(border);
                    RaiseShortcutWheel(border, -120);
                    RaiseShortcutKey(window, filter, Key.Down);
                    Equal(false, vm.DefinitionVisible);
                    Equal(null, vm.CurrentWord);
                });
                Check("native double clicks navigate when hidden or visible and keep progress unchanged", () => {
                    Reset();
                    HoverShortcutTarget(border);
                    NativeShortcutClick(right: true, count: 2);
                    Equal("cognizant", vm.CurrentWord!.Text);
                    NativeShortcutClick(right: false, count: 2);
                    Equal("address", vm.CurrentWord!.Text);
                    Equal(false, vm.DefinitionVisible);
                    vm.RevealDefinition(); Pump();
                    HoverShortcutTarget(editor, new Point(8, 8));
                    NativeShortcutClick(right: true, count: 2);
                    Equal("cognizant", vm.CurrentWord!.Text);
                    Equal(false, vm.DefinitionVisible);
                    vm.RevealDefinition(); Pump();
                    HoverShortcutTarget(editor, new Point(8, 8));
                    NativeShortcutClick(right: false, count: 2);
                    Equal("address", vm.CurrentWord!.Text);
                    Equal(false, vm.DefinitionVisible);
                    while (vm.NextCommand.CanExecute(null)) vm.NextCommand.Execute(null);
                    Pump();
                    Equal("pedagogy", vm.CurrentWord!.Text);
                    HoverShortcutTarget(border);
                    NativeShortcutClick(right: false, count: 2);
                    Equal("pedagogy", vm.CurrentWord!.Text);
                    // The word heading is outside the definition and has no conflicting default action.
                    var heading = VisualChildren(window).OfType<TextBlock>().First(t => t.Text == "pedagogy");
                    HoverShortcutTarget(heading);
                    NativeShortcutClick(right: true, count: 2);
                    NativeShortcutClick(right: false, count: 2);
                    Equal("pedagogy", vm.CurrentWord!.Text);
                    Equal(progressBefore, File.ReadAllText(progressPath));
                });
                Check("double clicks on example audio and scrollbar do not navigate", () => {
                    Reset();
                    vm.RevealDefinition(); Pump();
                    window.Height = 650; Pump(); window.UpdateLayout();
                    var speaker = VisualChildren(definition).OfType<Button>().First(b => Equals(b.ToolTip, "例句英音"));
                    Equal(true, speaker.IsEnabled);
                    HoverShortcutTarget(speaker);
                    NativeShortcutClick(right: false, count: 2);
                    Equal("cognizant", vm.CurrentWord!.Text);
                    Equal(true, vm.DefinitionVisible);
                    Equal(exampleAudio, player.Played.Last());
                    window.Height = window.MinHeight + 100; Pump(); window.UpdateLayout();
                    var bar = (ScrollBar)scroller.Template.FindName("PART_VerticalScrollBar", scroller);
                    Equal(true, bar.IsVisible);
                    HoverShortcutTarget(bar);
                    NativeShortcutClick(right: false, count: 2);
                    Equal("cognizant", vm.CurrentWord!.Text);
                    Equal(true, vm.DefinitionVisible);
                    Equal(progressBefore, File.ReadAllText(progressPath));
                });
            });
        }
        finally
        {
            vm.OpenWordList(entry); window.Height = initialHeight; Pump();
        }
    }

    static void RaiseShortcutWheel(UIElement target, int delta)
    {
        var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
        target.RaiseEvent(args);
        if (!args.Handled) { args.RoutedEvent = Mouse.MouseWheelEvent; target.RaiseEvent(args); }
        Pump();
    }

    static bool RaiseShortcutKey(Window window, UIElement target, Key key)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        target.RaiseEvent(args);
        bool handled = args.Handled;
        if (!handled) { args.RoutedEvent = Keyboard.KeyDownEvent; target.RaiseEvent(args); }
        var up = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyUpEvent };
        target.RaiseEvent(up);
        if (!up.Handled) { up.RoutedEvent = Keyboard.KeyUpEvent; target.RaiseEvent(up); }
        Pump();
        return handled;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ShortcutCursorPoint { public int X, Y; }
    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out ShortcutCursorPoint point);
    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

    static void WithShortcutPointerRestored(Action action)
    {
        Equal(true, GetCursorPos(out var original));
        try { action(); }
        finally { SetCursorPos(original.X, original.Y); Mouse.Synchronize(); Pump(); }
    }

    static void HoverShortcutTarget(FrameworkElement target, Point? offset = null)
    {
        target.UpdateLayout();
        var point = target.PointToScreen(offset ?? new Point(target.ActualWidth / 2, target.ActualHeight / 2));
        Equal(true, SetCursorPos((int)Math.Round(point.X), (int)Math.Round(point.Y)));
        for (int i = 0; i < 20; i++)
        {
            Mouse.Synchronize(); Pump();
            if (target.IsMouseOver) return;
            Thread.Sleep(15);
        }
        throw new Exception("Mouse did not reach " + target.GetType().Name + "; UI tests require an interactive desktop.");
    }

    static void NativeShortcutClick(bool right, int count)
    {
        Thread.Sleep((int)GetDoubleClickTime() + 30); Pump();
        for (int i = 0; i < count; i++)
        {
            mouse_event(right ? 0x0008u : 0x0002u, 0, 0, 0, UIntPtr.Zero);
            Pump();
            mouse_event(right ? 0x0010u : 0x0004u, 0, 0, 0, UIntPtr.Zero);
            Pump();
            Thread.Sleep(40); Pump();
        }
    }
}
