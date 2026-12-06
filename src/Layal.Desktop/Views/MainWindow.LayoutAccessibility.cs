using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Net;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Layal.Models;
using Layal.Services;
using Microsoft.Win32;

namespace Layal.Views;

public partial class MainWindow
{
    private void ChatConversationSurface_Loaded(object sender, RoutedEventArgs e) =>
        ApplyChatCompactLayout(MainTabs.ActualHeight);

    private void ChatConversationSurface_SizeChanged(object sender, SizeChangedEventArgs e) =>
        ApplyChatCompactLayout(MainTabs.ActualHeight);

    private void MainTabs_SizeChanged(object sender, SizeChangedEventArgs e) =>
        ApplyChatCompactLayout(e.NewSize.Height);

    private void ApplyChatCompactLayout(double availableHeight)
    {
        if (availableHeight <= 0 || ChatWelcomePanel is null || ClockWeatherCard is null)
            return;

        // Measure the bounded tab viewport, not the chat surface's desired height.
        // The chat content can measure taller than the visible window and be clipped by
        // the page shell; using that unbounded height leaves the welcome card in full mode.
        // MainTabs.SizeChanged keeps this responsive even when the chat child does not resize.
        // Use a dense welcome card before hiding the secondary weather summary.
        // The main window enforces a 600-DIP minimum height; after its caption,
        // margins and navigation shell, the remaining tab viewport is roughly 530 DIPs.
        // Use a viewport-relative breakpoint rather than the old child-height threshold.
        // The floating navigation bar now reserves about 70 to 100 DIP at the bottom of the window
        // (the old side rail reserved none), so the same window leaves the tab viewport about 70 to 100 DIP
        // shorter. The compact breakpoint moves down by the same amount (560 to 480) so full-height windows
        // keep the weather card and the 600-DIP minimum window (about 470 DIP viewport) stays compact.
        var compact = availableHeight < 480;
        var dense = availableHeight < 900;
        // Short viewports (under 600 DIP, includes compact) trim the chat header and welcome card so the
        // clock and weather summary, header and welcome card all fit without clipping.
        var shortTier = availableHeight < 600;
        var layoutMode = compact ? 2 : shortTier ? 3 : dense ? 1 : 0;
        ChatEmptyStateText.Text = dense
            ? (IsArabic ? "اكتب سؤالك أو اختر اقتراحًا." : "Choose a prompt or type your question.")
            : (IsArabic
                ? "اكتب سؤالك مباشرة، أو اختر نقطة بداية وسأساعدك في تطويرها."
                : "Type a question or choose a prompt starter to fill the message field. Messages appear here after sending.");
        if (_chatWelcomeLayoutModeApplied == layoutMode)
            return;

        _chatWelcomeLayoutModeApplied = layoutMode;
        ChatSectionEyebrow.Visibility = Visibility.Collapsed;
        ChatHeaderCard.Padding = shortTier ? new Thickness(14, 6, 14, 6) : new Thickness(14, 10, 14, 10);
        ChatHeaderCard.Margin = shortTier ? new Thickness(3, 0, 3, 3) : new Thickness(3, 0, 3, 7);
        ChatWelcomeEyebrow.Visibility = dense ? Visibility.Collapsed : Visibility.Visible;

        // Short tier: the composer, notice line, header buttons and weather card give back vertical space
        // (measured on CI: the welcome card was 45 DIP tall and needs about 70).
        ChatInput.MinHeight = shortTier ? 44 : 54;
        SendButton.MinHeight = shortTier ? 44 : 48;
        ChatComposerShell.Padding = shortTier ? new Thickness(10, 4, 10, 4) : new Thickness(10, 8, 10, 8);
        ChatNotice.Visibility = shortTier ? Visibility.Collapsed : Visibility.Visible;
        ClockWeatherCard.Margin = shortTier ? new Thickness(3, 0, 3, 2) : new Thickness(3, 0, 3, 4);
        ChatEmptyStateText.Visibility = dense ? Visibility.Collapsed : Visibility.Visible;
        ChatWelcomeTitle.FontSize = compact ? 18 : shortTier ? 17 : dense ? 21 : 23;
        ChatWelcomeTitle.Margin = shortTier
            ? new Thickness(0, 0, 0, 0)
            : dense
                ? new Thickness(0, 0, 0, 3)
                : new Thickness(0, 0, 0, 7);
        ClockWeatherCard.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;

        ChatHeaderMascot.Width = compact ? 46 : 60;
        ChatHeaderMascot.Height = compact ? 46 : 60;

        // Calm layout: the greeting is a centered column, so the character sits above the title.
        var avatarShell = compact ? 54 : dense ? 72 : 88;
        ChatWelcomeAvatarShell.Width = avatarShell;
        ChatWelcomeAvatarShell.Height = avatarShell;
        ChatWelcomeAvatarShell.Margin = dense
            ? new Thickness(0, 0, 0, 4)
            : new Thickness(0, 0, 0, 10);
        ChatWelcomeAvatarImage.Width = avatarShell - 4;
        ChatWelcomeAvatarImage.Height = avatarShell - 4;

        ChatWelcomePanel.Margin = dense
            ? new Thickness(4, 1, 4, 1)
            : new Thickness(12, 6, 12, 6);
        ChatWelcomePanel.Padding = compact
            ? new Thickness(8, 5, 8, 5)
            : shortTier
            ? new Thickness(8, 4, 8, 4)
            : dense
            ? new Thickness(8)
            : new Thickness(18);
        ChatEmptyStateText.FontSize = dense ? 11.5 : 13.5;
        ChatEmptyStateText.Margin = dense
            ? new Thickness(0, 0, 0, 2)
            : new Thickness(0, 0, 0, 11);
        ChatEmptyStateText.MaxWidth = 560;
        ChatSuggestionPlanButton.Padding = dense
            ? new Thickness(8, 5, 8, 5)
            : new Thickness(16, 9, 16, 9);
        ChatSuggestionSummaryButton.Padding = dense
            ? new Thickness(8, 5, 8, 5)
            : new Thickness(16, 9, 16, 9);
        ChatSuggestionIdeasButton.Padding = dense
            ? new Thickness(8, 5, 8, 5)
            : new Thickness(16, 9, 16, 9);
    }

