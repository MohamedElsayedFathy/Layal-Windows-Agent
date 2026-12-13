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

namespace Layal.Views;

public partial class MainWindow
{
    private async void RunAgentTaskButton_Click(object sender, RoutedEventArgs e)
    {

        if (!PrivateChatModePolicy.CanStartAgentTask(_incognitoMode))
        {
            SetAccessibleStatusText(TaskResult, IsArabic
                ? "تنفيذ المهام متوقف أثناء المحادثة الخاصة."
                : "Task execution is unavailable during private chat.");
            return;
        }

        var goal = TaskInput.Text.Trim();
        if (goal.Length == 0)
        {
            SetAccessibleStatusText(TaskResult, IsArabic ? "اكتب وصف المهمة أولًا." : "Enter a task first.");
            return;
        }
        if (_agentTaskCancellation is not null) return;

        TaskEvents.Clear();
        _rawTaskEvents.Clear();
        TaskProgressBar.Minimum = 0;
        TaskProgressBar.Maximum = 1;
        TaskProgressBar.Value = 0;
        var localPlannerConfigured = LocalChatModelService.IsConfigured(
            AppRuntime.Settings.LocalChatModelBaseUrl,
            AppRuntime.Settings.LocalChatModelId);
        TaskProgressStatus.Text = IsArabic
            ? "نواة ليال ستتحقق من كل خطوة قبل التنفيذ. قد يقترح النموذج المحلي المُعد خطة نصية للطلبات الحرة فقط."
            : "Layal's native core will validate every step before execution. The configured local model may propose text commands for free-form requests only.";
        SetAccessibleStatusText(TaskResult, IsArabic
            ? "بدأت المهمة. أي خطة مقترحة من النموذج المحلي تمر أولًا بالمحلل وقائمة الأدوات المسموح بها، ثم تتطلب موافقة منفصلة على كل فعل."
            : "Task started. Any plan suggested by the local model must pass the native parser and allow-list, then each action requires separate approval.");

        SetAccessibleStatusText(TaskCopyStatus, string.Empty);
        var cancellation = new CancellationTokenSource();
        _agentTaskCancellation = cancellation;
        RunAgentTaskButton.IsEnabled = false;
        CancelAgentTaskButton.IsEnabled = true;
        AppRuntime.MascotWindow?.SetTaskActive(true);
        AppRuntime.MascotWindow?.SetMood("thinking");

        var finalMood = "error";
        try
        {
            Func<string, CancellationToken, Task<NativePlanProposal>>? proposeLocalPlan = null;
            if (localPlannerConfigured)
            {
                proposeLocalPlan = async (request, token) =>
                {
                    if (request.Length > 4_000)
                        throw new InvalidOperationException(IsArabic
                            ? "الطلب الحر يتجاوز حد التخطيط المحلي البالغ 4000 حرف."
                            : "The free-form request exceeds the 4,000-character local planning limit.");

                    var systemPrompt = IsArabic
                        ? "أنت مخطط نصي محدود داخل ليال. حوّل هدف المستخدم إلى أوامر نصية قصيرة يفهمها محلل ليال الحتمي فقط. أخرج JSON صالحًا فقط بالشكل {\"commands\":[{\"id\":\"step1\",\"command\":\"...\",\"dependsOn\":[]}]}، من 1 إلى 6 سجلات. كل سجل يحتوي هذه المفاتيح الثلاثة فقط: id فريد من أحرف ASCII وأرقام وشرطة أو شرطة سفلية، command نص أمر واحد، وdependsOn قائمة بمعرفات الخطوات التي يجب أن تسبقها. استخدم الاعتماديات عندما تحتاج خطوة إلى نتيجة خطوة أخرى؛ استخدم قائمة فارغة للخطوات المستقلة. لا تستخدم Markdown أو شرحًا أو مفاتيح أخرى. لا تخترع مسارات أو أسماء ملفات أو نوافذ أو محددات أو خوادم أو قيمًا أو مستلمين. لا تنتج أوامر shell أو كودًا أو استدعاءات أدوات أو JSON لوسائط الأدوات. لا تحاول تنفيذ أي شيء. اقتصر على قراءة الوقت ومعلومات النظام ومساحة العمل، عرض/قراءة/إنشاء ملف نصي بمسار ومحتوى صريحين من المستخدم، البحث، فتح رابط، قراءة صفحة Edge، عرض النوافذ أو فحص نافذة مسماة. لا تقترح إطلاق برامج أو بناء/اختبار المشاريع أو النقر أو ملء حقول UI أو رفع/تنزيل ملفات أو استدعاء MCP أو REST أو أي فعل آخر عالي الأثر؛ هذه تتطلب أوامر صريحة يكتبها المستخدم. إذا كان الهدف لا يمكن تمثيله بالكامل بأوامر مدعومة أو يحتاج تخمين تفصيل، أعد أمرًا واحدًا غير مدعوم كي يرفضه المحلل. الموافقات والتحقق سيظلان إلزاميين."
                        : "You are Layal's bounded text planner. Convert the user's goal into short text commands understood by Layal's deterministic native parser only. Output strict JSON only in this exact shape: {\"commands\":[{\"id\":\"step1\",\"command\":\"...\",\"dependsOn\":[]}]}, with 1 to 6 records. Every record must contain exactly three keys: a unique ASCII id, one-line command text, and dependsOn array of command ids. Add dependencies when one step needs the result of another; use an empty array for independent steps. No Markdown, explanation, or extra keys. Never invent paths, filenames, windows, selectors, servers, values, or recipients. Never output shell commands, code, tool calls, or raw tool-argument JSON. Do not execute anything. Limit proposals to reading the clock/system/workspace, listing/reading/creating a text file with an explicit user-supplied path and content, web search, opening a URL, reading the Layal Edge page, listing windows, or inspecting an explicitly named window. Never propose launching programs, building/testing projects, UI clicks or field changes, browser upload/download, MCP, REST, or any other high-impact action; these require explicit user-written commands. If the goal cannot be represented completely by supported commands or requires guessing a detail, return one unsupported command so the native parser rejects it. Per-action approval and verification remain mandatory.";

                    var messages = new[]
                    {
                        new ChatMessage { Role = "system", Content = systemPrompt },
                        new ChatMessage { Role = "user", Content = request }
                    };
                    var response = await _localChatModelService.GetReplyAsync(
                        AppRuntime.Settings.LocalChatModelBaseUrl,
                        AppRuntime.Settings.LocalChatModelId,
                        messages,
                        token);
                    return NativePlanProposalParser.ParsePlan(response);
                };
            }

            var record = await AppRuntime.NativeAgentOrchestrator.RunTaskAsync(
                goal,
                ConfirmToolActionAsync,
                AddTaskEvent,
                cancellation.Token,
                AppRuntime.Settings.Language,
                proposeLocalPlan);

            SetAccessibleStatusText(TaskResult, UiLocalization.FormatTaskResult(record, IsArabic));
            finalMood = record.Status switch
            {
                "Completed" => "success",
                "CompletedWithWarnings" or "Stopped" => "warning",
                "Cancelled" => "paused",
                _ => "error"
            };
            TaskResult.Foreground = record.Status == "Completed" ? ThemeBrush("Layal.Success", System.Windows.Media.Brushes.ForestGreen) :
                record.Status is "CompletedWithWarnings" or "Stopped" or "Cancelled" ? ThemeBrush("Layal.Warning", System.Windows.Media.Brushes.DarkGoldenrod) :
                ThemeBrush("Layal.Danger", System.Windows.Media.Brushes.Firebrick);
            RefreshRecentTasks(record.Id);
        }
        catch (OperationCanceledException)
        {
            SetAccessibleStatusText(TaskResult, IsArabic ? "تم إلغاء المهمة." : "Task was cancelled.");
            TaskResult.Foreground = ThemeBrush("Layal.Warning", System.Windows.Media.Brushes.DarkGoldenrod);
            AddTaskEvent("Native task cancelled by the user.");
            finalMood = "paused";
        }
        catch (Exception ex)
        {
            SetAccessibleStatusText(TaskResult, UiLocalization.FormatTechnicalError("فشلت المهمة", "Task failed", ex, IsArabic));
            TaskResult.Foreground = ThemeBrush("Layal.Danger", System.Windows.Media.Brushes.Firebrick);
            AddTaskEvent("Native task failed: " + ex.Message);
            finalMood = "error";
        }
        finally
        {
            cancellation.Dispose();
            if (ReferenceEquals(_agentTaskCancellation, cancellation))
                _agentTaskCancellation = null;
            RunAgentTaskButton.IsEnabled = true;
            CancelAgentTaskButton.IsEnabled = false;
            AppRuntime.MascotWindow?.SetTaskActive(false);
        }

        AppRuntime.MascotWindow?.SetMood(finalMood);
        NotifyLiveRegion(TaskEventsList);
    }

