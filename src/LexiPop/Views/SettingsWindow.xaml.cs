using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using LexiPop.Interop;
using LexiPop.Services;

namespace LexiPop.Views;

/// <summary>
/// 设置窗口。保存后写回 settings.json，并通过 SettingsApplied 通知 App 重新应用。
/// </summary>
public partial class SettingsWindow : Window
{
    public event Action? SettingsApplied;

    private readonly string _originalThemeId;
    private string? _editingThemeId;
    private bool _loading;
    private bool _savedSettings;
    private CancellationTokenSource? _modelFetchCancellation;
    private CancellationTokenSource? _modelTestCancellation;
    private readonly DependencyPropertyDescriptor? _modelTextDescriptor;

    public SettingsWindow()
    {
        InitializeComponent();
        ApiKeyBox.TextChanged += OnModelTestInputChanged;
        EndpointBox.TextChanged += OnModelTestInputChanged;
        _modelTextDescriptor = DependencyPropertyDescriptor.FromProperty(
            ComboBox.TextProperty, typeof(ComboBox));
        _modelTextDescriptor?.AddValueChanged(ModelCombo, OnModelTestInputChanged);
        _originalThemeId = ThemeService.Current.Id;
        SourceInitialized += OnSourceInitialized;
        Activated += OnWindowActivated;
        Closed += OnWindowClosed;
        LoadSettings();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        ApplyWindowMaterial(hwnd);

        var corner = NativeMethods.DWMWCP_ROUND;
        NativeMethods.DwmSetWindowAttribute(
            hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

        ThemeService.Changed += OnThemeServiceChanged;
    }

    /// <summary>主题变化：重新应用窗口材质（与主窗口逻辑一致）。</summary>
    private void OnThemeServiceChanged()
    {
        ApplyWindowMaterial(new WindowInteropHelper(this).Handle);
    }

    /// <summary>窗口透明由 XAML 的 AllowsTransparency 控制；这里只做 Acrylic 增强尝试。</summary>
    private void ApplyWindowMaterial(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;

        if (ThemeService.Current.IsGlass)
        {
            var color = (System.Windows.Media.Color)
                System.Windows.Media.ColorConverter.ConvertFromString(ThemeService.Current.GlassSurface);
            var tint = (uint)color.A << 24 | (uint)color.B << 16 |
                       (uint)color.G << 8 | color.R;
            WindowEffects.TryEnableAcrylic(hwnd, tint);
        }
        else
        {
            WindowEffects.Disable(hwnd);
        }
    }

    private void LoadSettings()
    {
        _loading = true;
        var settings = AppSettings.Load();

        AutoStartCheck.IsChecked = AutoStart.IsEnabled();
        TranslateHotkeyBox.Text = settings.HotkeyTranslate;
        RecallHotkeyBox.Text = settings.HotkeyRecall;

        ProviderCombo.ItemsSource = ModelProviders.All;
        ProviderCombo.DisplayMemberPath = "Name";
        ProviderCombo.SelectedItem = ModelProviders.Find(settings.ProviderId);
        ApiKeyBox.Text = settings.ApiKey;
        EndpointBox.Text = settings.Endpoint;
        ModelListEndpointBox.Text = settings.ModelListEndpoint;
        ModelCombo.Text = settings.Model;

        EnableTranslationCheck.IsChecked = settings.EnableTranslation;
        ShowSelectionButtonCheck.IsChecked = settings.ShowSelectionButton;
        AutoPronounceCheck.IsChecked = settings.AutoPronounceWord;

        var count = LookupService.Instance.DictionaryCount;
        DictInfo.Text = count > 0
            ? $"词库：{count:N0} 条"
            : "词库：未加载（dict.bin 不存在）";
        RefreshCacheInfo();
        RefreshDiagnostics();

        RefreshThemes();
        ThemeCombo.SelectedItem =
            ThemeService.AvailableThemes().FirstOrDefault(p => p.Id == settings.ThemeId)
            ?? ThemeService.Presets[0];
        _loading = false;
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        RefreshCacheInfo();
        RefreshDiagnostics();
    }

    private void RefreshDiagnostics()
    {
        var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "未知";
        var exe = Environment.ProcessPath ?? "无法获取";
        var status = (Application.Current as App)?.GetDiagnosticStatus();
        VersionInfo.Text = $"运行版本：{version}";
        RuntimeSummaryInfo.Text = status is null ? "运行状态：无法获取" :
            status.Value.Tray && status.Value.MouseHook &&
            status.Value.TranslateHotkey && status.Value.RecallHotkey
                ? "运行状态：托盘、鼠标钩子和快捷键正常"
                : "运行状态：部分功能不可用，请查看详细诊断";
        ExePathInfo.Text = $"运行文件：{exe}";
        RuntimeInfo.Text = status is null ? "运行状态：无法获取" :
            $"托盘：{State(status.Value.Tray)} · 鼠标钩子：{State(status.Value.MouseHook)}{Environment.NewLine}" +
            $"划词热键：{State(status.Value.TranslateHotkey)} · 结果热键：{State(status.Value.RecallHotkey)}";
        CaptureInfo.Text = $"上次取词：{status?.LastCapture ?? "未知"}";
    }

    private static string State(bool value) => value ? "正常" : "不可用";

    private void OnRefreshDiagnostics(object sender, RoutedEventArgs e)
    {
        RefreshDiagnostics();
        RefreshCacheInfo();
    }

    private void OnToggleDiagnostics(object sender, RoutedEventArgs e)
    {
        var showing = DiagnosticDetails.Visibility != Visibility.Visible;
        DiagnosticDetails.Visibility = showing ? Visibility.Visible : Visibility.Collapsed;
        DiagnosticDetailsToggle.Content = showing ? "收起详细诊断" : "查看详细诊断";
    }

    private async void OnTestModel(object sender, RoutedEventArgs e)
    {
        var endpoint = EndpointBox.Text.Trim();
        var model = ModelCombo.Text.Trim();
        if (!ModelProviders.IsValidEndpoint(endpoint) || model.Length == 0)
        {
            ModelTestStatus.Text = "请先填写完整的聊天接口网址和模型 ID。";
            return;
        }

        var provider = (ProviderCombo.SelectedItem as ModelProvider)?.Id ?? "custom";
        var saved = AppSettings.Load();
        var enteredKey = ApiKeyBox.Text.Trim();
        var key = enteredKey;
        if (key.Length == 0 && provider == saved.ProviderId)
            key = saved.ResolveApiKey();

        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        _modelTestCancellation = cancellation;
        TestModelButton.IsEnabled = false;
        ModelTestStatus.Text = "正在发送测试请求…";

        bool IsCurrentRequest() =>
            ReferenceEquals(_modelTestCancellation, cancellation) &&
            provider == ((ProviderCombo.SelectedItem as ModelProvider)?.Id ?? "custom") &&
            endpoint == EndpointBox.Text.Trim() &&
            model == ModelCombo.Text.Trim() &&
            enteredKey == ApiKeyBox.Text.Trim();

        try
        {
            var translator = new ChatTranslator(provider, key, model, endpoint);
            await translator.TranslateAsync("hello", cancellation.Token);
            if (!IsCurrentRequest()) return;
            ModelTestStatus.Text = "模型连接正常，已收到文本回复。";
        }
        catch (OperationCanceledException) when (!IsCurrentRequest())
        {
            // 配置变化或窗口关闭已使本次测试失效。
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            ModelTestStatus.Text = "模型测试超时（20 秒）。";
        }
        catch (Exception ex)
        {
            if (IsCurrentRequest())
                ModelTestStatus.Text = "模型测试失败：" + ModelErrorMessage.From(ex);
        }
        finally
        {
            if (ReferenceEquals(_modelTestCancellation, cancellation))
            {
                _modelTestCancellation = null;
                TestModelButton.IsEnabled = true;
            }
        }
    }

    private void OnModelTestInputChanged(object? sender, EventArgs e)
    {
        if (_loading || !IsInitialized) return;
        InvalidateModelTest();
    }

    private void InvalidateModelTest()
    {
        var hadTest = _modelTestCancellation is not null || ModelTestStatus.Text.Length > 0;
        CancelModelTest();
        if (hadTest) ModelTestStatus.Text = "配置已更改，请重新测试模型连接。";
    }

    private void CancelModelTest()
    {
        var cancellation = _modelTestCancellation;
        _modelTestCancellation = null;
        cancellation?.Cancel();
        TestModelButton.IsEnabled = true;
    }

    private async void OnTestSpeech(object sender, RoutedEventArgs e)
    {
        TestSpeechButton.IsEnabled = false;
        DiagnosticTestStatus.Text = "正在试听…";
        try
        {
            DiagnosticTestStatus.Text = await SpeechService.TestSpeakAsync()
                ? "SAPI 已完成发音调用；如未听到声音，请检查系统音量和输出设备。"
                : "发音不可用，请检查 Windows 语音组件。";
        }
        finally
        {
            TestSpeechButton.IsEnabled = true;
        }
    }

    private void OnCopyDiagnostics(object sender, RoutedEventArgs e)
    {
        RefreshDiagnostics();
        RefreshCacheInfo();
        var settings = AppSettings.Load();
        var stats = LookupService.Instance.GetTranslationCacheStatistics();
        var report = string.Join(Environment.NewLine,
            "LexiPop 诊断信息",
            VersionInfo.Text, ExePathInfo.Text, RuntimeInfo.Text, CaptureInfo.Text,
            DictInfo.Text,
            $"翻译缓存：{stats.Count} 条，{FormatFileSize(stats.FileBytes)}",
            $"模型提供方：{settings.ProviderId}；模型：{settings.Model}；已配置 Key：{!string.IsNullOrWhiteSpace(settings.ResolveApiKey())}",
            $"长句翻译：{(LookupService.Instance.HasTranslator ? "可用" : "未配置或已关闭")}",
            $"日志路径：{App.LogPath}");
        try
        {
            Clipboard.SetText(report);
            CopyDiagnosticsStatus.Text = "诊断信息已复制；不包含 API Key、选中文本或日志内容。";
        }
        catch (Exception)
        {
            CopyDiagnosticsStatus.Text = "复制失败：系统剪贴板暂时不可用。";
        }
    }

    private void RefreshCacheInfo()
    {
        var stats = LookupService.Instance.GetTranslationCacheStatistics();
        CacheInfo.Text = $"翻译缓存：{stats.Count:N0} 条 · 文件大小 {FormatFileSize(stats.FileBytes)}";
        CachePathInfo.Text = $"缓存文件：{stats.FilePath}";
    }

    private static string FormatFileSize(long? bytes)
    {
        if (bytes is null) return "无法读取";
        if (bytes < 1024) return $"{bytes:N0} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024d:0.0} KB";
        return $"{bytes / (1024d * 1024):0.0} MB";
    }

    private void RefreshThemes()
    {
        ThemeCombo.ItemsSource = ThemeService.AvailableThemes();
        ThemeCombo.DisplayMemberPath = "Name";
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && ThemeCombo.SelectedItem is ThemePreset preset)
        {
            ThemeService.Apply(preset.Id);
        }
    }

