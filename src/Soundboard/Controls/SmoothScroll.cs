using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Soundboard.Controls;

/// <summary>
/// Weiches Scrollen mit dem Mausrad: statt in Sprüngen gleitet die Liste zum Ziel (zeitbasiert, unabhängig von der Bildrate).
/// Wird im Theme für alle ScrollViewer eingeschaltet. Listen, die zeilenweise scrollen (CanContentScroll), bleiben beim Standard.
/// </summary>
public static class SmoothScroll
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(SmoothScroll), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

    private const double PixelsPerNotch = 100; // ein Raststufe des Mausrads
    private const double Speed = 14;           // höher = schneller am Ziel

    private sealed class State
    {
        public double Target;
        public bool Running;
        public TimeSpan Last;
    }

    private static readonly ConditionalWeakTable<ScrollViewer, State> States = new();

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer sv) return;
        sv.PreviewMouseWheel -= OnWheel;
        if ((bool)e.NewValue) sv.PreviewMouseWheel += OnWheel;
    }

    private static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        var sv = (ScrollViewer)sender;
        if (e.Handled || sv.CanContentScroll || sv.ScrollableHeight <= 0) return;
        if (Keyboard.Modifiers != ModifierKeys.None) return;

        var state = States.GetOrCreateValue(sv);
        if (!state.Running) state.Target = sv.VerticalOffset;

        double target = Math.Clamp(state.Target - e.Delta / 120.0 * PixelsPerNotch, 0, sv.ScrollableHeight);
        // Am Anfang/Ende nichts zu tun: Rad an eine äußere Liste weitergeben.
        if (!state.Running && Math.Abs(target - sv.VerticalOffset) < 0.5) return;

        e.Handled = true;
        state.Target = target;
        if (state.Running) return;

        state.Running = true;
        state.Last = TimeSpan.Zero;
        EventHandler? tick = null;
        tick = (_, args) =>
        {
            var now = ((RenderingEventArgs)args).RenderingTime;
            double dt = state.Last == TimeSpan.Zero ? 1 / 60.0 : Math.Min((now - state.Last).TotalSeconds, 0.05);
            state.Last = now;
            if (dt <= 0) return;

            state.Target = Math.Clamp(state.Target, 0, sv.ScrollableHeight);
            double diff = state.Target - sv.VerticalOffset;
            if (Math.Abs(diff) < 0.5 || !sv.IsLoaded)
            {
                sv.ScrollToVerticalOffset(state.Target);
                state.Running = false;
                CompositionTarget.Rendering -= tick;
                return;
            }
            sv.ScrollToVerticalOffset(sv.VerticalOffset + diff * (1 - Math.Exp(-Speed * dt)));
        };
        CompositionTarget.Rendering += tick;
    }
}