    private async Task<string> ExecuteVoiceNativeTaskAsync(string goal, CancellationToken voiceCancellationToken)
    {
        if (!PrivateChatModePolicy.CanStartAgentTask(AppRuntime.IsPrivateChatActive))
            return IsArabic
                ? "تنفيذ المهام غير متاح داخل المحادثة الخاصة. لم يبدأ أي إجراء."
                : "Native task execution is unavailable in private chat. No action was started.";

        if (_agentTaskCancellation is not null)
            return IsArabic
                ? "هناك مهمة محلية أخرى قيد التنفيذ بالفعل. لم أبدأ الأمر الصوتي الجديد."
                : "Another native task is already running. The new spoken command was not started.";

        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(voiceCancellationToken);
        _agentTaskCancellation = cancellation;
        TaskEvents.Clear();
        _rawTaskEvents.Clear();
        TaskProgressBar.Minimum = 0;
        TaskProgressBar.Maximum = 1;
        TaskProgressBar.Value = 0;
        TaskProgressStatus.Text = IsArabic
            ? "تم تمرير الأمر الصوتي إلى المحلل المحلي. كل خطوة ستطلب موافقتك عند الحاجة."
            : "The spoken command was handed to the native parser. Each action will request approval when required.";
        SetAccessibleStatusText(TaskResult, IsArabic
            ? "جارٍ تحليل الأمر الصوتي وتجهيز خطة محلية محدودة. لم يبدأ أي إجراء قبل التحقق والموافقة."
            : "Analyzing the spoken command and preparing a bounded native plan. No action starts before validation and approval.");
        SetAccessibleStatusText(TaskCopyStatus, string.Empty);
        RunAgentTaskButton.IsEnabled = false;
        CancelAgentTaskButton.IsEnabled = true;
        AppRuntime.MascotWindow?.SetTaskActive(true);
        AppRuntime.MascotWindow?.SetMood("thinking");
        AddTaskEvent("Voice command routed to the deterministic native parser and approval workflow.");

        try
        {
            var record = await AppRuntime.NativeAgentOrchestrator.RunTaskAsync(
                goal,
                ConfirmToolActionAsync,
                AddTaskEvent,
                cancellation.Token,
                AppRuntime.Settings.Language);

            SetAccessibleStatusText(TaskResult, UiLocalization.FormatTaskResult(record, IsArabic));
            TaskResult.Foreground = record.Status == "Completed"
                ? ThemeBrush("Layal.Success", System.Windows.Media.Brushes.ForestGreen)
                : record.Status is "CompletedWithWarnings" or "Stopped" or "Cancelled"
                    ? ThemeBrush("Layal.Warning", System.Windows.Media.Brushes.DarkGoldenrod)
                    : ThemeBrush("Layal.Danger", System.Windows.Media.Brushes.Firebrick);
            RefreshRecentTasks(record.Id);
            AppRuntime.MascotWindow?.SetMood(record.Status switch
            {
                "Completed" => "success",
                "CompletedWithWarnings" or "Stopped" => "warning",
                "Cancelled" => "paused",
                _ => "error"
            });
            return FormatVoiceNativeTaskReply(record);
        }
        catch (OperationCanceledException)
        {
            SetAccessibleStatusText(TaskResult, IsArabic ? "تم إلغاء الأمر الصوتي." : "The spoken task was cancelled.");
            AddTaskEvent("Voice task cancelled. No new action will be started.");
            return IsArabic
                ? "تم إلغاء المهمة الصوتية. لن تبدأ ليال أي خطوة جديدة."
                : "The spoken task was cancelled. Layal will not start another step.";
        }
        catch (Exception exception)
        {
            SetAccessibleStatusText(TaskResult, UiLocalization.FormatTechnicalError(
                "تعذر تنفيذ الأمر الصوتي",
                "Could not execute spoken command",
                exception,
                IsArabic));
            AddTaskEvent("Voice task failed: " + exception.Message);
            return IsArabic
                ? "تعذر تنفيذ الأمر الصوتي: " + exception.Message
                : "The spoken command could not be executed: " + exception.Message;
        }
        finally
        {
            cancellation.Dispose();
            if (ReferenceEquals(_agentTaskCancellation, cancellation))
                _agentTaskCancellation = null;
            RunAgentTaskButton.IsEnabled = true;
            CancelAgentTaskButton.IsEnabled = false;
            AppRuntime.MascotWindow?.SetTaskActive(false);
            NotifyLiveRegion(TaskEventsList);
        }
    }

