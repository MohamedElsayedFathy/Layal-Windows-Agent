using System.Windows.Automation;

namespace Layal.Views;

/// <summary>
/// Localized accessibility names and help text for the main window controls.
/// </summary>
public partial class MainWindow
{
    private void ApplyLocalizedAccessibility()
    {
        var ar = IsArabic;
        AutomationProperties.SetName(VoiceConversationIndicator, ar ? "حالة الميكروفون للمحادثة الصوتية" : "Voice conversation microphone status");
        AutomationProperties.SetName(CameraVisionIndicator, ar ? "حالة كاميرا الرؤية" : "Camera vision status");
        AutomationProperties.SetName(ChatSuggestionPlanButton, ar ? "اقتراح بدء محادثة للتخطيط" : "Start a chat to plan");
        AutomationProperties.SetName(ChatSuggestionSummaryButton, ar ? "اقتراح بدء محادثة للتلخيص" : "Start a chat to summarize");
        AutomationProperties.SetName(ChatSuggestionIdeasButton, ar ? "اقتراح بدء محادثة لتوليد الأفكار" : "Start a chat to generate ideas");
        AutomationProperties.SetName(ChatToolsExpander, ar ? "أدوات المحادثة والمرفقات" : "Chat tools and attachments");
        AutomationProperties.SetHelpText(ChatToolsExpander, ar ? "افتح هذه المنطقة للوصول إلى التقاط الشاشة والملفات والكاميرا والخصوصية والبريد." : "Open this area for screen capture, files, camera, privacy and email.");
        AutomationProperties.SetName(VisionAttachmentPreview, ar ? "معاينة الصورة المرفقة" : "Attached image preview");
        AutomationProperties.SetName(TaskToolsExpander, ar ? "أدوات وإعدادات المهمة" : "Task tools and settings");
        AutomationProperties.SetHelpText(TaskToolsExpander, ar ? "أدوات Windows والتذكيرات والروتينات وإعدادات المتابعة الاستباقية." : "Windows tools, reminders, routines and proactive follow-up settings.");
        AutomationProperties.SetName(TaskProgressBar, ar ? "تقدم خطوات دفعة الأدوات الحالية" : "Progress of the current tool batch");
        AutomationProperties.SetName(SetupLocalAiButton, ar ? "تجهيز الصوت المحلي فقط" : "Set up local voice only");
        AutomationProperties.SetName(LocalAiProgressBar, ar ? "تقدم إعداد الذكاء الاصطناعي المحلي" : "Local AI setup progress");
        AutomationProperties.SetName(UpdateLocalChatModelButton, ar ? "تحديث نموذج Qwen بأمان" : "Update the Qwen model safely");
        AutomationProperties.SetHelpText(UpdateLocalChatModelButton, ar ? "ينشئ نسخة رجوع محلية، ويتحقق من digest عبر Ollama Registry، ولا يعتمد التحديث إلا بعد نجاح اختبار المحادثة. يمكن إلغاء العملية واستعادة النسخة السابقة." : "Creates a local backup, verifies the digest through the Ollama registry, and keeps the update only after a chat test passes. You can cancel and restore the previous version.");
        AutomationProperties.SetName(LocalChatModelProgressBar, ar ? "تقدم تجهيز نموذج المحادثة المحلي" : "Local chat model preparation progress");
        AutomationProperties.SetName(LocalChatModelStatusText, ar ? "حالة نموذج المحادثة المحلي" : "Local chat model status");
        AutomationProperties.SetName(VoiceQualityStepsSlider, ar ? "جودة توليد الصوت" : "Voice generation quality");
        AutomationProperties.SetHelpText(VoiceQualityStepsSlider, ar ? "عدد الخطوات من 4 إلى 64؛ زيادتها قد ترفع الجودة وتزيد زمن التوليد." : "Number of steps from 4 to 64; higher values may improve quality and take longer.");
        AutomationProperties.SetName(VoiceGuidanceSlider, ar ? "قوة توجيه تصميم الصوت" : "Voice design guidance strength");
        AutomationProperties.SetName(VoiceSpeedSlider, ar ? "سرعة توليد الصوت" : "Voice generation speed");
        AutomationProperties.SetName(VoiceNormalizationCheckbox, ar ? "تطبيع الكلام المصري" : "Egyptian speech normalization");
        AutomationProperties.SetHelpText(VoiceNormalizationCheckbox, ar ? "توسيع الأرقام والتواريخ والأوقات والعملات والروابط والاختصارات مع الحفاظ على التشكيل المكتوب." : "Expands numbers, dates, times, currencies, links and abbreviations while keeping written diacritics.");
        AutomationProperties.SetName(WeatherIconText, ar ? "رمز حالة الطقس" : "Weather condition icon");
        AutomationProperties.SetName(WeatherLocationText, ar ? "مدينة الطقس" : "Weather city");
        AutomationProperties.SetName(VisionAttachmentStatus, ar ? "حالة الصورة المرفقة" : "Attached image status");
        AutomationProperties.SetName(DocumentAttachmentStatus, ar ? "حالة الملف النصي المرفق" : "Attached text file status");
        AutomationProperties.SetName(GameModeButton, ar ? "تفعيل وضع الألعاب اليدوي" : "Turn on manual game mode");
        AutomationProperties.SetHelpText(GameModeButton, ar ? "يفتح HUD فوق سطح المكتب ويوقف المتابعة الاستباقية فقط. التذكيرات التي أنشأتها تستمر كالمعتاد؛ لا يقرأ بيانات اللعبة ولا يتحكم بها." : "Shows a HUD over the desktop and pauses proactive follow-up only. Reminders you created keep working; it does not read or control game data.");
        AutomationProperties.SetName(ProactiveCheckInPrivacyNote, ar ? "حدود خصوصية تذكيرات المتابعة" : "Proactive reminder privacy limits");
        AutomationProperties.SetName(TaskProgressStatus, ar ? "تقدم خطوات المهمة" : "Task step progress");
        AutomationProperties.SetName(LocalAiStatusText, ar ? "حالة نواة ليال والصوت المحلي" : "Layal core and local voice status");
        AutomationProperties.SetName(AudioDeviceStatus, ar ? "حالة أجهزة الصوت" : "Audio device status");
        AutomationProperties.SetName(AudioInputDiagnosticStatus, ar ? "نتيجة اختبار الميكروفون" : "Microphone test result");
        AutomationProperties.SetName(VoiceDeliveryStyleDisclosure, ar ? "حدود نبرة الإلقاء" : "Delivery style limits");
        AutomationProperties.SetName(VoiceDesignDisclosure, ar ? "حدود تصميم الصوت" : "Voice design limits");
        AutomationProperties.SetName(VoiceTutMetricsText, ar ? "مؤشرات أداء VoiceTut" : "VoiceTut performance metrics");
        AutomationProperties.SetName(AssistantPersonaDisclosure, ar ? "حدود نمط الرد" : "Response style limits");
        AutomationProperties.SetName(QuickAskHotkeyStatus, ar ? "حالة تسجيل اختصار السؤال السريع" : "Quick ask shortcut registration status");
        AutomationProperties.SetName(ThemePresetPrivacyNote, ar ? "ملاحظة أولوية التباين العالي" : "High contrast priority note");
        AutomationProperties.SetName(MinimizeWindowButton, ar ? "تصغير النافذة" : "Minimize window");
        AutomationProperties.SetName(MaximizeWindowButton, ar ? "تكبير أو استعادة النافذة" : "Maximize or restore window");
        AutomationProperties.SetName(CloseWindowButton, ar ? "إغلاق النافذة" : "Close window");
    }
}
