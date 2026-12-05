using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Runtime.CompilerServices;

namespace Zipora.Behaviors;

/// <summary>
/// Scrollbar visuals stay out of the way until the user scrolls or approaches
/// the edge. The actual ScrollBar remains hit-testable, so its thumb can still
/// be grabbed for fast navigation.
/// </summary>
public static class AutoHideScrollBars
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(AutoHideScrollBars),
        new PropertyMetadata(false, OnEnabledChanged));

    public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);
    public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);

    // 弱键表：原先的 Dictionary 强引用宿主元素，关掉的窗口（设置、密码管理等）
    // 会连同整棵视觉树一起被留住，反复开关窗口后内存只增不减。
    private static readonly ConditionalWeakTable<FrameworkElement, State> States = new();

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement host) return;
        if ((bool)e.NewValue)
        {
            States.Remove(host);
            States.Add(host, new State(host));
        }
        else if (States.TryGetValue(host, out var state))
        {
            state.Dispose();
            States.Remove(host);
        }
    }

    private sealed class State : IDisposable
    {
        /// <summary>计时器改成固定小步轮询，取代每次活动 Stop()+Start() 的重启方式。</summary>
        private const int PollIntervalMs = 250;
        /// <summary>最后一次滚动/靠近边缘之后，滚动条还需保持可见的时长。</summary>
        private const int HideDelayMs = 1150;

        private readonly FrameworkElement _host;
        private readonly DispatcherTimer _hideTimer;
        private readonly List<ScrollBar> _bars = new();
        private bool _dragging;
        private long _lastActivity;

        public State(FrameworkElement host)
        {
            _host = host;
            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(PollIntervalMs) };
            _hideTimer.Tick += (_, _) => Hide();
            _host.Loaded += Host_Loaded;
            _host.Unloaded += Host_Unloaded;
            _host.PreviewMouseWheel += Host_PreviewMouseWheel;
            _host.PreviewMouseMove += Host_PreviewMouseMove;
            if (_host.IsLoaded) AttachBarsSoon();
        }

        private void Host_Loaded(object? sender, RoutedEventArgs e) => AttachBarsSoon();
        private void Host_Unloaded(object? sender, RoutedEventArgs e) => _hideTimer.Stop();

        private void AttachBarsSoon()
        {
            _host.Dispatcher.BeginInvoke(() =>
            {
                if (!_host.IsLoaded) return;
                foreach (var bar in FindVisualChildren<ScrollBar>(_host))
                {
                    if (_bars.Contains(bar)) continue;
                    _bars.Add(bar);
                    bar.Opacity = 0;
                    bar.MouseEnter += Bar_MouseEnter;
                    bar.MouseLeave += Bar_MouseLeave;
                    bar.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(Thumb_DragStarted));
                    bar.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(Thumb_DragCompleted));
                }
            }, DispatcherPriority.Loaded);
        }

        private void Host_PreviewMouseWheel(object sender, MouseWheelEventArgs e) => Reveal();

        private void Host_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            var point = e.GetPosition(_host);
            // A wider approach area makes an invisible scrollbar discoverable.
            if (point.X >= _host.ActualWidth - 28 || point.Y >= _host.ActualHeight - 18)
                Reveal();
            else if (!_dragging)
                ScheduleHide();
        }

        private void Bar_MouseEnter(object sender, MouseEventArgs e) => Reveal();
        private void Bar_MouseLeave(object sender, MouseEventArgs e) { if (!_dragging) ScheduleHide(); }
        private void Thumb_DragStarted(object sender, DragStartedEventArgs e) { _dragging = true; Reveal(); }
        private void Thumb_DragCompleted(object sender, DragCompletedEventArgs e) { _dragging = false; ScheduleHide(); }

        private void Reveal()
        {
            foreach (var bar in _bars)
                if (bar.IsVisible) Animate(bar, 1);
            if (!_dragging) ScheduleHide();
        }

        private void ScheduleHide()
        {
            // 鼠标在宿主上持续移动时这里每帧都会被调用。原实现每帧 Stop()+Start()
            // 重启计时器；这里改为只记录最后活动时间，计时器已经在跑就不再动它，
            // 由 Tick 自己判断「距上次活动是否已满一个周期」，既省掉每帧重启，
            // 又保证是最后一次活动之后才隐藏。
            _lastActivity = Environment.TickCount64;
            if (!_hideTimer.IsEnabled) _hideTimer.Start();
        }

        private void Hide()
        {
            if (_dragging) return;
            if (Environment.TickCount64 - _lastActivity < HideDelayMs) return;
            _hideTimer.Stop();
            foreach (var bar in _bars)
                if (!bar.IsMouseOver) Animate(bar, 0);
        }

        public void Dispose()
        {
            _hideTimer.Stop();
            _host.Loaded -= Host_Loaded;
            _host.Unloaded -= Host_Unloaded;
            _host.PreviewMouseWheel -= Host_PreviewMouseWheel;
            _host.PreviewMouseMove -= Host_PreviewMouseMove;
            foreach (var bar in _bars) Animate(bar, 1, TimeSpan.Zero);
            _bars.Clear();
        }

        /// <summary>滚动条只做短淡入淡出，避免每次滚动结束时边缘硬闪。</summary>
        private static void Animate(ScrollBar bar, double to, TimeSpan? duration = null)
        {
            double from = bar.Opacity;
            if (Math.Abs(from - to) < 0.01 && !bar.HasAnimatedProperties) return;
            if (!Services.Motion.Enabled)
            {
                bar.BeginAnimation(UIElement.OpacityProperty, null);
                bar.Opacity = to;
                return;
            }
            bar.BeginAnimation(UIElement.OpacityProperty, null);
            bar.Opacity = to; // 基础值即终态，动画结束后自然停在这里
            bar.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(from, to, duration ?? TimeSpan.FromMilliseconds(140))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop,
                });
        }
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var descendant in FindVisualChildren<T>(child)) yield return descendant;
        }
    }
}