    private string FormatVoiceNativeTaskReply(AgentTaskRecord record)
    {
        var summary = record.Status switch
        {
            "Completed" => IsArabic
                ? "تم تنفيذ المهمة المحلية واجتازت خطوات التحقق المتاحة."
                : "The native task completed and passed its available verification steps.",
            "CompletedWithWarnings" => IsArabic
                ? "تم تنفيذ الإجراء، لكن النتيجة الخارجية ما زالت تحتاج إلى تحقق."
                : "The action was dispatched, but its external outcome still needs verification.",
            "Stopped" => IsArabic
                ? "لم أستكمل المهمة لأن الموافقة على إجراء مطلوب لم تُمنح."
                : "The task was stopped because a required action was not approved.",
            "Cancelled" => IsArabic
                ? "تم إلغاء المهمة."
                : "The task was cancelled.",
            _ => IsArabic
                ? "تعذر إكمال المهمة."
                : "The task could not be completed."
        };

        var detail = (record.Result ?? string.Empty).Trim();
        if (detail.Length > 1_200)
            detail = detail[..1_200] + (IsArabic ? "… (تم اختصار النتيجة المنطوقة)." : "… (spoken result truncated).");
        return string.IsNullOrWhiteSpace(detail)
            ? summary
            : summary + Environment.NewLine + detail;
    }