    private void HomeMetricsGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.UniformGrid metricsGrid)
            return;

        // Calm layout: the four status items are one vertical list at every width.
        const int columns = 1;
        if (metricsGrid.Columns != columns)
            metricsGrid.Columns = columns;
    }

    private void BottomDockShell_SizeChanged(object sender, SizeChangedEventArgs e) =>
        UpdateMainTabsNavigationMargin();

    private void DockNavigationLayer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        MoveDockActiveBubble(_activeDockButton, animate: false);
        UpdateMainTabsNavigationMargin();
    }

    private bool _syncingDockGutter;

    // The floating bar is an overlay in the same row as the pages, so its top edge is the only number that
    // matters. Reserve to that real position instead of predicting the shell's height: a predicted height can
    // lag a layout pass and leave the pages underneath the bar. Runs after every layout pass and writes only
    // when the value actually changes, so it settles in one pass and cannot loop.
    private void UpdateMainTabsNavigationMargin()
    {
        if (_syncingDockGutter || MainTabs is null || BottomDockHost is null || WindowRoot is null)
            return;

        var rootHeight = WindowRoot.ActualHeight;
        if (double.IsNaN(rootHeight) || rootHeight <= 0 || BottomDockHost.ActualHeight <= 0)
            return;

        double dockTop;
        try
        {
            dockTop = BottomDockHost.TransformToAncestor(WindowRoot).Transform(new Point(0, 0)).Y;
        }
        catch (InvalidOperationException)
        {
            // Not connected to the visual tree yet: leave the current margin alone.
            return;
        }

        if (double.IsNaN(dockTop) || double.IsInfinity(dockTop) || dockTop <= 0)
            return;

        var wanted = Math.Max(0, Math.Ceiling(rootHeight - (dockTop - _dockContentGap)));
        var current = MainTabs.Margin.Bottom;
        if (!double.IsNaN(current) && Math.Abs(current - wanted) <= 0.5)
            return;

        _syncingDockGutter = true;
        try
        {
            MainTabs.Margin = new Thickness(MainTabs.Margin.Left, MainTabs.Margin.Top, MainTabs.Margin.Right, wanted);
        }
        finally
        {
            _syncingDockGutter = false;
        }
    }

    private void WindowRoot_LayoutUpdated(object? sender, EventArgs e) => UpdateMainTabsNavigationMargin();

    private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        ApplyCompactWindowChrome(e.NewSize.Width);
        ApplyCompactDockSpacing(e.NewSize.Height);
        UpdateMainTabsNavigationMargin();
    }

    // On short windows the floating bar uses tighter spacing so the page keeps enough height
    // (the compact chat welcome card needs it). Buttons shrink from 52 to 46, above the 44 DIP touch target.
    private bool? _compactDockSpacingApplied;
    private double _dockContentGap = 12;
    private double _dockActiveLift = -10;

    private void ApplyCompactDockSpacing(double windowHeight)
    {
        if (BottomDockHost is null || BottomDockShell is null || windowHeight <= 0)
            return;

        var compact = windowHeight < 700;
        if (_compactDockSpacingApplied == compact)
            return;

        _compactDockSpacingApplied = compact;
        BottomDockHost.Margin = compact ? new Thickness(14, 0, 14, 4) : new Thickness(14, 0, 14, 16);
        BottomDockShell.Padding = compact ? new Thickness(12, 3, 12, 3) : new Thickness(12, 9, 12, 9);
        _dockContentGap = compact ? 11 : 12;
        var buttonSize = compact ? 46d : 52d;
        var bubbleSize = buttonSize + 6d;
        // The oversized raised bubble is an overlay, not layout content. Keep the navigation
        // layer at the button height so the visual cap cannot consume extra chat viewport space.
        DockNavigationLayer.Height = buttonSize;
        _dockActiveLift = compact ? -24d : -33d;
        foreach (var dockChild in DockNavigationItems.Children)
        {
            if (dockChild is not Button dockButton)
                continue;

            dockButton.Width = buttonSize;
            dockButton.Height = buttonSize;
        }

        DockActiveBubble.Width = bubbleSize;
        DockActiveBubble.Height = bubbleSize;
        DockActiveBubble.CornerRadius = new CornerRadius(bubbleSize / 2);
        BottomDockShell.UpdateLayout();
        UpdateMainTabsNavigationMargin();
        UpdateDockSelection();
    }

    private void ApplyCompactWindowChrome(double availableWidth)
    {
        if (availableWidth <= 0)
            return;

        var compact = availableWidth < 960;
        if (_compactWindowChromeApplied == compact)
            return;

        _compactWindowChromeApplied = compact;
        SubtitleText.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        TitleText.MaxWidth = compact ? 170 : double.PositiveInfinity;
        TitleText.FontSize = compact ? 14 : 15;
        ConnectionStatusShell.MaxWidth = compact ? 150 : double.PositiveInfinity;
        ConnectionStatusText.TextTrimming = TextTrimming.CharacterEllipsis;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        WindowRoot.LayoutUpdated -= WindowRoot_LayoutUpdated;
        WindowRoot.LayoutUpdated += WindowRoot_LayoutUpdated;
        _clockTimer.Start();
        UpdateClockDisplay();
        _weatherRefreshTimer.Start();
        UpdateWeatherDisplay();
        _ = RefreshLocalAiStatusAsync();
        if (AppRuntime.Settings.UseAutomaticLocation &&
            AppRuntime.Settings.AutomaticLocationConsentConfirmed)
            _ = RefreshLocationWeatherAsync();
        else if (!AppRuntime.Settings.UseAutomaticLocation &&
                 !string.IsNullOrWhiteSpace(AppRuntime.Settings.WeatherLocation))
            _ = RefreshWeatherAsync();

        // Keep the initial window inside a usable work area on small/high-DPI displays.
        // WorkArea and WPF Width/Height are measured in device-independent units.
        var workArea = SystemParameters.WorkArea;
        if (workArea.Width <= 0 || workArea.Height <= 0)
            return;

        var availableWidth = Math.Max(1d, workArea.Width - 32d);
        var availableHeight = Math.Max(1d, workArea.Height - 32d);
        MinWidth = Math.Min(MinWidth, availableWidth);
        MinHeight = Math.Min(MinHeight, availableHeight);
        Width = Math.Min(Width, availableWidth);
        Height = Math.Min(Height, availableHeight);
        Left = Math.Clamp(Left, workArea.Left, workArea.Right - Width);
        Top = Math.Clamp(Top, workArea.Top, workArea.Bottom - Height);
        ApplyCompactWindowChrome(ActualWidth > 0 ? ActualWidth : Width);
        ApplyCompactDockSpacing(ActualHeight > 0 ? ActualHeight : Height);
        BottomDockShell.UpdateLayout();
        UpdateMainTabsNavigationMargin();
        UpdateExpanderHeaderAccessibility();
    }

    private void UpdateExpanderHeaderAccessibility()
    {
        var ar = IsArabic;

        var chatName = ar ? "أدوات المحادثة والمرفقات" : "Conversation tools and attachments";
        var chatHelp = ar
            ? "افتح هذه المنطقة للوصول إلى التقاط الشاشة والملفات والكاميرا والخصوصية والبريد."
            : "Expand this section to access screen capture, files, camera, privacy, and email tools.";
        ChatToolsHeaderText.Text = chatName;
        ChatToolsHeaderHintText.Text = ar ? "  •  أدوات اختيارية" : "  •  Optional tools";
        SetExpanderHeaderAccessibility(ChatToolsExpander, chatName, chatHelp);

        var taskName = ar ? "أدوات وإعدادات المهمة" : "Task tools and settings";
        var taskHelp = ar
            ? "أدوات Windows والتذكيرات والروتينات وإعدادات المتابعة الاستباقية."
            : "Windows tools, reminders, routines, and proactive check-in settings.";
        TaskToolsHeaderText.Text = taskName;
        TaskToolsHeaderHintText.Text = ar ? "  •  أدوات اختيارية" : "  •  Optional tools";
        SetExpanderHeaderAccessibility(TaskToolsExpander, taskName, taskHelp);
    }

    private static void SetExpanderHeaderAccessibility(Expander expander, string name, string helpText)
    {
        // WPF's default Expander template exposes its clickable HeaderSite as a separate Button
        // automation element. Naming the Expander alone does not populate that child's Name.
        AutomationProperties.SetName(expander, name);
        AutomationProperties.SetHelpText(expander, helpText);

        expander.ApplyTemplate();
        if (expander.Template?.FindName("HeaderSite", expander) is DependencyObject headerSite)
        {
            AutomationProperties.SetName(headerSite, name);
            AutomationProperties.SetHelpText(headerSite, helpText);
        }
    }

    private void MainWindow_UserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        // Windows raises this notification outside the WPF dispatcher. Reapply after system
        // accessibility/color changes so High Contrast works without restarting Layal.
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            return;

        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            if (IsLoaded && !Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
            {
                ApplyTheme();
                if (!CanAnimateUi)
                    MoveDockActiveBubble(_activeDockButton, animate: false);
            }
        }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        _clipboardReadCancellation?.Cancel();
        _clockTimer.Stop();
        _weatherRefreshTimer.Stop();
        _reminderTimer.Stop();
        _proactiveCheckInTimer.Stop();
        _gameModeDetectionTimer.Stop();
        _clockTimer.Tick -= ClockTimer_Tick;
        _weatherRefreshTimer.Tick -= WeatherRefreshTimer_Tick;
        _reminderTimer.Tick -= ReminderTimer_Tick;
        _proactiveCheckInTimer.Tick -= ProactiveCheckInTimer_Tick;
        _gameModeDetectionTimer.Tick -= GameModeDetectionTimer_Tick;
        _automaticGameModeSessionActive = false;
        _lastAllowedForegroundProcessName = null;
        _gameModeAutoDismissalPolicy.Reset();
        AppRuntime.IsGameModeActive = false;
        _weatherCancellation?.Cancel();
        _hoveredElementInspectionCancellation?.Cancel();
        _documentExtractionCancellation?.Cancel();
        _speechRecordingTimer.Stop();
        _speechRecordingTimer.Tick -= SpeechRecordingTimer_Tick;
        _speechCancellation?.Cancel();
        _voiceTestCancellation?.Cancel();
        _chatCancellation?.Cancel();
        if (_cameraVisionWindow is not null)
        {
            _cameraVisionWindow.Close();
            _cameraVisionWindow = null;
        }
        _microphoneCapture.VoiceActivityEndpointDetected -= MicrophoneCapture_VoiceActivityEndpointDetected;
        _microphoneCapture.Dispose();
        _speechCancellation?.Dispose();
        _voiceTestCancellation?.Dispose();
        SystemEvents.UserPreferenceChanged -= MainWindow_UserPreferenceChanged;
        _globalHotkeyService?.Dispose();
        _quickAskWindow?.Close();
        _quickAskWindow = null;
        if (_gameModeHudWindow is not null)
        {
            var hud = _gameModeHudWindow;
            _gameModeHudWindow = null;
            _gameModeHudAutoLaunched = false;
            _gameModeAutoLaunchedProcessName = null;
            _automaticGameModeSessionActive = false;
            _lastAllowedForegroundProcessName = null;
            _gameModeAutoDismissalPolicy.Reset();
            AppRuntime.IsGameModeActive = false;
            hud.CloseFromDetection();
        }
        AppRuntime.OpenTaskNotification = null;
        Closed -= MainWindow_Closed;
    }

}
