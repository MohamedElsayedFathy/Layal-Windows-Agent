using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using Layal.Services;
using System.Collections.Generic;
using Layal.Views;

namespace Layal;

public partial class App : Application
{
    // Test harnesses can instantiate the real application resource dictionary without
    // launching a second tray agent/window set from the WPF dispatcher startup event.
    public static bool SuppressStartupForTests { get; set; }

    private const string ActivateEventBaseName = @"Local\Layal.Desktop.Activate";
    private const string SingleInstanceMutexBaseName = @"Local\Layal.Desktop.SingleInstance";
    private string _activateEventName = ActivateEventBaseName;
    private string _singleInstanceMutexName = SingleInstanceMutexBaseName;
    private EventWaitHandle? _activateEvent;
    private bool _ownsSingleInstanceMutex;
    private bool _isScheduledReminderLaunch;
    private bool _isRestartAfterStorageChange;
    private Mutex? _singleInstanceMutex;
    private bool _crashDialogShown;
    private string _logDirectory = string.Empty;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (SuppressStartupForTests) return;
        _isScheduledReminderLaunch = e.Args.Any(argument =>
            string.Equals(argument, "--scheduled-reminder", StringComparison.Ordinal));
        _isRestartAfterStorageChange = e.Args.Any(argument =>
            string.Equals(argument, "--restart-after-storage-change", StringComparison.Ordinal));