    private void OnNewTheme(object sender, RoutedEventArgs e)
    {
        var source = ThemeCombo.SelectedItem as ThemePreset ?? ThemeService.Presets[0];
        _editingThemeId = null;
        ThemeCssBox.Text = CustomThemeService.CreateTemplate(source);
        ThemeEditor.Visibility = Visibility.Visible;
        ThemeCssBox.Focus();
    }

    private void OnEditTheme(object sender, RoutedEventArgs e)
    {
        if (ThemeCombo.SelectedItem is not ThemePreset { Id: var id } ||
            !id.StartsWith("custom-", StringComparison.Ordinal))
        {
            MessageBox.Show(this, "内置主题不可修改；可以先点「新建主题」复制当前配色。",
                "LexiPop", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _editingThemeId = id;
        ThemeCssBox.Text = CustomThemeService.ReadCss(id) ?? string.Empty;
        ThemeEditor.Visibility = Visibility.Visible;
        ThemeCssBox.Focus();
    }

    private void OnSaveTheme(object sender, RoutedEventArgs e) => SaveTheme();

    private bool SaveTheme()
    {
        if (!CustomThemeService.TrySave(ThemeCssBox.Text, _editingThemeId,
                out var theme, out var error))
        {
            MessageBox.Show(this, error, "CSS 主题", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        _editingThemeId = theme!.Id;
        RefreshThemes();
        ThemeCombo.SelectedItem = ThemeService.AvailableThemes().First(p => p.Id == theme.Id);
        ThemeService.Apply(theme.Id);
        ThemeStatus.Text = $"主题已保存：{CustomThemeService.DirectoryPath}";
        return true;
    }

    private void OnCloseThemeEditor(object sender, RoutedEventArgs e) =>
        ThemeEditor.Visibility = Visibility.Collapsed;

    private void OnProviderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ProviderCombo.SelectedItem is not ModelProvider provider) return;
        CancelModelFetch();
        InvalidateModelTest();
        EndpointBox.Text = provider.ChatEndpoint;
        ModelListEndpointBox.Text = provider.ModelsEndpoint;
        ModelCombo.ItemsSource = null;
        ModelCombo.Text = string.Empty;
        ApiKeyBox.Text = string.Empty;
        ModelFetchStatus.Text = provider.Id == "custom"
            ? "请填写兼容 Chat Completions 的接口和模型列表网址。"
            : "需要时输入该提供方的 API Key，再抓取模型。";
    }

    private void OnModelListInputChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || !IsInitialized || _modelFetchCancellation is null) return;
        CancelModelFetch();
        ModelFetchStatus.Text = "配置已更改，请重新抓取模型。";
    }

