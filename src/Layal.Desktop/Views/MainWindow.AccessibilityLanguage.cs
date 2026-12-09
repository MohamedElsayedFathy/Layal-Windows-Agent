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
        ApplyAdditionalControlNames(ar);
    }

    private void ApplyAdditionalControlNames(bool ar)
    {
        // Explicit names cover controls whose visual content is symbolic, templated, or dynamic.
        AutomationProperties.SetName(KeyboardHelpButton, ar ? "مساعدة اختصارات لوحة المفاتيح" : "Keyboard shortcuts help");
        AutomationProperties.SetName(LanguageButton, ar ? "تغيير لغة الواجهة" : "Change interface language");
        AutomationProperties.SetName(ThemeButton, ar ? "تغيير مظهر الواجهة" : "Change interface theme");
        AutomationProperties.SetName(ShowMascotButton, ar ? "إظهار شخصية ليال" : "Show Layal mascot");
        AutomationProperties.SetName(GoChatButton, ar ? "فتح المحادثة" : "Open chat");
        AutomationProperties.SetName(GoSettingsButton, ar ? "فتح إعدادات الاتصال" : "Open connection settings");
        AutomationProperties.SetName(OpenTasksButton, ar ? "فتح المهام" : "Open tasks");
        AutomationProperties.SetName(OpenMemoryButton, ar ? "فتح الذاكرة" : "Open memory");
        AutomationProperties.SetName(CloseChatHistoryButton, ar ? "إغلاق سجل المحادثات" : "Close conversation history");
        AutomationProperties.SetName(ChatHistoryList, ar ? "قائمة المحادثات المحفوظة" : "Saved conversations list");
        AutomationProperties.SetName(ChatHistorySelector, ar ? "اختيار المحادثة الحالية" : "Select current conversation");
        AutomationProperties.SetName(RefreshWeatherButton, ar ? "تحديث بيانات الطقس" : "Refresh weather data");
        AutomationProperties.SetName(QuickAskButton, ar ? "فتح السؤال السريع" : "Open Quick Ask");
        AutomationProperties.SetName(GmailInboxButton, ar ? "فتح بريد Gmail للقراءة فقط" : "Open Gmail read-only inbox");
        AutomationProperties.SetName(PrivacyShieldButton, ar ? "تبديل درع الخصوصية" : "Toggle Privacy Shield");
        AutomationProperties.SetName(IncognitoModeButton, ar ? "تبديل المحادثة الخاصة" : "Toggle private conversation");
        AutomationProperties.SetName(CaptureScreenRegionButton, ar ? "التقاط جزء محدد من الشاشة" : "Capture a selected screen region");
        AutomationProperties.SetName(InspectHoveredElementButton, ar ? "فحص عنصر واجهة محدد" : "Inspect a selected UI element");
        AutomationProperties.SetName(ChooseImageButton, ar ? "اختيار صورة للمعاينة المحلية" : "Choose an image for local preview");
        AutomationProperties.SetName(ClearVisionImageButton, ar ? "إزالة الصورة المرفقة" : "Remove attached image");
        AutomationProperties.SetName(ReadClipboardButton, ar ? "قراءة نص الحافظة بعد الموافقة" : "Read clipboard text after approval");
        AutomationProperties.SetName(PasteClipboardImageButton, ar ? "إرفاق صورة الحافظة بعد الموافقة" : "Attach clipboard image after approval");
        AutomationProperties.SetName(ChooseDocumentButton, ar ? "اختيار مستند محلي" : "Choose a local document");
        AutomationProperties.SetName(ClearDocumentButton, ar ? "إزالة المستند المرفق" : "Remove attached document");
        AutomationProperties.SetName(CameraVisionButton, ar ? "فتح معاينة الكاميرا" : "Open camera preview");
        AutomationProperties.SetName(VoiceConversationButton, ar ? "بدء جلسة محادثة صوتية" : "Start a voice conversation session");
        AutomationProperties.SetName(EndVoiceConversationButton, ar ? "إنهاء جلسة المحادثة الصوتية" : "End the voice conversation session");
        AutomationProperties.SetName(TaskInput, ar ? "وصف المهمة المطلوب تنفيذها" : "Description of the task to perform");
        AutomationProperties.SetName(RunAgentTaskButton, ar ? "تنفيذ المهمة بعد مراجعة الموافقات" : "Run the task after reviewing approvals");
        AutomationProperties.SetName(CancelAgentTaskButton, ar ? "إيقاف المهمة الحالية" : "Cancel the current task");
        AutomationProperties.SetName(CopyTaskLogButton, ar ? "نسخ سجل أحداث المهمة" : "Copy task event log");
        AutomationProperties.SetName(CopyTaskResultButton, ar ? "نسخ نتيجة المهمة" : "Copy task result");
        AutomationProperties.SetName(TaskResult, ar ? "نتيجة تنفيذ المهمة" : "Task execution result");
        AutomationProperties.SetName(ImportSkillButton, ar ? "استيراد حزمة مهارة ZIP" : "Import a ZIP skill package");
        AutomationProperties.SetName(ImportGitHubSkillButton, ar ? "استيراد مهارة من GitHub" : "Import a skill from GitHub");
        AutomationProperties.SetName(RunSkillInSandboxButton, ar ? "تشغيل المهارة داخل Windows Sandbox بعد الموافقة" : "Run the skill inside Windows Sandbox after approval");
        AutomationProperties.SetName(CamerasOpenCameraButton, ar ? "فتح نافذة الكاميرات" : "Open camera window");
        AutomationProperties.SetName(CamerasAutoAnalysisCheckBox, ar ? "التحليل التلقائي للكاميرا غير متاح في هذا العرض" : "Automatic camera analysis is unavailable in this view");
        AutomationProperties.SetName(MemorySearchInput, ar ? "البحث في ملاحظات الذاكرة" : "Search memory notes");
        AutomationProperties.SetName(MemorySearchButton, ar ? "تنفيذ البحث في الذاكرة" : "Search memory");
        AutomationProperties.SetName(NewMemoryButton, ar ? "إنشاء ملاحظة ذاكرة جديدة" : "Create a new memory note");
        AutomationProperties.SetName(ImportMemoryButton, ar ? "استيراد ملاحظات الذاكرة من JSON" : "Import memory notes from JSON");
        AutomationProperties.SetName(ExportMemoryButton, ar ? "تصدير ملاحظات الذاكرة إلى JSON غير مشفر" : "Export memory notes to unencrypted JSON");
        AutomationProperties.SetName(MemoryShowArchivedCheckBox, ar ? "إظهار ملاحظات الذاكرة المؤرشفة" : "Show archived memory notes");
        AutomationProperties.SetName(MemoryCategoryFilter, ar ? "تصفية ملاحظات الذاكرة حسب التصنيف" : "Filter memory notes by category");
        AutomationProperties.SetName(MemoryCategoryInput, ar ? "تصنيف ملاحظة الذاكرة" : "Memory note category");
        AutomationProperties.SetName(MemoryTitleInput, ar ? "عنوان ملاحظة الذاكرة" : "Memory note title");
        AutomationProperties.SetName(MemoryContentInput, ar ? "محتوى ملاحظة الذاكرة" : "Memory note content");
        AutomationProperties.SetName(SaveMemoryButton, ar ? "حفظ ملاحظة الذاكرة" : "Save memory note");
        AutomationProperties.SetName(ArchiveMemoryButton, ar ? "أرشفة ملاحظة الذاكرة" : "Archive memory note");
        AutomationProperties.SetName(DeleteMemoryButton, ar ? "حذف ملاحظة الذاكرة" : "Delete memory note");
        AutomationProperties.SetName(ApiConnectionSearchInput, ar ? "البحث في اتصالات API" : "Search API connections");
        AutomationProperties.SetName(ApiConnectionList, ar ? "قائمة اتصالات API المحفوظة" : "Saved API connections list");
        AutomationProperties.SetName(NewApiConnectionButton, ar ? "إضافة اتصال API جديد" : "Add a new API connection");
        AutomationProperties.SetName(ManageMcpServersButton, ar ? "إدارة خوادم MCP" : "Manage MCP servers");
        AutomationProperties.SetName(ManageDiagnosticsButton, ar ? "فتح التشخيص المحلي" : "Open local diagnostics");
        AutomationProperties.SetName(ApiAdditionalHeadersInput, ar ? "ترويسات HTTP الإضافية للاتصال" : "Additional HTTP headers for the connection");
        AutomationProperties.SetName(ApiInstructionsInput, ar ? "ملاحظات استخدام API غير الموثوقة" : "Untrusted API usage notes");
        AutomationProperties.SetName(SaveApiConnectionButton, ar ? "حفظ اتصال API" : "Save API connection");
        AutomationProperties.SetName(UseAsLayalApiButton, ar ? "استخدام الاتصال كمزود محادثة ليال" : "Use this connection as Layal's chat provider");
        AutomationProperties.SetName(TestApiConnectionButton, ar ? "اختبار اتصال API" : "Test API connection");
        AutomationProperties.SetName(DeleteApiConnectionButton, ar ? "حذف اتصال API المحدد" : "Delete the selected API connection");
        AutomationProperties.SetName(UseMyLocationButton, ar ? "طلب استخدام الموقع التقريبي من Windows" : "Request approximate location from Windows");
        AutomationProperties.SetName(WeatherLocationInput, ar ? "إدخال مدينة الطقس يدويًا" : "Enter the weather city manually");
        AutomationProperties.SetName(SaveWeatherLocationButton, ar ? "حفظ مدينة الطقس اليدوية" : "Save the manual weather city");
        AutomationProperties.SetName(LocalChatModelBaseUrlInput, ar ? "عنوان نموذج المحادثة المحلي" : "Local chat model endpoint");
        AutomationProperties.SetName(LocalChatModelIdInput, ar ? "معرف نموذج المحادثة المحلي" : "Local chat model identifier");
        AutomationProperties.SetName(SaveLocalChatModelButton, ar ? "حفظ إعدادات نموذج المحادثة المحلي" : "Save local chat model settings");
        AutomationProperties.SetName(TestLocalChatModelButton, ar ? "اختبار نموذج المحادثة المحلي" : "Test local chat model");
        AutomationProperties.SetName(SetupLocalChatModelButton, ar ? "تجهيز نموذج المحادثة المحلي" : "Set up the local chat model");
        AutomationProperties.SetName(AudioInputDeviceSelector, ar ? "اختيار جهاز إدخال الصوت والميكروفون" : "Select audio input and microphone device");
        AutomationProperties.SetName(AudioOutputDeviceSelector, ar ? "اختيار جهاز إخراج الصوت والسماعة" : "Select audio output and speaker device");
        AutomationProperties.SetName(RefreshAudioDevicesButton, ar ? "تحديث قائمة أجهزة الصوت" : "Refresh audio device list");
        AutomationProperties.SetName(TestMicrophoneButton, ar ? "اختبار تسجيل الميكروفون" : "Test microphone recording");
        AutomationProperties.SetName(VoiceDeliveryStyleSelector, ar ? "اختيار أسلوب إلقاء الصوت" : "Select voice delivery style");
        AutomationProperties.SetName(VoiceDesignInstructionInput, ar ? "تعليمات تصميم صوت ليال" : "Layal voice design instructions");
        AutomationProperties.SetName(AssistantPersonaSelector, ar ? "اختيار شخصية الرد" : "Select assistant response persona");
        AutomationProperties.SetName(CharacterDisplayModeSelector, ar ? "اختيار نمط عرض الشخصية" : "Select character display mode");
        AutomationProperties.SetName(AlwaysOnTopCheckbox, ar ? "إبقاء شخصية ليال فوق النوافذ" : "Keep Layal above other windows");
        AutomationProperties.SetName(AnimationsCheckbox, ar ? "تفعيل حركة الشخصية" : "Enable character animations");
        AutomationProperties.SetName(PerformanceModeCheckbox, ar ? "تفعيل وضع الأداء" : "Enable performance mode");
        AutomationProperties.SetName(PerformanceMetricsButton, ar ? "قياس موارد ليال الآن" : "Measure Layal resources now");
    }
}