    private void CopyTaskResultButton_Click(object sender, RoutedEventArgs e) =>
        CopyTaskTextToClipboard(TaskResult.Text, IsArabic ? "النتيجة" : "task result");

    private void CopyTaskLogButton_Click(object sender, RoutedEventArgs e) =>
        CopyTaskTextToClipboard(string.Join(Environment.NewLine, TaskEvents), IsArabic ? "سجل التنفيذ" : "task log");

    private void CopyTaskTextToClipboard(string text, string label)
    {
        if (IsPrivateTaskWorkspaceAccessBlocked()) return;
        if (string.IsNullOrWhiteSpace(text))
        {
            SetAccessibleStatusText(TaskCopyStatus, IsArabic ? "لا يوجد نص لنسخه." : "There is no text to copy.");
            TaskCopyStatus.Foreground = ThemeBrush("Layal.Warning", System.Windows.Media.Brushes.DarkGoldenrod);
            return;
        }
        try
        {
            Clipboard.SetText(text);
            SetAccessibleStatusText(TaskCopyStatus, IsArabic ? $"تم نسخ {label} إلى الحافظة." : $"Copied {label} to the clipboard.");
            TaskCopyStatus.Foreground = ThemeBrush("Layal.Success", System.Windows.Media.Brushes.ForestGreen);
        }
        catch (Exception ex)
        {
            SetAccessibleStatusText(TaskCopyStatus, (IsArabic ? "تعذر النسخ: " : "Copy failed: ") + ex.Message);
            TaskCopyStatus.Foreground = ThemeBrush("Layal.Danger", System.Windows.Media.Brushes.Firebrick);
        }
    }

    private void ReviewSelfEvaluationButton_Click(object sender, RoutedEventArgs e)
    {
        if (!PrivateChatModePolicy.CanStartAgentTask(_incognitoMode))
        {
            SetAccessibleStatusText(TaskCopyStatus, IsArabic
                ? "مراجعة الأداء غير متاحة أثناء المحادثة الخاصة."
                : "Performance review is unavailable during private chat.");
            return;
        }

        try
        {
            var experiences = AppRuntime.NativeLearningService.GetRecentExperiences(
                SelfEvaluationService.MaximumInputExperiences);
            var report = SelfEvaluationService.Evaluate(experiences);
            var reviewWindow = new SelfEvaluationReviewWindow(report, IsArabic)
            {
                Owner = this
            };
            reviewWindow.ShowDialog();
        }
        catch (Exception exception)
        {
            SetAccessibleStatusText(TaskCopyStatus, UiLocalization.FormatTechnicalError(
                "تعذر إنشاء تقرير المراجعة",
                "Could not generate the review report",
                exception,
                IsArabic));
        }
    }

    private void CancelAgentTaskButton_Click(object sender, RoutedEventArgs e) => _agentTaskCancellation?.Cancel();