    private void CancelModelFetch()
    {
        var cancellation = _modelFetchCancellation;
        _modelFetchCancellation = null;
        cancellation?.Cancel();
        FetchModelsButton.IsEnabled = true;
    }

    private async void OnFetchModels(object sender, RoutedEventArgs e)
    {
        using var cancellation = new CancellationTokenSource();
        _modelFetchCancellation = cancellation;
        FetchModelsButton.IsEnabled = false;
        ModelFetchStatus.Text = "正在抓取模型…";
        try
        {
            var key = ApiKeyBox.Text.Trim();
            var selectedProvider = (ProviderCombo.SelectedItem as ModelProvider)?.Id;
            var saved = AppSettings.Load();
            if (key.Length == 0 && selectedProvider == saved.ProviderId)
                key = saved.ResolveApiKey();

            var models = await ModelProviders.FetchModelsAsync(
                ModelListEndpointBox.Text.Trim(), key, cancellation.Token);
            if (!ReferenceEquals(_modelFetchCancellation, cancellation)) return;
            var currentModel = ModelCombo.Text.Trim();
            ModelCombo.ItemsSource = models;
            ModelCombo.Text = currentModel;
            ModelFetchStatus.Text = $"已获取 {models.Count} 个模型；请选择支持文本聊天的模型。";
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // 输入变化或窗口关闭已使本次列表失效。
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(_modelFetchCancellation, cancellation))
                ModelFetchStatus.Text = "抓取模型失败：" + ModelErrorMessage.From(ex);
        }
        finally
        {
            if (ReferenceEquals(_modelFetchCancellation, cancellation))
            {
                _modelFetchCancellation = null;
                FetchModelsButton.IsEnabled = true;
            }
        }
    }

    private void OnSelectionHelp(object sender, RoutedEventArgs e) =>
        MessageBox.Show(this,
            "在其他程序中拖选文字，开启按钮时鼠标旁会出现「译」；点击后显示本地词典结果或长句译文。关闭按钮只隐藏这个入口，不影响划词热键。结果小窗快捷键可隐藏小窗，再按一次恢复上次结果。",
            "划词翻译", MessageBoxButton.OK, MessageBoxImage.Information);

    private void OnLongTextHelp(object sender, RoutedEventArgs e) =>
        MessageBox.Show(this,
            "单词优先查本地词典；词典未命中的文本会发送给选定的模型提供方翻译。关闭此项后仍可离线查词，长句不会发送到接口。",
            "长句翻译", MessageBoxButton.OK, MessageBoxImage.Information);

    private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox box) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return;
        }

        var modifiers = Keyboard.Modifiers;
        if (modifiers == ModifierKeys.None) return;

        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");

        parts.Add(key.ToString());
        box.Text = string.Join("+", parts);
        e.Handled = true;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (EnableTranslationCheck.IsChecked == true &&
            !ModelProviders.IsValidEndpoint(EndpointBox.Text.Trim()))
        {
            MessageBox.Show(this, "请填写完整的聊天接口端点网址。", "LexiPop",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (EnableTranslationCheck.IsChecked == true && string.IsNullOrWhiteSpace(ModelCombo.Text))
        {
            MessageBox.Show(this, "启用长句翻译时，请选择或输入模型 ID。", "LexiPop",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var translateHotkey = HotkeyParser.Parse(TranslateHotkeyBox.Text.Trim());
        var recallHotkey = HotkeyParser.Parse(RecallHotkeyBox.Text.Trim());
        if (translateHotkey is null || recallHotkey is null ||
            translateHotkey == recallHotkey)
        {
            MessageBox.Show(this, "请为两个功能分别设置不同的快捷键：至少一个修饰键加一个主键，不能包含多余或无法识别的键名。", "LexiPop",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (ThemeEditor.Visibility == Visibility.Visible && !SaveTheme()) return;

        var settings = AppSettings.Load();

        settings.HotkeyTranslate = TranslateHotkeyBox.Text.Trim();
        settings.HotkeyRecall = RecallHotkeyBox.Text.Trim();
        settings.ProviderId = (ProviderCombo.SelectedItem as ModelProvider)?.Id ?? "deepseek";
        settings.ApiKey = ApiKeyBox.Text.Trim();
        settings.Endpoint = EndpointBox.Text.Trim();
        settings.ModelListEndpoint = ModelListEndpointBox.Text.Trim();
        settings.Model = ModelCombo.Text.Trim();
        settings.EnableTranslation = EnableTranslationCheck.IsChecked == true;
        settings.ShowSelectionButton = ShowSelectionButtonCheck.IsChecked == true;
        settings.AutoPronounceWord = AutoPronounceCheck.IsChecked == true;
        settings.ThemeId = (ThemeCombo.SelectedItem as ThemePreset)?.Id ?? "light";

        if (!AppSettings.TrySave(settings))
        {
            MessageBox.Show(this, "设置保存失败。", "LexiPop", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var wantAutoStart = AutoStartCheck.IsChecked == true;
        if (wantAutoStart != AutoStart.IsEnabled())
        {
            AutoStart.Toggle();
        }

        SettingsApplied?.Invoke();
        _savedSettings = true;
        Close();
    }

    private void OnClearCache(object sender, RoutedEventArgs e)
    {
        var removed = LookupService.Instance.ClearTranslationCache();
        RefreshCacheInfo();
        var fileBytes = LookupService.Instance.GetTranslationCacheStatistics().FileBytes;
        var fileRemaining = fileBytes is null or > 0;
        var message = fileBytes switch
        {
            null => $"已清除 {removed} 条内存缓存，但无法确认磁盘缓存文件是否已删除。",
            > 0 => $"已清除 {removed} 条内存缓存，但磁盘缓存文件未能删除，请检查文件权限。",
            _ => removed > 0 ? $"已清除 {removed} 条翻译缓存。" : "暂无翻译缓存。"
        };
        MessageBox.Show(this, message, "LexiPop", MessageBoxButton.OK,
            fileRemaining ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        CancelModelFetch();
        CancelModelTest();
        _modelTextDescriptor?.RemoveValueChanged(ModelCombo, OnModelTestInputChanged);
        ThemeService.Changed -= OnThemeServiceChanged;
        if (!_savedSettings) ThemeService.Apply(_originalThemeId);
    }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); }
            catch (InvalidOperationException) { }
        }
    }
}