        var dataPaths = LayalDataPathPolicy.Resolve(
            Environment.GetEnvironmentVariable(LayalDataPathPolicy.AcceptanceRootEnvironmentVariable),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        var dataRoot = dataPaths.DataRoot;
        if (dataPaths.IsolatedAcceptance)
        {
            var scope = LayalDataPathPolicy.GetAcceptanceScopeSuffix(dataPaths.AcceptanceRoot!);
            _activateEventName = $"{ActivateEventBaseName}.Acceptance.{scope}";
            _singleInstanceMutexName = $"{SingleInstanceMutexBaseName}.Acceptance.{scope}";
        }
        Directory.CreateDirectory(dataRoot);
        _logDirectory = Path.Combine(dataRoot, "logs");
        AppRuntime.DataRoot = dataRoot;
        try
        {
            var diagnosticsService = new DiagnosticsService(_logDirectory);
            AppRuntime.DiagnosticsService = diagnosticsService;
            diagnosticsService.Record("lifecycle", "application_starting", metadata: new Dictionary<string, string>
            {
                ["isolated_acceptance"] = dataPaths.IsolatedAcceptance.ToString()
            });
        }
        catch
        {
            // Diagnostics are optional and must never prevent the desktop app from starting.
            AppRuntime.DiagnosticsService = null;
        }
        RegisterGlobalExceptionLogging();

        // Two instances would show two tray icons/mascots and race on the same settings and encrypted stores.
        // A restart right after a kill/upgrade may briefly overlap with the old process, so wait before giving up.
        if (!TryAcquireSingleInstance())
        {
            Shutdown();
            return;
        }

        AppRuntime.SettingsStore = new SettingsStore(dataRoot);
        AppRuntime.Settings = AppRuntime.SettingsStore.Load();
        AppRuntime.SecretStore = new DpapiSecretStore(Path.Combine(dataRoot, "secrets", "ai-provider.dpapi"));
        AppRuntime.ModelCapabilityProfileStore = new ModelCapabilityProfileStore(
            Path.Combine(dataRoot, "model-capability-profiles.dpapi"));
        AppRuntime.SkillPackageService = new SkillPackageService(Path.Combine(dataRoot, "Skills"));
        AppRuntime.SkillSandboxService = new SkillSandboxService(AppRuntime.SkillPackageService);
        AppRuntime.MemoryService = new MemoryService(Path.Combine(dataRoot, "memory-notes.dpapi"));
        try
        {
            // The optional semantic index remains dormant until a caller obtains explicit consent.
            AppRuntime.LocalVectorIndexService = new LocalVectorIndexService(
                new OllamaEmbeddingClient(),
                new ProtectedSqliteVectorIndexStore(Path.Combine(dataRoot, "vector-index.dpapi")));
        }
        catch (Exception exception)
        {
            WriteCrashLog("Initialize optional local vector index", exception);
            AppRuntime.LocalVectorIndexService = null;
        }
        AppRuntime.TaskHistoryService = new TaskHistoryService(Path.Combine(dataRoot, "agent-tasks.dpapi"));
        AppRuntime.ReminderService = new ReminderService(Path.Combine(dataRoot, "reminders.dpapi"));
        try
        {
            // The isolated live-acceptance mode must not create, replace, or delete the user's
            // real Windows reminder task. Its dedicated data root has no production reminders.
            AppRuntime.ReminderTaskSchedulerService = dataPaths.IsolatedAcceptance
                ? null
                : new ReminderTaskSchedulerService();
        }
        catch (Exception ex)
        {
            // A Task Scheduler/identity problem must not prevent Layal or in-process reminders from starting.
            WriteCrashLog("Initialize reminder scheduler", ex);
            AppRuntime.ReminderTaskSchedulerService = null;
        }
        AppRuntime.SavedRoutineService = new SavedRoutineService(Path.Combine(dataRoot, "saved-routines.dpapi"));
        AppRuntime.GmailReadOnlyService = new GmailReadOnlyService(Path.Combine(dataRoot, "secrets", "gmail-refresh-token.dpapi"));
        AppRuntime.ChatHistoryStore = new ProtectedJsonStore<List<Layal.Models.ChatMessage>>(Path.Combine(dataRoot, "chat-history.dpapi"));
        AppRuntime.ChatSessionService = new ChatSessionService(
            Path.Combine(dataRoot, "chat-sessions.dpapi"),
            AppRuntime.ChatHistoryStore,
            AppRuntime.Settings.Language == "ar" ? "محادثة جديدة" : "New conversation");
        // Normalize empty history placeholders to the persisted UI language when an old history is reopened.
        AppRuntime.ChatSessionService.SetDefaultTitle(AppRuntime.Settings.Language == "ar" ? "محادثة جديدة" : "New conversation");
        AppRuntime.WorkspaceRoot = dataPaths.WorkspaceRoot;
        AppRuntime.WorkspaceSnapshotService = new WorkspaceSnapshotService(
            AppRuntime.TaskHistoryService, AppRuntime.MemoryService, AppRuntime.WorkspaceRoot);
        AppRuntime.ApiConnectionService = new ApiConnectionService(Path.Combine(dataRoot, "api-connections.dpapi"));
        AppRuntime.McpConnectionService = new McpConnectionService(Path.Combine(dataRoot, "mcp-servers.dpapi"));
        AppRuntime.BrowserAutomationService = new BrowserAutomationService(dataRoot);
        AppRuntime.AgentToolExecutor = new AgentToolExecutor(AppRuntime.WorkspaceRoot, AppRuntime.MemoryService, AppRuntime.ApiConnectionService, AppRuntime.BrowserAutomationService, mcpConnections: AppRuntime.McpConnectionService, diagnostics: AppRuntime.DiagnosticsService);
        AppRuntime.NativeLearningService = new NativeLearningService(Path.Combine(dataRoot, "native-learning.dpapi"));
        AppRuntime.NativeLanguageParser = new NativeLanguageParser(AppRuntime.NativeLearningService);
        AppRuntime.NativeConversationEngine = new NativeConversationEngine(AppRuntime.NativeLanguageParser, AppRuntime.NativeLearningService, AppRuntime.MemoryService);
        AppRuntime.NativeAgentOrchestrator = new NativeAgentOrchestrator(AppRuntime.NativeLanguageParser, AppRuntime.NativeLearningService, AppRuntime.AgentToolExecutor, AppRuntime.TaskHistoryService);

        // Share one speech runtime between setup and the main window. This preserves the
        // verified VoiceTut process after the first-run wizard closes.
        var localVoiceRuntime = new LocalVoiceService();
        AppRuntime.LocalVoiceRuntime = localVoiceRuntime;
        var shouldShowCompleteSetup = CompleteSetupStartupPolicy.ShouldShow(
            _isScheduledReminderLaunch,
            dataPaths.IsolatedAcceptance,
            Environment.GetEnvironmentVariable(CompleteSetupStartupPolicy.AcceptanceOverrideEnvironmentVariable));
        if (shouldShowCompleteSetup)
        {
            var resourceManager = new LocalResourceManager();
            var setupIsReady = false;
            try
            {
                setupIsReady = CompleteSetupReadinessPolicy.IsComplete(
                    resourceManager.GetSnapshotAsync().GetAwaiter().GetResult());
            }
            catch (Exception exception)
            {
                WriteCrashLog("Read first-run resource state", exception);
            }

            if (!setupIsReady)
            {
                var setupWindow = new CompleteSetupWindow(dataRoot, localVoiceRuntime);
                setupWindow.ShowDialog();
                if (setupWindow.RestartRequested)
                {
                    try
                    {
                        var executable = Environment.ProcessPath;
                        if (string.IsNullOrWhiteSpace(executable))
                            throw new InvalidOperationException("The Layal executable path is unavailable for restart.");

                        var restart = new ProcessStartInfo(executable)
                        {
                            UseShellExecute = false,
                            Arguments = "--restart-after-storage-change",
                            WorkingDirectory = Path.GetDirectoryName(executable) ?? Environment.CurrentDirectory
                        };
                        if (Process.Start(restart) is null)
                            throw new InvalidOperationException("Windows did not start the new Layal process.");
                    }
                    catch (Exception exception)
                    {
                        WriteCrashLog("Restart after AI resource folder change", exception);
                        MessageBox.Show(
                            "تم حفظ مجلد الموارد ونُقلت الملفات بأمان. أغلق ليال وافتحها مرة أخرى لتطبيق المسار الجديد.\nThe resource folder was saved and verified. Close and reopen Layal to apply the new path.",
                            "Layal | ليال",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    }

                    try { localVoiceRuntime.Dispose(); }
                    catch (Exception exception) { WriteCrashLog("Dispose first-run speech runtime", exception); }
                    AppRuntime.LocalVoiceRuntime = null;
                    Shutdown();
                    return;
                }

                if (!setupWindow.CanContinueToMainWindow)
                {
                    try { localVoiceRuntime.Dispose(); }
                    catch (Exception exception) { WriteCrashLog("Dispose first-run speech runtime", exception); }
                    AppRuntime.LocalVoiceRuntime = null;
                    Shutdown();
                    return;
                }
            }
        }

        AppRuntime.ExitAction = ShutdownLayal;
        AppRuntime.MainWindow = new MainWindow();
        MainWindow = AppRuntime.MainWindow;
        AppRuntime.MascotWindow = new FloatingMascotWindow();
        AppRuntime.Tray = new TrayService(
            showMain: () => Dispatcher.Invoke(() => AppRuntime.MainWindow?.ShowFromTray()),
            showMascot: () => Dispatcher.Invoke(() => AppRuntime.MascotWindow?.ShowAgain()),
            exit: () => Dispatcher.Invoke(ShutdownLayal),
            language: AppRuntime.Settings.Language,
            darkTheme: string.Equals(AppRuntime.Settings.ThemeMode, "dark", StringComparison.OrdinalIgnoreCase),
            highContrast: SystemParameters.HighContrast);

        AppRuntime.MainWindow.Show();
        if (_isScheduledReminderLaunch)
        {
            // A scheduled launch exists only to deliver local notifications. Keep the app and
            // tray services alive without taking focus or showing the mascot over the user's app.
            AppRuntime.MainWindow.Hide();
        }
        else
        {
            AppRuntime.MascotWindow.Show();
        }
        StartActivationListener();

        // Reconcile overdue reminders before scheduling the next one. This also catches
        // reminders missed while Windows was asleep or Layal was closed.
        var deliveredAtStartup = new List<Layal.Models.ReminderRecord>();
        try
        {
            var reminderNow = DateTimeOffset.Now;
            foreach (var due in AppRuntime.ReminderService.GetDue(reminderNow))
            {
                var delivered = AppRuntime.ReminderService.MarkDelivered(due.Id, due.DueAt, reminderNow);
                if (delivered is not null)
                    deliveredAtStartup.Add(delivered);
            }
        }
        catch (Exception ex)
        {
            // Keep the UI available if the protected reminder store cannot be read.
            WriteCrashLog("Deliver overdue reminders", ex);
        }

        _ = AppRuntime.SynchronizeLocalNotificationsAsync().ContinueWith(
            task => WriteCrashLog("Schedule reminders", task.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);

        if (deliveredAtStartup.Count == 1)
        {
            var reminder = deliveredAtStartup[0];
            var linkedTaskId = reminder.RelatedTaskId;
            AppRuntime.Tray?.ShowReminderNotification(
                reminder.Title,
                AppRuntime.Settings.Language == "ar",
                string.IsNullOrWhiteSpace(linkedTaskId)
                    ? null
                    : () => AppRuntime.OpenTaskNotification?.Invoke(linkedTaskId));
        }
        else if (deliveredAtStartup.Count > 1)
        {
            var uniqueTaskId = ReminderTaskLinkPolicy.GetUniqueLinkedTaskId(deliveredAtStartup);
            Action openAction = uniqueTaskId is null
                ? () => AppRuntime.MainWindow?.ShowFromTray()
                : () => AppRuntime.OpenTaskNotification?.Invoke(uniqueTaskId);
            AppRuntime.Tray?.ShowReminderSummary(
                deliveredAtStartup.Count,
                AppRuntime.Settings.Language == "ar",
                openAction);
        }
    }

    /// <summary>Waits for another launch to request activation of this instance's main window.</summary>
    private void StartActivationListener()
    {
        var signal = _activateEvent;
        if (signal is null) return;
        var thread = new Thread(() =>
        {
            while (!AppRuntime.IsExiting)
            {
                try { signal.WaitOne(); } catch { return; }
                if (AppRuntime.IsExiting) return;
                try { Dispatcher.BeginInvoke(new Action(() => AppRuntime.MainWindow?.ShowFromTray())); }
                catch { return; }
            }
        })
        {
            IsBackground = true,
            Name = "Layal activation listener"
        };
        thread.Start();
    }

    private bool TryAcquireSingleInstance()
    {
        try
        {
            // Create/open the signal before publishing the mutex. A losing launch can then notify
            // the owner even while its windows are still starting.
            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, _activateEventName);
            _singleInstanceMutex = new Mutex(true, _singleInstanceMutexName, out var createdNew);
            if (createdNew)
            {
                _ownsSingleInstanceMutex = true;
                return true;
            }

            // If the mutex exists but is currently unowned, this process can become the owner
            // (for example after an abnormal shutdown racing with another launch).
            try
            {
                if (_singleInstanceMutex.WaitOne(0))
                {
                    _ownsSingleInstanceMutex = true;
                    return true;
                }
            }
            catch (AbandonedMutexException)
            {
                _ownsSingleInstanceMutex = true;
                return true;
            }

            // A scheduled dispatcher must not steal focus from the user's active application.
            // The existing instance's reminder timer will process the due item shortly.
            if (_isScheduledReminderLaunch)
                return false;

            if (_isRestartAfterStorageChange)
            {
                try
                {
                    _ownsSingleInstanceMutex = _singleInstanceMutex.WaitOne(TimeSpan.FromSeconds(15));
                    return _ownsSingleInstanceMutex;
                }
                catch (AbandonedMutexException)
                {
                    _ownsSingleInstanceMutex = true;
                    return true;
                }
            }

            try
            {
                _activateEvent.Set();
                return false; // Do not wait behind the still-running instance's mutex.
            }
            catch
            {
                // If signaling is unavailable, retain the previous bounded recovery wait.
                try
                {
                    _ownsSingleInstanceMutex = _singleInstanceMutex.WaitOne(TimeSpan.FromSeconds(10));
                    return _ownsSingleInstanceMutex;
                }
                catch (AbandonedMutexException)
                {
                    _ownsSingleInstanceMutex = true;
                    return true;
                }
            }
        }
        catch
        {
            // Never block startup because the guard itself failed.
            return true;
        }
    }

    private void RegisterGlobalExceptionLogging()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            WriteCrashLog("UI thread", args.Exception);
            // A failure before the main window exists cannot be recovered from; with
            // ShutdownMode=OnExplicitShutdown swallowing it would leave an invisible zombie process.
            if (AppRuntime.MainWindow is null) return;
            if (!_crashDialogShown)
            {
                _crashDialogShown = true; // avoid a dialog storm if a timer keeps throwing
                try
                {
                    LayalDialogService.Show(
                        "حدث خطأ غير متوقع وتم تسجيله. يمكنك متابعة العمل.\nAn unexpected error occurred and was logged. You can keep working.\n\n" + args.Exception.Message,
                        "Layal | ليال", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                catch { /* a failing dialog must not escalate the original error */ }
            }
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            WriteCrashLog("AppDomain", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            WriteCrashLog("Unobserved task", args.Exception);
            args.SetObserved();
        };
    }

    private void WriteCrashLog(string source, Exception? exception)
    {
        if (exception is not null)
        {
            try { AppRuntime.DiagnosticsService?.RecordException(source, exception); }
            catch { /* structured diagnostics must never escalate the original failure */ }
        }

        try
        {
            Directory.CreateDirectory(_logDirectory);
            var path = Path.Combine(_logDirectory, "layal-errors.log");
            // Keep the log bounded: restart it once it grows past ~1 MB.
            if (File.Exists(path) && new FileInfo(path).Length > 1_000_000)
                File.Move(path, path + ".old", overwrite: true);
            // Exception messages can embed user-controlled paths, URLs, or payload fragments.
            // Persist only type and stack metadata; keep potentially sensitive messages out of disk logs.
            File.AppendAllText(path, CrashLogFormatter.Format(DateTimeOffset.Now, source, exception));
        }
        catch { /* logging must never throw */ }
    }

    private async void ShutdownLayal()
    {
        if (AppRuntime.IsExiting) return;
        AppRuntime.IsExiting = true;
        AppRuntime.Tray?.Dispose();

        // Cancel chat/agent/browser callers first so no new CDP work can begin while Edge is being closed.
        try { AppRuntime.MainWindow?.CancelActiveOperationsForShutdown(); }
        catch (Exception ex) { WriteCrashLog("Cancel operations during shutdown", ex); }

        try
        {
            if (AppRuntime.BrowserAutomationService is { } browser)
                await browser.ShutdownAsync();
        }
        catch (Exception ex)
        {
            // Cleanup failure is logged, but must not leave the app stranded in an exiting state.
            WriteCrashLog("Browser shutdown", ex);
        }
        finally
        {
            // Close hidden windows too; Window_Closing performs its own idempotent cleanup.
            AppRuntime.MascotWindow?.Close();
            AppRuntime.MainWindow?.Close();
            Shutdown();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppRuntime.Tray?.Dispose();
        try { AppRuntime.LocalVectorIndexService?.Dispose(); }
        catch (Exception ex) { WriteCrashLog("Dispose local vector index", ex); }
        if (_ownsSingleInstanceMutex)
        {
            AppRuntime.IsExiting = true;
            try { _activateEvent?.Set(); } catch { }
        }
        try { _singleInstanceMutex?.ReleaseMutex(); } catch { /* not owned (second instance) or already released */ }
        _singleInstanceMutex?.Dispose();
        _activateEvent?.Dispose();
        base.OnExit(e);
    }
}
