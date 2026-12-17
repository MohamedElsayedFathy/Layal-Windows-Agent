using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Layal.Models;
using Layal.Services;
using Layal.Views;

namespace Layal;

public static class AppRuntime
{
    public static string DataRoot { get; set; } = string.Empty;
    public static DiagnosticsService? DiagnosticsService { get; set; }
    public static SettingsStore SettingsStore { get; set; } = null!;
    public static UserSettings Settings { get; set; } = new();
    public static DpapiSecretStore SecretStore { get; set; } = null!;
    public static SkillPackageService SkillPackageService { get; set; } = null!;
    public static SkillSandboxService SkillSandboxService { get; set; } = null!;
    public static MemoryService MemoryService { get; set; } = null!;
    public static LocalVectorIndexService? LocalVectorIndexService { get; set; }
    public static ModelCapabilityProfileStore ModelCapabilityProfileStore { get; set; } = null!;
    public static TaskHistoryService TaskHistoryService { get; set; } = null!;
    public static WorkspaceSnapshotService WorkspaceSnapshotService { get; set; } = null!;
    /// <summary>Transient callback for a user-clicked reminder linked to a task; never persisted.</summary>
    public static Action<string>? OpenTaskNotification { get; set; }
    public static ReminderService ReminderService { get; set; } = null!;
    public static ReminderTaskSchedulerService? ReminderTaskSchedulerService { get; set; }
    public static SavedRoutineService SavedRoutineService { get; set; } = null!;
    public static GmailReadOnlyService GmailReadOnlyService { get; set; } = null!;
    public static ProtectedJsonStore<List<ChatMessage>> ChatHistoryStore { get; set; } = null!;
    public static ChatSessionService ChatSessionService { get; set; } = null!;
    public static AgentToolExecutor AgentToolExecutor { get; set; } = null!;
    public static ApiConnectionService ApiConnectionService { get; set; } = null!;
    public static McpConnectionService McpConnectionService { get; set; } = null!;
    public static BrowserAutomationService BrowserAutomationService { get; set; } = null!;
    public static NativeLearningService NativeLearningService { get; set; } = null!;
    public static NativeLanguageParser NativeLanguageParser { get; set; } = null!;
    public static NativeConversationEngine NativeConversationEngine { get; set; } = null!;
    public static NativeAgentOrchestrator NativeAgentOrchestrator { get; set; } = null!;
    public static string WorkspaceRoot { get; set; } = string.Empty;
    public static LocalVoiceService? LocalVoiceRuntime { get; set; }
    public static MainWindow? MainWindow { get; set; }
    public static FloatingMascotWindow? MascotWindow { get; set; }
    public static TrayService? Tray { get; set; }
    public static Action? ExitAction { get; set; }
    public static bool IsExiting { get; set; }
    /// <summary>Transient process state; never persisted. True only while MainWindow owns a private chat.</summary>
    public static bool IsPrivateChatActive { get; set; }

    /// <summary>
    /// Reconciles the single Windows dispatch task with both saved reminders and the optional
    /// local check-in. Incognito removes the dispatch task without modifying saved reminder
    /// records or their due times; startup or private-mode exit schedules it again.
    /// </summary>
    private static Task _notificationSyncChain = Task.CompletedTask;

    /// <summary>
    /// Same reconciliation as <see cref="SynchronizeLocalNotifications"/>, but the schtasks process
    /// calls run on a thread-pool thread so the UI thread never waits on Task Scheduler. Settings and
    /// reminders are snapshotted on the calling (UI) thread; runs are chained so the newest snapshot
    /// is always applied last. The returned task faults with the scheduler error, if any.
    /// Call from the UI thread only.
    /// </summary>
    public static Task SynchronizeLocalNotificationsAsync()
    {
        var scheduler = ReminderTaskSchedulerService;
        if (scheduler is null || ReminderService is null)
            return Task.CompletedTask;

        Action work;
        if (!PrivateChatModePolicy.CanDeliverLocalNotifications(IsPrivateChatActive))
        {
            work = scheduler.DeleteTaskIfPresent;
        }
        else
        {
            var proactiveDueAt = ProactiveCheckInPolicy.GetNextDueAt(
                enabled: Settings.ProactiveCheckInEnabled,
                privacyShieldEnabled: Settings.PrivacyShieldEnabled,
                gameModeActive: IsGameModeActive,
                applicationExiting: IsExiting,
                lastNotifiedAt: Settings.LastProactiveCheckInAt,
                intervalMinutes: Settings.ProactiveCheckInIntervalMinutes);
            var reminders = ReminderService.GetAll().ToList();
            work = () => scheduler.Synchronize(reminders, proactiveDueAt);
        }

        var next = _notificationSyncChain.ContinueWith(
            _ => work(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        _notificationSyncChain = next;
        return next;
    }

    public static void SynchronizeLocalNotifications()
    {
        var scheduler = ReminderTaskSchedulerService;
        if (scheduler is null || ReminderService is null)
            return;

        if (!PrivateChatModePolicy.CanDeliverLocalNotifications(IsPrivateChatActive))
        {
            scheduler.DeleteTaskIfPresent();
            return;
        }

        var proactiveDueAt = ProactiveCheckInPolicy.GetNextDueAt(
            enabled: Settings.ProactiveCheckInEnabled,
            privacyShieldEnabled: Settings.PrivacyShieldEnabled,
            gameModeActive: IsGameModeActive,
            applicationExiting: IsExiting,
            lastNotifiedAt: Settings.LastProactiveCheckInAt,
            intervalMinutes: Settings.ProactiveCheckInIntervalMinutes);

        scheduler.Synchronize(ReminderService.GetAll(), proactiveDueAt);
    }

    /// <summary>
    /// True while the manual HUD is visible or an allowlisted foreground process is active.
    /// It suppresses proactive check-ins only; explicit user-created reminders remain scheduled.
    /// </summary>
    public static bool IsGameModeActive { get; set; }
}
