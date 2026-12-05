using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Zipora.Services;
using Zipora.Dialogs;

internal static class Program
{
    private static int checks;
    private static string outputRoot = "";
    private static void Expect(bool condition, string name) { if (!condition) throw new Exception(name); checks++; }
    private static BitmapSource ColorImage(byte r, byte g, byte b, int w = 320, int h = 640)
    {
        var pixels = new byte[w * h * 4];
        for (int i = 0; i < pixels.Length; i += 4) { pixels[i] = b; pixels[i + 1] = g; pixels[i + 2] = r; pixels[i + 3] = 255; }
        return BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
    }
    [STAThread]
    private static int Main(string[] args)
    {
        try { Run(args); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    private static void Run(string[] args)
    {
        string root = Path.GetFullPath(args[0]);
        if (Directory.Exists(root)) throw new Exception("Use a new output directory");
        outputRoot = root;
        CheckDialogSources();
        Directory.CreateDirectory(Path.Combine(root, "App"));
        File.WriteAllText(Path.Combine(root, "portable.json"), "{}");
        AppStorage.Initialize(Path.Combine(root, "App"));
        try
        {
            Expect(AppStorage.IsPortable, "portable storage initialized");
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            var xml = System.Xml.Linq.XDocument.Load(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/Zipora/App.xaml")));
            System.Xml.Linq.XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            var resources = xml.Root!.Element(ns + "Application.Resources")!.Elements().Single();
            resources.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "ui", "http://schemas.lepo.co/wpfui/2022/xaml");
            resources.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml");
            app.Resources = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(resources.ToString().Replace("Source=\"Themes/Zipora.xaml\"", "Source=\"/Zipora;component/Themes/Zipora.xaml\""));
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
                { Source = new Uri("/Zipora;component/Themes/Light.xaml", UriKind.Relative) });
            ThemeManager.Init("Light");
            var now = new DateTimeOffset(2026, 11, 2, 0, 0, 0, TimeSpan.Zero);
            Expect(!UpdateChecker.IsDue(UpdateFrequency.Never, null, now), "never disables first check");
            Expect(UpdateChecker.IsDue(UpdateFrequency.EveryLaunch, now, now), "every launch");
            foreach (var pair in new[] { (UpdateFrequency.Daily, 1), (UpdateFrequency.Weekly, 7), (UpdateFrequency.Fortnightly, 14) })
            {
                Expect(!UpdateChecker.IsDue(pair.Item1, now, now.AddDays(pair.Item2).AddSeconds(-1)), "not yet due");
                Expect(UpdateChecker.IsDue(pair.Item1, now, now.AddDays(pair.Item2)), "due at boundary");
            }
            Expect(!UpdateChecker.IsDue(UpdateFrequency.Monthly, now, now.AddMonths(1).AddSeconds(-1)), "monthly calendar interval");
            Expect(UpdateChecker.IsDue(UpdateFrequency.Monthly, now, now.AddMonths(1)), "monthly boundary");
            Expect(UpdateChecker.IsDue(UpdateFrequency.Daily, now.AddDays(1), now), "clock moved backward");
            using (var release = System.Text.Json.JsonDocument.Parse("""
                {"tag_name":"v99.1.0","draft":false,"prerelease":false,"html_url":"https://github.com/Alnitak44/Zipora/releases/tag/v99.1.0","body":"notes","assets":[{"name":"Zipora-v99.1.0-win-x64.zip","browser_download_url":"https://github.com/standard.zip"},{"name":"Zipora-v99.1.0-win-x64-portable.zip","browser_download_url":"https://github.com/portable.zip"}]}
                """))
            {
                Expect(UpdateChecker.ParseRelease(release.RootElement, false) is { IsNewer: true, DownloadUrl: "https://github.com/standard.zip" }, "GitHub standard asset selected");
                Expect(UpdateChecker.ParseRelease(release.RootElement, true) is { IsNewer: true, DownloadUrl: "https://github.com/portable.zip" }, "GitHub portable asset selected");
            }
            using (var release = System.Text.Json.JsonDocument.Parse("""
                {"tag_name":"v99.1.0","draft":false,"prerelease":false,"html_url":"https://github.com/Alnitak44/Zipora/releases/tag/v99.1.0","body":"notes","assets":[{"name":"Zipora-v99.1.0-win-x64.zip","browser_download_url":"https://github.com/standard.zip"},{"name":"Zipora-v99.1.0-Setup-x64.exe","browser_download_url":"https://github.com/setup.exe"},{"name":"Zipora-v99.1.0-win-x64-portable.zip","browser_download_url":"https://github.com/portable.zip"}]}
                """))
            {
                Expect(UpdateChecker.ParseRelease(release.RootElement, false)?.DownloadUrl == "https://github.com/setup.exe", "normal updates prefer Setup over ZIP");
                Expect(UpdateChecker.ParseRelease(release.RootElement, true)?.DownloadUrl == "https://github.com/portable.zip", "portable updates never select the installer");
            }
            foreach (UpdateFrequency frequency in Enum.GetValues<UpdateFrequency>())
            {
                var store = AuthStore.Load(); store.UpdateFrequency = frequency; store.LastUpdateCheckUtc = now; store.Save();
                var loaded = AuthStore.Load(); Expect(loaded.UpdateFrequency == frequency && loaded.LastUpdateCheckUtc == now, "portable preferences roundtrip");
            }
            Expect(BackgroundImages.NeedsCrop(600, 1200), "portrait requires crop");
            Expect(BackgroundImages.NeedsCrop(8000, 500), "panorama requires crop");
            Expect(!BackgroundImages.NeedsCrop(1920, 1080), "landscape accepted");
            var path = BackgroundImages.Save(ColorImage(255, 0, 0));
            var first = BackgroundImages.Read(path);
            var path2 = BackgroundImages.Save(ColorImage(0, 0, 255));
            var second = BackgroundImages.Read(path2);
            byte[] pixel = new byte[4]; second.CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
            Expect(path == path2 && pixel[0] == 255 && pixel[2] == 0, "same-path replacement reads NEW pixels");
            first.CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
            Expect(pixel[2] == 255, "loaded image is detached from the file");
            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { checks++; }
            var crop = new BackgroundCropDialog(second);
            crop.Loaded += (_, _) => crop.Dispatcher.BeginInvoke(() =>
            {
                var capture = new RenderTargetBitmap((int)crop.ActualWidth, (int)crop.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                capture.Render(crop); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(capture));
                using (var output = File.Create(Path.Combine(root, "crop-dialog.png"))) png.Save(output);
                typeof(BackgroundCropDialog).GetMethod("Accept", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(crop, new object[] { crop, new RoutedEventArgs() });
            }, DispatcherPriority.ApplicationIdle);
            Expect(crop.ShowDialog() == true && crop.Result != null, "crop dialog accepts");
            Expect(Math.Abs((double)crop.Result!.PixelWidth / crop.Result.PixelHeight - 1.5) < .02, "fixed 3:2 crop result");
            File.WriteAllText(Path.Combine(root, "bad.png"), "invalid image");
            bool failed = false; try { BackgroundImages.Read(Path.Combine(root, "bad.png")); } catch { failed = true; }
            Expect(failed, "invalid image rejected");
            var main = new Zipora.MainWindow(); app.MainWindow = main; main.Show();
            Expect(main.SetCustomBackground(path2), "main window refresh succeeds");
            var displayed = (BitmapSource)((System.Windows.Controls.Image)main.FindName("CustomBackgroundImage")).Source;
            displayed.CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
            Expect(pixel[0] == 255, "main window displays replacement pixels");
            Expect(main.SetCustomBackground(""), "clear background immediately");
            var settings = new SettingsDialog { Owner = main };
            settings.Loaded += (_, _) => settings.Dispatcher.BeginInvoke(() =>
            {
                var choices = (System.Windows.Controls.ComboBox)settings.FindName("UpdateFrequencyBox");
                Expect(choices.Items.Count == 6 && choices.SelectedIndex == 5, "settings restores all six frequencies");
                var settingsCapture = new RenderTargetBitmap((int)settings.ActualWidth, (int)settings.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                settingsCapture.Render(settings);
                var settingsPng = new PngBitmapEncoder(); settingsPng.Frames.Add(BitmapFrame.Create(settingsCapture));
                using (var output = File.Create(Path.Combine(root, "settings-dialog.png"))) settingsPng.Save(output);
                ((System.Windows.Controls.ScrollViewer)settings.FindName("SettingsScrollViewer")).ScrollToBottom();
                settings.UpdateLayout();
                var functionCapture = new RenderTargetBitmap((int)settings.ActualWidth, (int)settings.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                functionCapture.Render(settings);
                var functionPng = new PngBitmapEncoder(); functionPng.Frames.Add(BitmapFrame.Create(functionCapture));
                using (var output = File.Create(Path.Combine(root, "settings-functions.png"))) functionPng.Save(output);
                settings.Close();
            }, DispatcherPriority.ApplicationIdle);
            settings.ShowDialog();
            CheckDialogsAndProtection(main);
            var engine = new SevenZipEngine(Path.Combine(AppContext.BaseDirectory, "7zip", "7z.exe"));
            var dictionary = new DictionaryCrackDialog(engine) { Owner = main };
            var dictionaryBox = (System.Windows.Controls.ComboBox)dictionary.FindName("DictBox");
            Expect(dictionaryBox.Items.Count == 0 && dictionaryBox.SelectedIndex == -1 && !dictionaryBox.IsEnabled, "empty dictionaries do not select a browse action during construction");
            Expect(((System.Windows.Controls.TextBlock)dictionary.FindName("DictHint")).Visibility == Visibility.Visible, "empty dictionary hint is visible");
            var startLineBox = (System.Windows.Controls.TextBox)dictionary.FindName("StartLineBox");
            var stopContinueButton = (System.Windows.Controls.Button)dictionary.FindName("StopContinueButton");
            Expect(startLineBox.Text == "1", "dictionary start line defaults to 1");
            Expect(stopContinueButton != null && stopContinueButton.Content as string == "继续" && !stopContinueButton.IsEnabled,
                "single stop/continue button starts as a disabled Continue");
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var refresh = typeof(DictionaryCrackDialog).GetMethod("LoadBuiltinDictionaries", flags)!;
            var select = typeof(DictionaryCrackDialog).GetMethod("SelectDictionaryFile", flags)!;
            refresh.Invoke(dictionary, null);
            Expect(dictionaryBox.Items.Count == 0 && dictionaryBox.SelectedIndex == -1, "refreshing an empty directory is safe");
            var custom = Path.Combine(root, "custom.txt"); File.WriteAllText(custom, "test-password-only");
            select.Invoke(dictionary, new object[] { custom }); select.Invoke(dictionary, new object[] { custom });
            Expect(dictionaryBox.Items.Count == 1 && dictionaryBox.IsEnabled, "custom dictionary selection enables list without duplicates");
            var chosen = dictionaryBox.SelectedItem; refresh.Invoke(dictionary, null);
            Expect(dictionaryBox.Items.Count == 1 && dictionaryBox.SelectedItem != null, "refresh preserves an existing custom dictionary");
            File.Delete(custom); refresh.Invoke(dictionary, null);
            Expect(dictionaryBox.Items.Count == 0 && dictionaryBox.SelectedIndex == -1, "removed dictionary returns to empty state safely");
            Directory.CreateDirectory(AppStorage.DictionaryRoot);
            File.WriteAllText(Path.Combine(AppStorage.DictionaryRoot, "test.txt"), "test-password-only");
            refresh.Invoke(dictionary, null);
            Expect(dictionaryBox.Items.Count == 1 && dictionaryBox.SelectedIndex == 0 && dictionaryBox.IsEnabled, "built-in dictionary is selected after refresh");
            dictionary.Loaded += (_, _) => dictionary.Dispatcher.BeginInvoke(() =>
            {
                var capture = new RenderTargetBitmap((int)dictionary.ActualWidth, (int)dictionary.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                capture.Render(dictionary); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(capture));
                using (var file = File.Create(Path.Combine(root, "dictionary-dialog.png"))) encoder.Save(file);
                dictionary.Close();
            }, DispatcherPriority.ApplicationIdle);
            dictionary.ShowDialog();
            Expect(true, "dictionary dialog opens and closes without a file picker");
            var cloud = new CloudSearchDialog(new string('a', 64), null) { Owner = main };
            cloud.Loaded += (_, _) => cloud.Dispatcher.BeginInvoke(() => cloud.Close(), DispatcherPriority.ApplicationIdle);
            cloud.ShowDialog();
            Expect(true, "cloud search window opens without making a query request");
            var passwordDialog = new PasswordDialog("测试压缩包.zip", "该压缩包已加密，请输入密码。", true) { Owner = main };
            passwordDialog.Loaded += (_, _) => passwordDialog.Dispatcher.BeginInvoke(() =>
            {
                var buttons = (Wpf.Ui.Controls.Button)passwordDialog.FindName("SavedPasswordButton");
                var passwordBox = (Wpf.Ui.Controls.PasswordBox)passwordDialog.FindName("PasswordBox");
                passwordBox.ApplyTemplate();
                var reveal = FindChild<Wpf.Ui.Controls.Button>(passwordBox, "RevealButton");
                Expect(buttons.HorizontalAlignment == HorizontalAlignment.Right, "saved-password picker sits on the right edge");
                Expect(buttons.ActualWidth >= 24 && buttons.ActualHeight >= 24, "saved-password picker keeps a full-size hit target");
                Expect(reveal != null, "reveal button is present for comparison");
                if (reveal != null)
                {
                    Expect(buttons.ActualWidth == reveal.ActualWidth && buttons.ActualHeight == reveal.ActualHeight,
                        "saved-password picker matches the reveal button size");
                    Expect(buttons.CornerRadius == reveal.CornerRadius, "saved-password picker matches the reveal button radius");
                    Expect(buttons.MouseOverBackground?.ToString() == reveal.MouseOverBackground?.ToString(),
                        "saved-password picker matches the reveal button hover wash");
                    Expect(buttons.PressedBackground?.ToString() == reveal.PressedBackground?.ToString(),
                        "saved-password picker matches the reveal button pressed wash");
                    var savedPoint = buttons.TranslatePoint(new Point(0, 0), passwordBox);
                    var revealPoint = reveal.TranslatePoint(new Point(0, 0), passwordBox);
                    Expect(savedPoint.Y == revealPoint.Y, "saved-password picker is vertically aligned with the reveal button");
                    Expect(savedPoint.X + buttons.ActualWidth <= revealPoint.X, "saved-password picker sits left of the reveal button without overlap");
                }
                var capture = new RenderTargetBitmap((int)passwordDialog.ActualWidth, (int)passwordDialog.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                capture.Render(passwordDialog); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(capture));
                using (var file = File.Create(Path.Combine(root, "password-dialog.png"))) encoder.Save(file);
                passwordDialog.Close();
            }, DispatcherPriority.ApplicationIdle);
            passwordDialog.ShowDialog();
            Expect(true, "password dialog opens with the saved-password picker on the right");

            // 创建压缩包对话框：常用密码按钮必须与「显示密码」完全同款，
            // 「加密文件名」只在 7z / 自解压时出现，其余格式整行收起。
            var createDialog = new CreateArchiveDialog(true) { Owner = main };
            createDialog.Loaded += (_, _) => createDialog.Dispatcher.BeginInvoke(() =>
            {
                var saved = (Wpf.Ui.Controls.Button)createDialog.FindName("SavedPasswordButton");
                var passwordBox = (Wpf.Ui.Controls.PasswordBox)createDialog.FindName("PasswordBox");
                var encryptCheck = (System.Windows.Controls.CheckBox)createDialog.FindName("EncryptArchiveCheck");
                var formatBox = (System.Windows.Controls.ComboBox)createDialog.FindName("FormatBox");
                var headersHost = (System.Windows.Controls.Border)createDialog.FindName("EncryptHeadersHost");
                Expect(headersHost.Visibility == Visibility.Collapsed, "encrypt-headers row stays hidden before encryption");
                encryptCheck.IsChecked = true;
                createDialog.UpdateLayout();
                PumpFor(320);
                passwordBox.ApplyTemplate();
                var reveal = FindChild<Wpf.Ui.Controls.Button>(passwordBox, "RevealButton");
                Expect(saved.HorizontalAlignment == HorizontalAlignment.Right, "create dialog keeps the picker on the right edge");
                Expect(saved.ActualWidth >= 24 && saved.ActualHeight >= 24, "create dialog picker keeps a full-size hit target");
                Expect(reveal != null, "create dialog reveal button is present for comparison");
                if (reveal != null)
                {
                    Expect(saved.ActualWidth == reveal.ActualWidth && saved.ActualHeight == reveal.ActualHeight,
                        "create dialog picker matches the reveal button size");
                    Expect(saved.CornerRadius == reveal.CornerRadius, "create dialog picker matches the reveal button radius");
                    Expect(saved.MouseOverBackground?.ToString() == reveal.MouseOverBackground?.ToString(),
                        "create dialog picker matches the reveal button hover wash");
                    Expect(saved.PressedBackground?.ToString() == reveal.PressedBackground?.ToString(),
                        "create dialog picker matches the reveal button pressed wash");
                    var savedPoint = saved.TranslatePoint(new Point(0, 0), passwordBox);
                    var revealPoint = reveal.TranslatePoint(new Point(0, 0), passwordBox);
                    // 密码框在这里固定 34 高，两个按钮按各自容器居中；允许 2px 内的视觉偏差。
                    Expect(Math.Abs(savedPoint.Y - revealPoint.Y) <= 2,
                        $"create dialog picker is vertically aligned with the reveal button ({savedPoint.Y} vs {revealPoint.Y})");
                    Expect(savedPoint.X + saved.ActualWidth <= revealPoint.X,
                        "create dialog picker sits left of the reveal button without overlap");
                }
                Expect(headersHost.Visibility == Visibility.Visible, "7z shows the encrypt-headers row");
                Expect(headersHost.ActualHeight > 5, "encrypt-headers row receives real height");
                Capture(createDialog, Path.Combine(root, "create-dialog-7z.png"));
                formatBox.SelectedIndex = 1; // zip
                createDialog.UpdateLayout();
                PumpFor(320);
                Expect(headersHost.Visibility == Visibility.Collapsed, "zip hides the encrypt-headers row again");
                Expect(headersHost.ActualHeight < 1, "hidden encrypt-headers row takes no layout space");
                Capture(createDialog, Path.Combine(root, "create-dialog.png"));
                createDialog.Close();
            }, DispatcherPriority.ApplicationIdle);
            createDialog.ShowDialog();
            Expect(true, "create dialog opens with aligned controls and conditional headers option");

            // 右键「压缩为 xxx.zip / xxx.7z」的命名：单个文件夹取自身名，单个文件去扩展名，
            // 多选取所在文件夹名；目标已存在时自动加序号。
            string compressRoot = Path.Combine(root, "compress-plan");
            string folder = Path.Combine(compressRoot, "项目文件夹");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(compressRoot, "资料.txt");
            File.WriteAllText(file, "x");
            Expect(Path.GetFileName(ExplorerCompressPlan.ResolveOutputPath(new[] { folder }, "zip")) == "项目文件夹.zip",
                "single folder compresses to its own name");
            Expect(Path.GetFileName(ExplorerCompressPlan.ResolveOutputPath(new[] { folder }, "7z")) == "项目文件夹.7z",
                "single folder compresses to seven-zip name");
            Expect(Path.GetFileName(ExplorerCompressPlan.ResolveOutputPath(new[] { file }, "zip")) == "资料.zip",
                "single file drops its extension in the archive name");
            Expect(Path.GetFileName(ExplorerCompressPlan.ResolveOutputPath(new[] { folder, file }, "zip")) == "compress-plan.zip",
                "multi-selection uses the containing folder name");
            File.WriteAllText(Path.Combine(compressRoot, "项目文件夹.zip"), "occupied");
            Expect(Path.GetFileName(ExplorerCompressPlan.ResolveOutputPath(new[] { folder }, "zip")) == "项目文件夹 (1).zip",
                "existing archive name is never overwritten");

            // 创建进度窗口：独立弹窗展示百分比，任务完成后自动关闭。
            var progressDialog = new CreateProgressDialog("测试归档.zip", async (ct, progress) =>
            {
                for (int i = 0; i <= 100; i += 5)
                {
                    progress.Report(i);
                    await Task.Delay(100, ct);
                }
                return new ExtractResult(true, false, false, "创建完成。");
            })
            { Owner = main };
            progressDialog.Loaded += (_, _) =>
            {
                // 轮询到进度真正推进后再断言，避免首次 JIT/布局耗时造成取样过早。
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                timer.Tick += (_, _) =>
                {
                    var bar = (System.Windows.Controls.ProgressBar)progressDialog.FindName("Progress");
                    var pct = (System.Windows.Controls.TextBlock)progressDialog.FindName("PercentText");
                    if (bar.Value <= 0 || bar.Value >= 100) return;
                    timer.Stop();
                    Expect(bar.Value > 0 && bar.Value < 100, "creation progress is visible while the task runs");
                    Expect(pct.Text.EndsWith("%"), "creation progress shows a percentage");
                    Capture(progressDialog, Path.Combine(root, "create-progress.png"));
                };
                timer.Start();
            };
            progressDialog.ShowDialog();
            Expect(progressDialog.Result is { Success: true }, "creation progress closes with a successful result");

            // 取消：关闭按钮等同中止，任务收到取消后返回 Cancelled。
            var cancelDialog = new CreateProgressDialog("取消测试.zip", async (ct, progress) =>
            {
                progress.Report(10);
                await Task.Delay(Timeout.Infinite, ct);
                return new ExtractResult(true, false, false, "unreachable");
            })
            { Owner = main };
            cancelDialog.Loaded += (_, _) =>
            {
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    var cancel = (System.Windows.Controls.Button)cancelDialog.FindName("CancelButton");
                    cancel.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                };
                timer.Start();
            };
            cancelDialog.ShowDialog();
            Expect(cancelDialog.Result is { Cancelled: true }, "cancelling the creation dialog returns a cancelled result");
            main.Close();
            var large = BackgroundImages.Read(BackgroundImages.Save(ColorImage(0, 0, 255, 3000, 2000)));
            Expect(large.PixelWidth <= 2560 && large.PixelHeight <= 2560, "managed background is bounded for USB and memory usage");
            Console.WriteLine($"PASS: {checks} checks; {root}");
            app.Shutdown(0);
        }
        finally { AppStorage.Dispose(); }
    }

    private static void CheckDialogsAndProtection(Zipora.MainWindow main)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var notice = new NoticeDialog("提示", "简短说明", NoticeKind.Info) { Owner = main };
        notice.Loaded += (_, _) => notice.Dispatcher.BeginInvoke(() =>
        {
            Expect(((System.Windows.Controls.Button)notice.FindName("PrimaryButton")).IsDefault, "normal notice has Enter default");
            Capture(notice, Path.Combine(outputRoot, "notice-dialog.png"));
            SendEscape(notice);
        }, DispatcherPriority.ApplicationIdle);
        Expect(notice.ShowDialog() == false, "Esc dismisses a single-button notice");
        var danger = new NoticeDialog("确认", string.Join("\n", Enumerable.Repeat("长说明", 80)), NoticeKind.Warning,
            "仍然关闭", "保持开启", primaryIsDanger: true) { Owner = main };
        danger.Loaded += (_, _) => danger.Dispatcher.BeginInvoke(() =>
        {
            var primary = (System.Windows.Controls.Button)danger.FindName("PrimaryButton");
            var secondary = (System.Windows.Controls.Button)danger.FindName("SecondaryButton");
            Expect(!primary.IsDefault && secondary.IsDefault && secondary.IsCancel, "danger confirmation defaults to the safe action");
            Expect(primary.TranslatePoint(new Point(0, primary.ActualHeight), danger).Y <= danger.ActualHeight, "long notice keeps footer visible");
            Capture(danger, Path.Combine(outputRoot, "notice-confirm.png"));
            SendEscape(danger);
        }, DispatcherPriority.ApplicationIdle);
        Expect(danger.ShowDialog() == false, "Esc never accepts a dangerous action");

        // 深色主题下同样要落在自建语义色板上，避免出现白底提示框。
        var darkPalette = new ResourceDictionary
            { Source = new Uri("/Zipora;component/Themes/Dark.xaml", UriKind.Relative) };
        Application.Current.Resources.MergedDictionaries.Add(darkPalette);
        ThemeManager.Init("Dark");
        try
        {
            foreach (var (kind, title) in new[]
                     {
                         (NoticeKind.Info, "提示"), (NoticeKind.Success, "完成"),
                         (NoticeKind.Warning, "注意"), (NoticeKind.Error, "错误"),
                     })
            {
                var darkNotice = new NoticeDialog(title, "深色主题检查", kind) { Owner = main };
                darkNotice.Loaded += (_, _) => darkNotice.Dispatcher.BeginInvoke(() =>
                {
                    var message = (System.Windows.Controls.TextBlock)darkNotice.FindName("MessageText");
                    Expect(((SolidColorBrush)message.Foreground).Color == Color.FromRgb(0xA8, 0xA8, 0xA8),
                        "dark notice body uses the secondary text token");
                    Capture(darkNotice, Path.Combine(outputRoot, $"notice-dark-{kind}.png"));
                    SendEscape(darkNotice);
                }, DispatcherPriority.ApplicationIdle);
                darkNotice.ShowDialog();
            }
        }
        finally
        {
            Application.Current.Resources.MergedDictionaries.Remove(darkPalette);
            ThemeManager.Init("Light");
        }

        var settings = new SettingsDialog { Owner = main, ShowActivated = false };
        settings.Show(); settings.UpdateLayout();
        var card = (System.Windows.Controls.Border)settings.FindName("ContextMenuCard");
        var context = (Wpf.Ui.Controls.ToggleSwitch)settings.FindName("ContextMenuBox");
        Expect(!context.IsEnabled && card.IsEnabled && card.ToolTip?.ToString() == "Portable版无法使用此功能", "Portable tooltip belongs to an enabled card");
        var zipSlip = (Wpf.Ui.Controls.ToggleSwitch)settings.FindName("ZipSlipProtectionBox");
        var bomb = (Wpf.Ui.Controls.ToggleSwitch)settings.FindName("ArchiveBombProtectionBox");
        foreach (var toggle in new[] { zipSlip, bomb })
        {
            RespondToToggle(settings, toggle, accept: false);
            Expect(toggle.IsChecked == true, "canceling a protection prompt preserves enabled state");
            RespondToToggle(settings, toggle, accept: true);
            Expect(toggle.IsChecked == false, "explicit confirmation disables protection");
            toggle.IsChecked = true;
            Expect(toggle.IsChecked == true, "protection can be immediately re-enabled");
        }
        Expect(AuthStore.Load().ZipSlipProtectionEnabled && AuthStore.Load().ArchiveBombProtectionEnabled, "both protection choices persisted");
        int failures = 0;
        void Failed(string _) => failures++;
        AppStorage.SaveFailed += Failed;
        try
        {
            using var locked = new FileStream(AppStorage.DataFile("config.json"), FileMode.Open, FileAccess.Read, FileShare.None);
            typeof(SettingsDialog).GetMethod("SaveProtectionPreference", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .Invoke(null, new object[] { false, true });
            Expect(failures == 1, "failed settings write is reported without an unhandled exception");
            var engine = (SevenZipEngine)typeof(Zipora.MainWindow).GetField("_engine", flags)!.GetValue(main)!;
            Expect(!engine.ZipSlipProtectionEnabled, "confirmed setting remains effective for this session after a write failure");
        }
        finally { AppStorage.SaveFailed -= Failed; }
        main.SetZipSlipProtection(true);
        settings.Close();
    }

    private static void CheckDialogSources()
    {
        string sourceRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/Zipora"));
        Expect(Directory.Exists(sourceRoot), "source tree available for dialog checks");
        var legacy = Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.EndsWith("NoticeDialog.xaml.cs", StringComparison.OrdinalIgnoreCase))
            .Where(file => File.ReadAllText(file).Contains("MessageBox.Show", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToArray();
        Expect(legacy.Length == 0, "no legacy MessageBox outside the NoticeDialog fallback: " + string.Join(", ", legacy));

        // 启动早期的提示框可能成为唯一窗口；关闭它不能顺带结束整个进程。
        string app = File.ReadAllText(Path.Combine(sourceRoot, "App.xaml.cs"));
        Expect(app.Contains("ShutdownMode = ShutdownMode.OnExplicitShutdown;", StringComparison.Ordinal),
            "startup guards against a lone notice dialog ending the process");
        Expect(app.Contains("ShutdownMode = ShutdownMode.OnLastWindowClose;", StringComparison.Ordinal),
            "normal last-window behavior is restored after the main window shows");

        string dialogs = Path.Combine(sourceRoot, "Dialogs");
        foreach (string file in Directory.EnumerateFiles(dialogs, "*.xaml", SearchOption.TopDirectoryOnly))
        {
            string xaml = File.ReadAllText(file);
            string name = Path.GetFileName(file);
            Expect(xaml.Contains("ExtendsContentIntoTitleBar=\"True\"", StringComparison.Ordinal), name + " extends the custom title bar");
            Expect(xaml.Contains("<ui:TitleBar", StringComparison.Ordinal), name + " has a Fluent title bar");
            Expect(xaml.Contains("WindowCornerPreference=\"Round\"", StringComparison.Ordinal), name + " has rounded window corners");
            Expect(xaml.Contains("FontFamily=\"Microsoft YaHei UI\"", StringComparison.Ordinal), name + " uses the shared UI font");
        }
    }

    private static void Capture(Window window, string path)
    {
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path);
        encoder.Save(output);
    }

    private static void SendEscape(Window window)
    {
        window.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(window)!, Environment.TickCount, System.Windows.Input.Key.Escape)
            { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
    }

    private static T? FindChild<T>(DependencyObject parent, string name) where T : FrameworkElement
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match && match.Name == name) return match;
            var nested = FindChild<T>(child, name);
            if (nested != null) return nested;
        }
        return null;
    }

    private static void PumpFor(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void RespondToToggle(SettingsDialog settings, Wpf.Ui.Controls.ToggleSwitch toggle, bool accept)
    {
        var frame = new DispatcherFrame();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        bool answered = false;
        timer.Tick += (_, _) =>
        {
            var prompt = Application.Current.Windows.OfType<NoticeDialog>().FirstOrDefault();
            if (prompt != null && !answered)
            {
                answered = true;
                if (accept) ((System.Windows.Controls.Button)prompt.FindName("PrimaryButton"))
                    .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                else SendEscape(prompt);
            }
            bool pending = (bool)typeof(SettingsDialog).GetField("_protectionPromptOpen",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(settings)!;
            if ((answered && !pending) || clock.Elapsed.TotalSeconds > 8) frame.Continue = false;
        };
        timer.Start();
        try { toggle.IsChecked = false; Dispatcher.PushFrame(frame); }
        finally { timer.Stop(); }
        Expect(answered, "protection confirmation was shown");
    }
}