    private Task<bool> ConfirmToolActionAsync(string title, string details, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var localizedTitle = UiLocalization.LocalizeApprovalTitle(title, IsArabic);
        var localizedDetails = UiLocalization.LocalizeApprovalDetails(details, IsArabic);
        var dialog = new TaskApprovalWindow(
            IsArabic,
            localizedTitle,
            localizedDetails,
            () => _agentTaskCancellation?.Cancel())
        {
            Owner = this
        };

        // Escape inside this modal window cancels the task token, not just this one action.
        // The dialog also observes cancellation so other cancellation sources cannot leave it blocking the task.
        return Task.FromResult(dialog.ShowForApproval(cancellationToken));
    }

    private void AddTaskEvent(string text)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => AddTaskEvent(text));
            return;
        }
        var message = text.Length >= 10 && text[2] == ':' && text[5] == ':' && text[8] == ' '
            ? text[10..]
            : text;
        UpdateTaskProgressFromEvent(message);
        _rawTaskEvents.Add(text);
        while (_rawTaskEvents.Count > 300) _rawTaskEvents.RemoveAt(0);
        TaskEvents.Add(UiLocalization.FormatTaskEvent(text, IsArabic));
        while (TaskEvents.Count > 300) TaskEvents.RemoveAt(0);
        if (TaskEventsList.Items.Count > 0) TaskEventsList.ScrollIntoView(TaskEventsList.Items[^1]);

        // Drive facial acting from actual engine events through a unit-testable resolver.
        var mascotMood = TaskMoodResolver.Resolve(text, TaskEvents.TakeLast(4));
        if (mascotMood is not null)
            AppRuntime.MascotWindow?.SetMood(mascotMood,
                showReaction: !text.Contains("Tool result recorded:", StringComparison.OrdinalIgnoreCase));
    }

    private void UpdateTaskProgressFromEvent(string message)
    {
        if (TryParseProgressValues(message, "Tool batch planned: ", 2, out var batch))
        {
            var batchSize = Math.Clamp(batch[0], 1, 12);
            TaskProgressBar.Minimum = 0;
            TaskProgressBar.Maximum = batchSize;
            TaskProgressBar.Value = 0;
            TaskProgressStatus.Text = IsArabic
                ? $"دفعة جديدة: {batchSize} خطوة متاحة؛ أُنجز قبلها {batch[1]} خطوة."
                : $"New batch: {batchSize} tool step(s); {batch[1]} step(s) processed before this batch.";
            return;
        }

        if (TryParseProgressValues(message, "Tool step started: ", 3, out var started))
        {
            var step = Math.Clamp(started[0], 1, 12);
            var batchSize = Math.Clamp(started[1], 1, 12);
            TaskProgressStatus.Text = IsArabic
                ? $"جارٍ تنفيذ الخطوة {step} من {batchSize}؛ المتبقي في هذه الدفعة {Math.Max(0, batchSize - step)}؛ إجمالي الخطوات السابقة {started[2]}."
                : $"Executing step {step} of {batchSize}; {Math.Max(0, batchSize - step)} remaining in this batch; {started[2]} processed earlier.";
            return;
        }

        if (TryParseProgressValues(message, "Progress update: ", 4, out var progress))
        {
            var completed = Math.Clamp(progress[0], 0, 12);
            var batchSize = Math.Clamp(progress[1], 1, 12);
            var remaining = Math.Clamp(progress[2], 0, batchSize);
            TaskProgressBar.Maximum = batchSize;
            TaskProgressBar.Value = Math.Min(completed, batchSize);
            TaskProgressStatus.Text = IsArabic
                ? $"المنفذ في الدفعة الحالية: {completed} من {batchSize}؛ المتبقي: {remaining}؛ إجمالي الخطوات التي عولجت: {progress[3]}."
                : $"Current batch processed: {completed} of {batchSize}; remaining in batch: {remaining}; total steps processed: {progress[3]}.";
        }
    }

    private static bool TryParseProgressValues(string message, string prefix, int expectedCount, out int[] values)
    {
        values = Array.Empty<int>();
        if (!message.StartsWith(prefix, StringComparison.Ordinal))
            return false;

        var parts = message[prefix.Length..].Split('|');
        if (parts.Length != expectedCount)
            return false;

        var parsed = new int[expectedCount];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out parsed[i]) || parsed[i] < 0)
                return false;
        }

        values = parsed;
        return true;
    }

}
