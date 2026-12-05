using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using Zipora.Services;

namespace Zipora.Dialogs;

/// <summary>
/// 创建压缩包的独立进度窗口：窗口自己驱动压缩任务，因此可以真正模态显示，
/// 又不会挡住主窗口的状态栏。关闭按钮等同「取消」，等 7-Zip 清理完半成品后再关闭。
/// </summary>
public partial class CreateProgressDialog : Wpf.Ui.Controls.FluentWindow
{
    private readonly CancellationTokenSource _cts = new();
    private readonly Func<CancellationToken, IProgress<double>, Task<ExtractResult>> _work;
    private bool _finished;
    private bool _started;

    public CancellationToken Token => _cts.Token;

    /// <summary>任务结果；窗口被取消后为 null。</summary>
    public ExtractResult? Result { get; private set; }

    public CreateProgressDialog(string archiveName,
        Func<CancellationToken, IProgress<double>, Task<ExtractResult>> work)
    {
        InitializeComponent();
        Backdrop.ApplyFromSetting(this);
        ArchiveNameText.Text = archiveName;
        _work = work;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_started) return;
        _started = true;
        Motion.FadeIn(ContentRoot, dy: 6, ms: 170, restart: true);
        // 让入场动画先跑起来，再开始吃 CPU 的压缩任务。
        await Task.Delay(60);
        try
        {
            var progress = new Progress<double>(Report);
            Result = await _work(_cts.Token, progress);
        }
        catch (OperationCanceledException)
        {
            Result = new ExtractResult(false, false, true, "已取消。");
        }
        catch (Exception ex)
        {
            Result = new ExtractResult(false, false, false, "创建压缩包失败：" + ex.Message);
        }
        _finished = true;
        DialogResult = true;
    }

    /// <summary>更新百分比；数值带短促补间，避免 7-Zip 的整数跳动显得生硬。</summary>
    public void Report(double pct)
    {
        double value = Math.Clamp(pct, 0, 100);
        int rounded = (int)Math.Round(value);
        PercentText.Text = rounded + "%";
        if (rounded > 0) StatusText.Text = "正在压缩…";

        double from = Progress.Value;
        Progress.BeginAnimation(RangeBase.ValueProperty, null);
        Progress.Value = value;
        if (!Motion.Enabled || Math.Abs(value - from) < 0.01) return;
        var grow = new DoubleAnimation(from, value, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        };
        Progress.BeginAnimation(RangeBase.ValueProperty, grow);
    }

    public void SetStatus(string text) => StatusText.Text = text;

    private void CancelButton_Click(object sender, RoutedEventArgs e) => RequestCancel();

    private void RequestCancel()
    {
        if (_cts.IsCancellationRequested) return;
        _cts.Cancel();
        CancelButton.IsEnabled = false;
        CancelButton.Content = "正在取消…";
        StatusText.Text = "正在停止并清理未完成的文件…";
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_finished)
        {
            // 标题栏关闭等同取消：先停止任务，等清理完成后再由 Finish() 关闭。
            e.Cancel = true;
            RequestCancel();
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _cts.Dispose();
        base.OnClosed(e);
    }
}
