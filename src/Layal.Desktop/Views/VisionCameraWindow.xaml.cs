using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OpenCvSharp;
using Layal.Services;

namespace Layal.Views;

/// <summary>Captures a local webcam preview and emits still JPEG frames only on request.</summary>
public partial class VisionCameraWindow : System.Windows.Window
{
    private readonly bool _isArabic;
    // OpenCV CAP_PROP_READ_TIMEOUT_MSEC identifier (the pinned wrapper lacks the enum name).
    private const int CaptureReadTimeoutProperty = 54;
    private readonly OnvifCameraDiscoveryService _onvifDiscovery = new();
    private readonly CameraRecordingService _cameraRecording = new();
    private readonly ObservableCollection<OnvifCameraDevice> _discoveredCameras = new();
    private VideoCapture? _capture;
    private bool _isNetworkCamera;
    private bool _switchingSource;
    // Semantic still-image analysis is separately consented and local-only; geometric signal analysis is user-triggered.
    private readonly bool _localVisionAvailable;
    private readonly bool _localSpeechAvailable;
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly DispatcherTimer _observationTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly DispatcherTimer _performanceSampleTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly PerformanceBudgetController _performanceBudgetController = new();
    private bool _performanceSampleInProgress;
    private readonly CancellationTokenSource _lifetimeCancellation = new();
    private readonly CancellationToken _lifetimeToken;
    private byte[]? _latestJpeg;
    private byte[]? _lastApprovedMotionFrame;
    private readonly LocalMotionRegionTracker _motionRegionTracker = new();
    private readonly LocalMotionTrackingSession _motionTrackingSession = new();
    private CancellationTokenSource _motionTrackingCancellation = new();
    private Task? _motionTrackingTask;
    private bool _motionTrackingInProgress;
    private DateTimeOffset _nextMotionAnalysisUtc;
    private bool _captureReady;
    private bool _frameReadInProgress;
    private Task<byte[]?>? _frameReadTask;
    private bool _isClosing;

    public bool CameraIsRunning => _captureReady && IsVisible;
    public bool IsNetworkCamera => _isNetworkCamera;
    public bool SpeakAutomaticObservations => SpeakCameraObservationsCheckBox.IsChecked == true;

    public event Action<bool>? CameraStatusChanged;
    public event Action<byte[]>? AnalyzeRequested;
    public event Action<byte[]>? ScanSurroundingsRequested;
    public event Action<byte[]>? ObserveRequested;
    public event Action<bool>? AutomaticObservationChanged;

    public VisionCameraWindow(bool isArabic, bool localVisionAvailable = false, bool localSpeechAvailable = false)
    {
        _isArabic = isArabic;
        _localVisionAvailable = localVisionAvailable;
        _localSpeechAvailable = localSpeechAvailable;
        _lifetimeToken = _lifetimeCancellation.Token;
        InitializeComponent();
        LayalWindowChrome.ApplyGlass(this, isArabic);
        ApplyLanguage();
        // Keep local analysis controls connected to their consent-checked handlers.
        AnalyzeCurrentFrameButton.Click += AnalyzeCurrentFrameButton_Click;
        ScanSurroundingsButton.Click += ScanSurroundingsButton_Click;
        DiscoveredCamerasSelector.ItemsSource = _discoveredCameras;
        _previewTimer.Tick += PreviewTimer_Tick;
        _observationTimer.Tick += ObservationTimer_Tick;
        _performanceSampleTimer.Tick += PerformanceSampleTimer_Tick;
        Loaded += VisionCameraWindow_Loaded;
        Closed += VisionCameraWindow_Closed;
    }

    private void ApplyLanguage()
    {
        AutomationProperties.SetName(this, _isArabic ? "نافذة الرؤية بالكاميرا" : "Camera vision window");
        Title = _isArabic ? "الرؤية بالكاميرا" : "Camera vision";
        VisionPrivacyText.Text = _localVisionAvailable
            ? (_isArabic
                ? "يمكن إرسال اللقطة يدويًا إلى النموذج المحلي على هذا الجهاز فقط بعد موافقة منفصلة. لا يوجد إرسال سحابي أو حفظ تلقائي للصورة. قد لا يدعم النموذج المختار الصور؛ عندها ستظهر رسالة خطأ دون fallback خارجي."
                : "A still image can be sent manually to the local model on this device only after separate approval. There is no cloud upload or automatic image storage. The selected model may not support vision; unsupported requests fail without an external fallback.")
            : (_isArabic
                ? "هذه نافذة معاينة محلية فقط. جهّز نموذج محادثة محليًا بعنوان loopback لدعم تحليل الصور؛ لا تُرسل أي صورة إلى نموذج أو جهة خارجية الآن."
                : "This is a local preview only. Configure a loopback local chat model to enable image analysis; no image is sent to a model or external service right now.");
        ContinuousObservationCheckBox.Content = _localVisionAvailable
            ? (_isArabic ? "تحليل محلي تلقائي كل 10 ثوانٍ" : "Local automatic analysis every 10 seconds")
            : (_isArabic ? "التحليل التلقائي غير متاح" : "Automatic analysis unavailable");
        AnalyzeCurrentFrameButton.Content = _isArabic ? "تحليل اللقطة محليًا" : "Analyze frame locally";
        SpeakCameraObservationsCheckBox.Content = _localSpeechAvailable
            ? (_isArabic ? "نطق الملاحظات بالصوت المحلي" : "Speak observations with local voice")
            : (_isArabic ? "النطق التلقائي غير متاح؛ جهّز الصوت المحلي" : "Automatic speech unavailable; set up local speech");
        ScanSurroundingsButton.Content = _isArabic ? "وصف المكان محليًا" : "Describe surroundings locally";
        AnalyzeSceneSignalsButton.Content = _isArabic ? "تحليل بنية المشهد" : "Analyze scene structure";
        MotionTrackingCheckBox.Content = _isArabic ? "تتبع الحركة محليًا" : "Track motion locally";
        AutomationProperties.SetHelpText(MotionTrackingCheckBox, _isArabic
            ? "بعد موافقة مستقلة، يقارن إطارات الكاميرا محليًا بحد أقصى مرتين في الثانية. لا يحفظ الصور ولا يرسلها إلى نموذج أو شبكة، ولا يتعرف على الأشخاص أو الأشياء."
            : "After separate consent, compares camera frames locally at no more than two frames per second. Images are not saved or sent to a model or network; people and objects are not identified.");
        MotionTrackingCheckBox.IsEnabled = false;
        ContinuousObservationCheckBox.IsEnabled = _localVisionAvailable;
        AnalyzeCurrentFrameButton.IsEnabled = false;
        AnalyzeSceneSignalsButton.IsEnabled = false;
        ScanSurroundingsButton.IsEnabled = false;
        SpeakCameraObservationsCheckBox.IsEnabled = _localVisionAvailable && _localSpeechAvailable;
        AutomationProperties.SetName(SpeakCameraObservationsCheckBox, _isArabic
            ? "نطق الملاحظات البصرية بالصوت المحلي"
            : "Speak visual observations with local voice");
        AutomationProperties.SetHelpText(SpeakCameraObservationsCheckBox, _localSpeechAvailable
            ? (_isArabic
                ? "عند تفعيل الخيار، تُنطق نتائج التحليل الدوري باستخدام الصوت المحلي فقط؛ لا يُستخدم صوت سحابي."
                : "When enabled, periodic analysis results are spoken using local speech only; no cloud voice is used.")
            : (_isArabic
                ? "جهّز موارد الصوت المحلي لتفعيل نطق الملاحظات."
                : "Set up local speech resources to enable spoken observations."));
        AutomationProperties.SetName(AnalyzeSceneSignalsButton, _isArabic ? "تحليل بنية المشهد محليًا" : "Analyze scene structure locally");
        AutomationProperties.SetHelpText(AnalyzeSceneSignalsButton, _isArabic
            ? "بعد موافقتك، يقيس الإطار الحالي ويقارنه بآخر إطار وافقت على تحليله لتتبع مناطق التغير الهندسية محليًا. يُحتفظ بالإطار السابق في الذاكرة فقط حتى تغيير المصدر أو إيقاف الخصوصية أو إغلاق النافذة. لا يصنف أشياء أو أشخاصًا."
            : "After consent, measures the current frame and compares it with the last frame you approved to track geometric change regions locally. The prior frame stays in memory only until the source changes, privacy stops, or the window closes. No objects or people are classified.");
        AutomationProperties.SetName(ScanSurroundingsButton, _isArabic ? "وصف المكان باستخدام النموذج المحلي" : "Describe surroundings with local model");
        AutomationProperties.SetHelpText(ScanSurroundingsButton, _isArabic
            ? "يرسل لقطة ثابتة واحدة إلى النموذج المحلي فقط بعد موافقة صريحة؛ لا يوجد fallback سحابي."
            : "Sends one still image to the local model only after explicit approval; no cloud fallback is available.");
        CloseCameraButton.Content = _isArabic ? "إيقاف الكاميرا" : "Stop camera";
        StartRecordingButton.Content = _isArabic ? "بدء تسجيل الفيديو" : "Start video recording";
        StopRecordingButton.Content = _isArabic ? "إيقاف التسجيل" : "Stop recording";
        OpenRecordingFolderButton.Content = _isArabic ? "فتح مجلد التسجيلات" : "Open recordings folder";
        AutomationProperties.SetName(OpenRecordingFolderButton, _isArabic ? "فتح مجلد تسجيلات الكاميرا" : "Open camera recordings folder");
        AutomationProperties.SetHelpText(OpenRecordingFolderButton, _isArabic
            ? "يفتح مجلد المقاطع المحلية لنسخها أو حذفها يدويًا؛ لا تحذف ليال أي تسجيل تلقائيًا."
            : "Opens the local clips folder for manual export or deletion; Layal never auto-deletes recordings.");
        AutomationProperties.SetName(StartRecordingButton, _isArabic ? "بدء تسجيل فيديو محلي" : "Start local video recording");
        AutomationProperties.SetHelpText(StartRecordingButton, _isArabic
            ? "بعد الموافقة يسجل فيديو صامتًا محليًا بحد أقصى خمس دقائق أو 100 ميجابايت للمقطع و500 ميجابايت إجمالًا."
            : "After consent, records silent local video for up to five minutes or 100 MiB.");
        AutomationProperties.SetName(StopRecordingButton, _isArabic ? "إيقاف تسجيل الفيديو المحلي" : "Stop local video recording");
        UpdateCameraRecordingControls();
        ScanNetworkCamerasButton.Content = _isArabic ? "فحص كاميرات الشبكة المحلية" : "Scan local network cameras";
        UseLocalCameraButton.Content = _isArabic ? "استخدام كاميرا الكمبيوتر" : "Use computer camera";
        ConnectNetworkCameraButton.Content = _isArabic ? "الاتصال بالكاميرا" : "Connect to camera";
        ManualRtspAddressInput.ToolTip = _isArabic
            ? "مثال: rtsp://192.168.1.20:554/path — من دون اسم مستخدم أو كلمة مرور"
            : "Example: rtsp://192.168.1.20:554/path — no username or password in the URL";
        AutomationProperties.SetName(ManualRtspAddressInput, _isArabic ? "عنوان RTSP المحلي لكاميرا مصرح بها" : "Local RTSP address for an authorized camera");
        AutomationProperties.SetHelpText(ManualRtspAddressInput, _isArabic
            ? "استخدم عنوانًا على شبكة خاصة محلية فقط؛ أدخل بيانات الدخول في الحقول المنفصلة."
            : "Use an address on a private local network only; enter credentials in separate fields.");
        NetworkCameraHelpText.Text = _isArabic
            ? "الفحص يبحث عن أجهزة تعلن دعم ONVIF على الشبكة المحلية فقط. يمكنك بدلًا من ذلك إدخال عنوان RTSP محلي من مسؤول الكاميرا. لا تُفتح أي كاميرا حتى تؤكد الاتصال ببيانات دخول صحيحة. لا يُحفظ اسم المستخدم أو كلمة المرور. قد لا يكون RTSP/HTTP مشفرًا."
            : "Discovery searches the local network only for devices advertising ONVIF. Alternatively, enter a private-network RTSP address supplied by the camera administrator. A stream opens only after you confirm valid credentials. Credentials are not saved. RTSP/HTTP may be unencrypted.";
        AutomationProperties.SetName(ScanNetworkCamerasButton, _isArabic ? "فحص كاميرات ONVIF على الشبكة المحلية" : "Scan local network for ONVIF cameras");
        AutomationProperties.SetHelpText(ScanNetworkCamerasButton, _isArabic
            ? "يرسل طلب اكتشاف ONVIF على الشبكة المحلية فقط؛ لا يحاول تخمين كلمات المرور أو فتح بث الكاميرا."
            : "Sends a local ONVIF discovery probe only; it does not guess passwords or open a camera stream.");
        AutomationProperties.SetName(DiscoveredCamerasSelector, _isArabic ? "الكاميرات المكتشفة على الشبكة المحلية" : "Discovered local-network cameras");
        AutomationProperties.SetName(CameraUsernameInput, _isArabic ? "اسم مستخدم كاميرا الشبكة" : "Network camera username");
        AutomationProperties.SetName(CameraPasswordInput, _isArabic ? "كلمة مرور كاميرا الشبكة" : "Network camera password");
        AutomationProperties.SetHelpText(CameraPasswordInput, _isArabic
            ? "تُستخدم مؤقتًا للاتصال بالكاميرا المختارة ولا تُحفظ في الإعدادات."
            : "Used temporarily to connect to the selected camera and never saved in settings.");
        AutomationProperties.SetName(ConnectNetworkCameraButton, _isArabic ? "الاتصال بكاميرا الشبكة المختارة" : "Connect to selected network camera");
        AutomationProperties.SetHelpText(ConnectNetworkCameraButton, _isArabic
            ? "يتطلب بيانات دخول صالحة وصلاحية ONVIF؛ لا توجد محاولة لتجاوز المصادقة."
            : "Requires valid credentials and ONVIF permission; authentication is never bypassed.");
        CameraStatusText.Text = _isArabic ? "جارٍ تهيئة الكاميرا..." : "Preparing camera...";
        AutomationProperties.SetName(CameraPreview, _isArabic ? "المعاينة المباشرة للكاميرا" : "Live camera preview");
        AutomationProperties.SetName(ContinuousObservationCheckBox, _isArabic ? "إرسال لقطة للتحليل المحلي كل عشر ثوانٍ" : "Send a still for local analysis every ten seconds");
        AutomationProperties.SetHelpText(ContinuousObservationCheckBox, _localVisionAvailable
            ? (_isArabic
                ? "يتطلب موافقة مستقلة للجلسة؛ ترسل اللقطات إلى عنوان النموذج المحلي فقط، ويمكن إيقافها بإلغاء الاختيار."
                : "Requires separate session approval; frames go only to the configured local model and can be stopped by unchecking.")
            : (_isArabic ? "جهّز نموذجًا محليًا يدعم الصور لتفعيل هذا الخيار." : "Configure an image-capable local model to enable this option."));
        AutomationProperties.SetName(AnalyzeCurrentFrameButton, _isArabic ? "تحليل اللقطة الحالية محليًا" : "Analyze current frame locally");
        AutomationProperties.SetHelpText(AnalyzeCurrentFrameButton, _isArabic
            ? "يعالج اللقطة باستخدام النموذج المحلي المختار فقط وبعد موافقة منفصلة."
            : "Processes the still image with the selected local model only, after separate approval.");
        AutomationProperties.SetName(CameraStatusText, _isArabic ? "حالة الكاميرا" : "Camera status");
        RtspAddressLabel.Text = _isArabic ? "عنوان RTSP (اختياري)" : "RTSP address (optional)";
        CameraUsernameLabel.Text = _isArabic ? "اسم المستخدم" : "Username";
        CameraPasswordLabel.Text = _isArabic ? "كلمة المرور" : "Password";
    }

    private async void VisionCameraWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (!PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
        {
            CameraStatusText.Text = _isArabic
                ? "درع الخصوصية مفعّل؛ لم تُفتح الكاميرا."
                : "The privacy shield is active; the camera was not opened.";
            StopForPrivacyShield();
            return;
        }
        if (_switchingSource || _captureReady) return;

        _switchingSource = true;
        UseLocalCameraButton.IsEnabled = false;
        ScanNetworkCamerasButton.IsEnabled = false;
        ConnectNetworkCameraButton.IsEnabled = false;
        CameraStatusText.Text = _isArabic ? "جارٍ فتح كاميرا الكمبيوتر..." : "Opening the computer camera...";
        VideoCapture? candidate = null;
        try
        {
            candidate = new VideoCapture();
            var opened = await OpenLocalCaptureAsync(candidate, () => candidate = null, _lifetimeToken);
            _lifetimeToken.ThrowIfCancellationRequested();
            if (_isClosing || !PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
                return;
            if (!opened)
                throw new InvalidOperationException(_isArabic
                    ? "تعذر فتح الكاميرا. تحقق من توصيلها وإذن Windows وعدم استخدامها من تطبيق آخر."
                    : "Could not open the camera. Check its connection, Windows privacy permission, and whether another app is using it.");

            _capture = candidate;
            candidate = null;
            _captureReady = true;
            _isNetworkCamera = false;
            ClearLatestFrame();
            StartPreviewTimers();
            CameraStatusText.Text = _isArabic
                ? "الكاميرا نشطة محليًا — لم تُرسل أي صورة بعد."
                : "Camera is previewing locally — no image has been sent yet.";
            CameraStatusChanged?.Invoke(true);
        }
        catch (OperationCanceledException)
        {
            if (!_isClosing)
                CameraStatusText.Text = _isArabic ? "تم إلغاء فتح الكاميرا." : "Camera startup was cancelled.";
        }
        catch (Exception ex)
        {
            if (!_isClosing)
            {
                _captureReady = false;
                CameraStatusText.Text = (_isArabic ? "تعذر تشغيل الكاميرا: " : "Could not start camera: ") + SafeCameraError(ex);
                AnalyzeCurrentFrameButton.IsEnabled = false;
                CameraStatusChanged?.Invoke(false);
            }
        }
        finally
        {
            candidate?.Dispose();
            if (!_isClosing)
            {
                _switchingSource = false;
                UseLocalCameraButton.IsEnabled = true;
                ScanNetworkCamerasButton.IsEnabled = true;
                ConnectNetworkCameraButton.IsEnabled = true;
            }
        }
    }

    private void StartPreviewTimers()
    {
        _previewTimer.Start();
        _performanceSampleTimer.Start();
    }

    private async void PerformanceSampleTimer_Tick(object? sender, EventArgs e)
    {
        if (_performanceSampleInProgress || !_captureReady || _isClosing)
            return;

        _performanceSampleInProgress = true;
        try
        {
            // Sample only the Layal process. No other processes, screen contents, or GPU identifiers are queried.
            var measurement = await PerformanceMetricsService.MeasureCurrentProcessAsync(
                TimeSpan.FromMilliseconds(150),
                _lifetimeToken);
            if (_isClosing || !_captureReady)
                return;

            var budget = _performanceBudgetController.Observe(measurement);
            ApplyPerformanceBudget(budget);
            AppRuntime.DiagnosticsService?.Record(
                "performance",
                "camera_budget_updated",
                metadata: new Dictionary<string, string>
                {
                    ["load_level"] = budget.LoadLevel.ToString(),
                    ["process_cpu_percent"] = measurement.CpuPercent.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                    ["process_private_bytes"] = measurement.PrivateBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["preview_interval_ms"] = budget.CameraPreviewInterval.TotalMilliseconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture),
                    ["observation_interval_seconds"] = budget.CameraObservationInterval.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                },
                duration: measurement.SamplingDuration);
        }
        catch (OperationCanceledException) when (_lifetimeToken.IsCancellationRequested || _isClosing)
        {
            // Closing the camera or enabling Privacy Shield cancels the in-flight sample.
        }
        catch (Exception exception)
        {
            // A failed telemetry sample is not evidence of low load. Fail closed and reduce work immediately.
            var budget = _performanceBudgetController.FailClosed();
            ApplyPerformanceBudget(budget);
            AppRuntime.DiagnosticsService?.RecordException(
                "camera_performance_sample_failed",
                exception,
                "performance",
                DiagnosticSeverity.Warning);
        }
        finally
        {
            _performanceSampleInProgress = false;
        }
    }

    private void ApplyPerformanceBudget(AdaptivePerformanceBudget budget)
    {
        _previewTimer.Interval = budget.CameraPreviewInterval;
        _observationTimer.Interval = budget.CameraObservationInterval;
        UpdateObservationCadenceLabel(budget);
    }

    private void UpdateObservationCadenceLabel(AdaptivePerformanceBudget budget)
    {
        var seconds = (int)budget.CameraObservationInterval.TotalSeconds;
        ContinuousObservationCheckBox.Content = budget.LoadLevel switch
        {
            PerformanceLoadLevel.Normal => _isArabic
                ? "تحليل محلي تلقائي كل 10 ثوانٍ"
                : "Local automatic analysis every 10 seconds",
            PerformanceLoadLevel.Elevated => _isArabic
                ? "تحليل محلي تلقائي كل 15 ثانية (تخفيف الحمل)"
                : "Local automatic analysis every 15 seconds (reduced load)",
            _ => _isArabic
                ? "تحليل محلي تلقائي كل 30 ثانية (حمل مرتفع)"
                : "Local automatic analysis every 30 seconds (high load)"
        };
        AutomationProperties.SetHelpText(ContinuousObservationCheckBox, _isArabic
            ? $"تُرسل لقطة ثابتة إلى النموذج المحلي فقط كل {seconds} ثانية حسب حمل ليال؛ ألغِ الاختيار لإيقاف الإرسال."
            : $"A still frame is sent only to the local model every {seconds} seconds, adjusted to Layal's process load. Uncheck to stop sending.");
    }

    private async void PreviewTimer_Tick(object? sender, EventArgs e)
    {
        if (!PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
        {
            StopForPrivacyShield();
            return;
        }
        if (!_captureReady || _isClosing || _frameReadInProgress) return;
        var source = _capture;
        if (source is null) return;

        _frameReadInProgress = true;
        var readTask = Task.Run<byte[]?>(() =>
        {
            using var frame = new Mat();
            using var displayFrame = new Mat();
            if (!source.Read(frame) || frame.Empty()) return null;

            var scale = Math.Min(1d, Math.Min(1280d / frame.Width, 900d / frame.Height));
            if (scale < 1d)
            {
                Cv2.Resize(frame, displayFrame,
                    new OpenCvSharp.Size(Math.Max(1, (int)(frame.Width * scale)), Math.Max(1, (int)(frame.Height * scale))),
                    0, 0, InterpolationFlags.Area);
            }
            else
            {
                frame.CopyTo(displayFrame);
            }

            Cv2.ImEncode(".jpg", displayFrame, out var bytes,
                new ImageEncodingParam(ImwriteFlags.JpegQuality, 84));
            return bytes.Length == 0 ? null : bytes;
        });
        _frameReadTask = readTask;

        try
        {
            var bytes = await readTask;
            if (bytes is null) return;
            if (_isClosing || !_captureReady || !ReferenceEquals(source, _capture) ||
                !PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
            {
                PrivacyShieldPolicy.ClearCapturedBuffer(bytes);
                if (!_isClosing) StopForPrivacyShield();
                return;
            }

            ClearLatestFrame(resetMotionHistory: false);
            _latestJpeg = bytes;
            if (_cameraRecording.IsRecording &&
                !_cameraRecording.WriteJpegFrame(
                    bytes,
                    AppRuntime.Settings.PrivacyShieldEnabled,
                    AppRuntime.IsExiting,
                    _isClosing))
            {
                CameraStatusText.Text = _isArabic
                    ? "تم إيقاف التسجيل تلقائيًا بسبب حد المدة/الحجم أو تغير حالة الخصوصية."
                    : "Recording stopped automatically due to a duration/size limit or privacy lifecycle change.";
            }
            using var stream = new MemoryStream(bytes, writable: false);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            CameraPreview.Source = bitmap;
            MotionTrackingCheckBox.IsEnabled = true;
            if (MotionTrackingCheckBox.IsChecked == true && !_motionTrackingInProgress)
                _motionTrackingTask = UpdateMotionTrackingAsync(bytes);
            AnalyzeCurrentFrameButton.IsEnabled = _localVisionAvailable;
            AnalyzeSceneSignalsButton.IsEnabled = true;
            ScanSurroundingsButton.IsEnabled = _localVisionAvailable;
            UpdateCameraRecordingControls();
        }
        catch (Exception ex)
        {
            if (_cameraRecording.IsRecording)
                StopCameraRecording();
            if (!_isClosing && ReferenceEquals(source, _capture))
                CameraStatusText.Text = (_isArabic ? "تعذر قراءة/تسجيل إطار الكاميرا: " : "Could not read/record a camera frame: ") + SafeCameraError(ex);
        }
        finally
        {
            _frameReadInProgress = false;
            if (ReferenceEquals(_frameReadTask, readTask))
                _frameReadTask = null;
        }
    }

    private async Task PausePreviewAndWaitForFrameAsync()
    {
        _previewTimer.Stop();
        var currentRead = _frameReadTask;
        if (currentRead is null) return;
        try { await currentRead; }
        catch { /* the preview handler reports recoverable frame errors */ }
    }

    private async void ScanNetworkCamerasButton_Click(object sender, RoutedEventArgs e)
    {
        if (_switchingSource || !PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
            return;

        var consent = LayalDialogService.Show(this,
            _isArabic
                ? "سيُرسل التطبيق طلب اكتشاف ONVIF متعدد الإرسال إلى الشبكة المحلية لاكتشاف الأجهزة التي تعلن أنها كاميرات. لن يُجرّب كلمات مرور أو يفتح البث أثناء الفحص. لا تتابع إلا إذا كنت مخولًا بفحص هذه الشبكة. هل تريد المتابعة؟"
                : "The app will send an ONVIF multicast discovery probe on the local network to find devices advertising camera services. It will not try passwords or open streams during discovery. Continue only if you are authorized to scan this network. Continue?",
            _isArabic ? "تأكيد فحص الشبكة المحلية" : "Confirm local network scan",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (consent != MessageBoxResult.Yes) return;
        if (_switchingSource || !PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
            return;

        _switchingSource = true;
        ScanNetworkCamerasButton.IsEnabled = false;
        ConnectNetworkCameraButton.IsEnabled = false;
        UseLocalCameraButton.IsEnabled = false;
        CameraStatusText.Text = _isArabic ? "جارٍ البحث عن كاميرات ONVIF محلية لمدة تصل إلى 4 ثوانٍ..." : "Searching for local ONVIF cameras for up to 4 seconds...";
        try
        {
            var cameras = await _onvifDiscovery.DiscoverAsync(TimeSpan.FromSeconds(4), _lifetimeToken);
            _lifetimeToken.ThrowIfCancellationRequested();
            if (_isClosing) return;
            _discoveredCameras.Clear();
            foreach (var camera in cameras)
                _discoveredCameras.Add(camera);
            if (_discoveredCameras.Count > 0)
            {
                DiscoveredCamerasSelector.SelectedIndex = 0;
                CameraStatusText.Text = _isArabic
                    ? $"عُثر على {_discoveredCameras.Count} جهاز ONVIF على الشبكة المحلية. اختر جهازًا واتصل به ببيانات دخول مصرح بها."
                    : $"Found {_discoveredCameras.Count} local ONVIF device(s). Select one and connect with authorized credentials.";
            }
            else
            {
                CameraStatusText.Text = _isArabic
                    ? "لم يُعثر على كاميرات ONVIF. قد تكون الشبكة تمنع multicast أو قد لا تدعم الكاميرا ONVIF. يمكنك استخدام عنوان RTSP الذي يوفره مسؤول الكاميرا لاحقًا."
                    : "No ONVIF cameras were discovered. The network may block multicast, or the camera may not support ONVIF.";
            }
        }
        catch (OperationCanceledException)
        {
            if (!_isClosing)
                CameraStatusText.Text = _isArabic ? "تم إيقاف فحص الشبكة." : "Network scan was cancelled.";
        }
        catch (Exception ex)
        {
            if (!_isClosing)
                CameraStatusText.Text = (_isArabic ? "تعذر فحص الشبكة المحلية: " : "Local network scan failed: ") + ex.Message;
        }
        finally
        {
            if (!_isClosing)
            {
                _switchingSource = false;
                ScanNetworkCamerasButton.IsEnabled = true;
                ConnectNetworkCameraButton.IsEnabled = true;
                UseLocalCameraButton.IsEnabled = true;
            }
        }
    }

    private async void ConnectNetworkCameraButton_Click(object sender, RoutedEventArgs e)
    {
        if (_switchingSource || !PrivacyShieldPolicy.CanStartCapture(
                AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting)) return;

        var manualAddress = ManualRtspAddressInput.Text.Trim();
        var camera = string.IsNullOrWhiteSpace(manualAddress)
            ? DiscoveredCamerasSelector.SelectedItem as OnvifCameraDevice
            : null;
        Uri? manualStreamUri = null;
        var cameraName = camera?.DisplayName ?? string.Empty;
        if (camera is null)
        {
            if (!Uri.TryCreate(manualAddress, UriKind.Absolute, out var parsedStream) ||
                parsedStream.Scheme is not ("rtsp" or "rtsps") ||
                !string.IsNullOrEmpty(parsedStream.UserInfo) ||
                !OnvifCameraDiscoveryService.IsPrivateCameraEndpointHost(parsedStream.Host) ||
                !string.IsNullOrEmpty(parsedStream.Fragment))
            {
                CameraStatusText.Text = _isArabic
                    ? "اختر كاميرا ONVIF مكتشفة أو أدخل عنوان RTSP/RTSPS بعنوان IP خاص محلي ومن دون بيانات دخول داخل الرابط."
                    : "Select a discovered ONVIF camera or enter an RTSP/RTSPS URL with a private local IP and no embedded credentials.";
                return;
            }
            manualStreamUri = parsedStream;
            cameraName = parsedStream.Host;
        }

        var username = CameraUsernameInput.Text.Trim();
        var password = CameraPasswordInput.Password;
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            CameraStatusText.Text = _isArabic ? "أدخل اسم المستخدم وكلمة المرور المصرح بهما لهذه الكاميرا." : "Enter the authorized username and password for this camera.";
            return;
        }

        var isHttp = camera is not null &&
                     Uri.TryCreate(camera.DeviceServiceAddress, UriKind.Absolute, out var deviceUri) &&
                     deviceUri.Scheme == Uri.UriSchemeHttp;
        var usesRtspWithoutTls = manualStreamUri?.Scheme == "rtsp" || camera is not null;
        var transportWarning = isHttp || usesRtspWithoutTls
            ? (_isArabic
                ? "تحذير: جزء من الاتصال يستخدم HTTP/RTSP غير المشفر وقد تكون بيانات الدخول أو الفيديو معرضة على الشبكة. "
                : "Warning: HTTP/RTSP transport is unencrypted and credentials or video may be exposed on the network. ")
            : string.Empty;
        var consent = LayalDialogService.Show(this,
            _isArabic
                ? $"سيتم الاتصال بالكاميرا المحلية {cameraName} باستخدام بيانات الدخول التي أدخلتها" +
                  (camera is not null ? " وطلب عنوان بث ONVIF." : " وفتح عنوان RTSP الذي أدخلته.") +
                  " ستظل المعاينة على هذا الكمبيوتر. يمكن طلب تحليل لقطة ثابتة يدويًا بعد موافقة منفصلة، وستُرسل فقط إلى نموذج صور محلي مُعد عبر loopback؛ لن يحدث إرسال سحابي أو حفظ تلقائي للصورة. التحليل الدوري كل 10 ثوانٍ يحتاج موافقة مستقلة أخرى. لا تُحفظ بيانات الدخول. " +
                  transportWarning + "هل لديك صلاحية مشاهدة هذا البث وتريد المتابعة؟"
                : $"The app will connect to local camera {cameraName} using the credentials you entered" +
                  (camera is not null ? " and request its ONVIF stream URI." : " and open the RTSP address you supplied.") +
                  " Preview stays on this computer. A still frame can be analyzed manually after separate approval and is sent only to the configured local image model through loopback; there is no cloud upload or automatic image storage. Automatic observation every 10 seconds requires a second, separate approval. Credentials are not saved. " +
                  transportWarning + "Are you authorized to view this stream and do you want to continue?",
            _isArabic ? "تأكيد اتصال بكاميرا الشبكة" : "Confirm network camera connection",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (consent != MessageBoxResult.Yes)
        {
            CameraPasswordInput.Clear();
            return;
        }
        if (!PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
        {
            CameraPasswordInput.Clear();
            return;
        }

        StopMotionTracking(resetCheckbox: true);
        StopCameraRecording();
        _switchingSource = true;
        ConnectNetworkCameraButton.IsEnabled = false;
        ScanNetworkCamerasButton.IsEnabled = false;
        UseLocalCameraButton.IsEnabled = false;
        CameraStatusText.Text = _isArabic ? "جارٍ التحقق من صلاحية الكاميرا وفتح البث..." : "Authenticating to the camera and opening the stream...";
        VideoCapture? candidate = null;
        try
        {
            Uri streamUri;
            if (camera is not null)
                streamUri = await _onvifDiscovery.GetAuthenticatedStreamUriAsync(camera, username, password, _lifetimeToken);
            else
                streamUri = manualStreamUri!;

            _lifetimeToken.ThrowIfCancellationRequested();
            if (_isClosing) return;
            var authenticatedAddress = OnvifCameraDiscoveryService.BuildAuthenticatedStreamAddress(streamUri, username, password);
            candidate = new VideoCapture();
            var openingCapture = candidate;
            var opened = await OpenNetworkCaptureAsync(
                openingCapture, authenticatedAddress, () => candidate = null, _lifetimeToken);
            _lifetimeToken.ThrowIfCancellationRequested();
            if (_isClosing) return;
            if (!opened)
                throw new InvalidOperationException(_isArabic
                    ? "تعذر فتح بث RTSP. تحقق من مسار البث وإعدادات الترميز وصلاحيات المشاهدة."
                    : "The RTSP stream could not be opened. Check the stream path, codec, and viewing permissions.");

            StopAutomaticObservation();
            await PausePreviewAndWaitForFrameAsync();
            var previous = _capture;
            _capture = candidate;
            candidate = null;
            _captureReady = true;
            _isNetworkCamera = true;
            ClearLatestFrame();
            try { previous?.Release(); } catch { }
            previous?.Dispose();
            CameraStatusText.Text = _isArabic
                ? "بث كاميرا الشبكة متصل للمعاينة المحلية فقط؛ الرؤية المستقلة غير متاحة ولن تُرسل أي لقطة إلى نموذج."
                : "Network camera stream is connected for local preview only; independent vision is unavailable and no frame will be sent to a model.";
            StartPreviewTimers();
            CameraStatusChanged?.Invoke(true);
        }
        catch (OperationCanceledException)
        {
            if (!_isClosing)
                CameraStatusText.Text = _isArabic ? "تم إلغاء الاتصال بكاميرا الشبكة." : "Network camera connection was cancelled.";
        }
        catch (Exception ex)
        {
            if (!_isClosing)
            {
                // Never show the credential-bearing RTSP URL or exception text from the native media stack.
                CameraStatusText.Text = (_isArabic
                ? "تعذر الاتصال بكاميرا الشبكة. تحقق من بيانات الدخول ودعم ONVIF/RTSP وصلاحيات المشاهدة. التفاصيل الآمنة: "
                : "Could not connect to the network camera. Verify credentials, ONVIF/RTSP support, and viewing permissions. Safe detail: ") +
                SafeCameraError(ex);
            }
        }
        finally
        {
            candidate?.Dispose();
            if (!_isClosing)
            {
                CameraPasswordInput.Clear();
                _switchingSource = false;
                ScanNetworkCamerasButton.IsEnabled = true;
                ConnectNetworkCameraButton.IsEnabled = true;
                UseLocalCameraButton.IsEnabled = true;
            }
        }
    }

    private static async Task<bool> OpenLocalCaptureAsync(
        VideoCapture capture, Action transferOwnership, CancellationToken cancellationToken)
    {
        // Native camera opens cannot be interrupted safely. Run them off the dispatcher and
        // dispose only after Open returns if cancellation or the timeout wins.
        cancellationToken.ThrowIfCancellationRequested();
        var opening = Task.Run(() =>
        {
            if (capture.Open(0, VideoCaptureAPIs.DSHOW)) return true;
            return capture.Open(0, VideoCaptureAPIs.MSMF);
        });
        var timeout = Task.Delay(TimeSpan.FromSeconds(15));
        var cancelled = Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        var completed = await Task.WhenAny(opening, timeout, cancelled);
        if (!ReferenceEquals(completed, opening))
        {
            transferOwnership();
            _ = opening.ContinueWith(task =>
            {
                _ = task.Exception;
                capture.Dispose();
            }, TaskScheduler.Default);
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException("Opening the local camera exceeded 15 seconds.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        return await opening;
    }
    private static async Task<bool> OpenNetworkCaptureAsync(
        VideoCapture capture, string address, Action transferOwnership, CancellationToken cancellationToken)
    {
        // Native OpenCV open calls cannot be interrupted reliably. On cancellation, transfer
        // ownership to a continuation that disposes the capture only after Open actually returns.
        cancellationToken.ThrowIfCancellationRequested();
        var opening = Task.Run(() => capture.Open(address, VideoCaptureAPIs.FFMPEG));
        var timeout = Task.Delay(TimeSpan.FromSeconds(15));
        var cancelled = Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        var completed = await Task.WhenAny(opening, timeout, cancelled);
        if (!ReferenceEquals(completed, opening))
        {
            transferOwnership();
            _ = opening.ContinueWith(task =>
            {
                _ = task.Exception;
                capture.Dispose();
            }, TaskScheduler.Default);
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException("Opening the local camera stream exceeded 15 seconds.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var opened = await opening;
        if (opened)
            capture.Set((VideoCaptureProperties)CaptureReadTimeoutProperty, 3000);
        return opened;
    }

    private async void UseLocalCameraButton_Click(object sender, RoutedEventArgs e)
    {
        if (_switchingSource || !PrivacyShieldPolicy.CanStartCapture(
                AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting)) return;
        StopMotionTracking(resetCheckbox: true);
        StopCameraRecording();
        _switchingSource = true;
        UseLocalCameraButton.IsEnabled = false;
        ConnectNetworkCameraButton.IsEnabled = false;
        ScanNetworkCamerasButton.IsEnabled = false;
        CameraStatusText.Text = _isArabic ? "جارٍ فتح كاميرا الكمبيوتر..." : "Opening the computer camera...";
        VideoCapture? candidate = null;
        try
        {
            candidate = new VideoCapture();
            var opened = await OpenLocalCaptureAsync(candidate, () => candidate = null, _lifetimeToken);
            _lifetimeToken.ThrowIfCancellationRequested();
            if (_isClosing || !PrivacyShieldPolicy.CanStartCapture(
                    AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
                return;
            if (!opened)
                throw new InvalidOperationException(_isArabic
                    ? "تعذر فتح كاميرا الكمبيوتر. تحقق من إذن Windows ومن عدم استخدامها في تطبيق آخر."
                    : "Could not open the computer camera. Check Windows privacy permission and whether another app is using it.");

            StopAutomaticObservation();
            await PausePreviewAndWaitForFrameAsync();
            var previous = _capture;
            _capture = candidate;
            candidate = null;
            _captureReady = true;
            _isNetworkCamera = false;
            ClearLatestFrame();
            try { previous?.Release(); } catch { }
            previous?.Dispose();
            CameraStatusText.Text = _isArabic
                ? "كاميرا الكمبيوتر تعمل للمعاينة المحلية فقط؛ الرؤية المستقلة غير متاحة ولن تُرسل أي لقطة إلى نموذج."
                : "Computer camera is active for local preview only; independent vision is unavailable and no frame will be sent to a model.";
            StartPreviewTimers();
            CameraStatusChanged?.Invoke(true);
        }
        catch (OperationCanceledException)
        {
            if (!_isClosing)
                CameraStatusText.Text = _isArabic ? "تم إلغاء فتح الكاميرا المحلية." : "Local camera startup was cancelled.";
        }
        catch (Exception ex)
        {
            if (!_isClosing)
                CameraStatusText.Text = SafeCameraError(ex);
        }
        finally
        {
            candidate?.Dispose();
            if (!_isClosing)
            {
                CameraPasswordInput.Clear();
                UseLocalCameraButton.IsEnabled = true;
                ConnectNetworkCameraButton.IsEnabled = true;
                ScanNetworkCamerasButton.IsEnabled = true;
                _switchingSource = false;
            }
        }
    }

        private static string SafeCameraError(Exception ex)
    {
        var message = ex.Message;
        // Native OpenCV/FFmpeg messages sometimes include input URLs. Do not surface credentials.
        foreach (var scheme in new[] { "rtsp://", "rtsps://" })
        {
            var start = message.IndexOf(scheme, StringComparison.OrdinalIgnoreCase);
            if (start >= 0)
            {
                var end = message.IndexOfAny(new[] { ' ', '\r', '\n', ')', ']' }, start);
                if (end < 0) end = message.Length;
                message = message.Remove(start, end - start).Insert(start, "[stream address redacted]");
            }
        }
        return message;
    }

    /// <summary>Stops the camera immediately and discards its latest in-memory frame.</summary>
    public void StopForPrivacyShield()
    {
        StopMotionTracking(resetCheckbox: true);
        StopCameraRecording();
        _isClosing = true;
        _captureReady = false;
        _lifetimeCancellation.Cancel();
        _previewTimer.Stop();
        _observationTimer.Stop();
        _performanceSampleTimer.Stop();
        if (ContinuousObservationCheckBox.IsChecked == true)
            ContinuousObservationCheckBox.IsChecked = false;
        ClearLatestFrame();
        CameraPasswordInput.Clear();
        CameraStatusChanged?.Invoke(false);
        // Owned windows can be hidden with the main window; close even when not visible
        // so the native capture device is released and Closed cleanup always runs.
        try { Close(); }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Privacy shield could not close the camera window: {0}", ex.Message); }
    }

    private void ClearLatestFrame(bool resetMotionHistory = true)
    {
        if (resetMotionHistory)
            StopMotionTracking(resetCheckbox: true);
        PrivacyShieldPolicy.ClearCapturedBuffer(_latestJpeg);
        _latestJpeg = null;
        if (resetMotionHistory)
        {
            PrivacyShieldPolicy.ClearCapturedBuffer(_lastApprovedMotionFrame);
            _lastApprovedMotionFrame = null;
            _motionRegionTracker.Reset();
        }
        if (CameraPreview is not null)
            CameraPreview.Source = null;
        if (AnalyzeCurrentFrameButton is not null)
            AnalyzeCurrentFrameButton.IsEnabled = false;
        if (AnalyzeSceneSignalsButton is not null)
            AnalyzeSceneSignalsButton.IsEnabled = false;
        if (ScanSurroundingsButton is not null)
            ScanSurroundingsButton.IsEnabled = false;
        if (MotionTrackingCheckBox is not null)
            MotionTrackingCheckBox.IsEnabled = false;
    }

    public void StopAutomaticObservation()
    {
        _observationTimer.Stop();
        if (ContinuousObservationCheckBox.IsChecked != true) return;

        ContinuousObservationCheckBox.IsChecked = false;
        CameraStatusText.Text = _isArabic
            ? "تم إيقاف التحليل التلقائي."
            : "Automatic observation has stopped.";
        AutomaticObservationChanged?.Invoke(false);
    }

    private void ObservationTimer_Tick(object? sender, EventArgs e)
    {
        if (!_localVisionAvailable)
        {
            _observationTimer.Stop();
            if (ContinuousObservationCheckBox.IsChecked == true)
            {
                ContinuousObservationCheckBox.IsChecked = false;
                AutomaticObservationChanged?.Invoke(false);
            }
            return;
        }

        if (!PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
        {
            StopForPrivacyShield();
            return;
        }
        var latestJpeg = _latestJpeg;
        if (latestJpeg is not { Length: > 0 })
            return;

        if (!CameraFrameAnalysisPolicy.CanObserveAutomatically(
                localVisionAvailable: _localVisionAvailable,
                captureReady: _captureReady,
                hasFrame: true,
                privacyShieldEnabled: AppRuntime.Settings.PrivacyShieldEnabled,
                appExiting: AppRuntime.IsExiting,
                windowClosing: _isClosing,
                explicitUserConsent: ContinuousObservationCheckBox.IsChecked == true))
            return;

        ObserveRequested?.Invoke(latestJpeg.ToArray());
    }

    private void ContinuousObservationCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if (!_localVisionAvailable)
        {
            ContinuousObservationCheckBox.IsChecked = false;
            _observationTimer.Stop();
            CameraStatusText.Text = _isArabic
                ? "التحليل البصري التلقائي غير متاح؛ تظل معاينة الكاميرا محلية فقط."
                : "Automatic visual analysis is unavailable; the camera preview remains local only.";
            AutomaticObservationChanged?.Invoke(false);
            return;
        }

        if (!PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
        {
            ContinuousObservationCheckBox.IsChecked = false;
            _observationTimer.Stop();
            return;
        }
        if (ContinuousObservationCheckBox.IsChecked == true)
        {
            var answer = LayalDialogService.Show(this,
                _isArabic
                    ? "ستُرسل لقطة ثابتة من الكاميرا كل 10 ثوانٍ إلى النموذج المحلي المُعد على هذا الجهاز. لن تُرسل إلى خدمة سحابية ولن تُحفظ كملف. أوقف الخيار أو أغلق النافذة لإيقاف الإرسال. هل توافق؟"
                    : "A still camera frame will be sent to the configured local model on this device every 10 seconds. It will not be sent to a cloud service or saved as a file. Turn this option off or close the window to stop sending. Do you approve?",
                _isArabic ? "موافقة على التحليل البصري المحلي التلقائي" : "Approve local automatic vision",
                MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
            {
                ContinuousObservationCheckBox.IsChecked = false;
                _observationTimer.Stop();
                AutomaticObservationChanged?.Invoke(false);
                return;
            }

            if (!_captureReady || _isClosing ||
                !PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
            {
                ContinuousObservationCheckBox.IsChecked = false;
                _observationTimer.Stop();
                return;
            }

            _observationTimer.Start();
            CameraStatusText.Text = _isArabic
                ? "التحليل المحلي نشط؛ تُرسل لقطة كل 10 ثوانٍ إلى الجهاز نفسه فقط."
                : "Local analysis is active; one still is sent every 10 seconds to this device only.";
            AutomaticObservationChanged?.Invoke(true);
        }
        else
        {
            _observationTimer.Stop();
            CameraStatusText.Text = _isArabic
                ? "المعاينة محلية والتحليل التلقائي متوقف."
                : "Preview stays local; automatic analysis is off.";
            AutomaticObservationChanged?.Invoke(false);
        }
    }

    private void AnalyzeCurrentFrameButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_localVisionAvailable)
        {
            CameraStatusText.Text = _isArabic
                ? "جهّز نموذجًا محليًا يدعم الصور؛ لم تُرسل أي لقطة."
                : "Configure a local image-capable model; no frame was sent.";
            return;
        }
        if (!PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
        {
            StopForPrivacyShield();
            return;
        }
        if (!_captureReady || _latestJpeg is null)
        {
            CameraStatusText.Text = _isArabic ? "لا توجد لقطة متاحة للتحليل." : "No frame is available to analyze.";
            return;
        }

        if (!CameraFrameAnalysisPolicy.CanAnalyzeManually(
                localVisionAvailable: _localVisionAvailable,
                captureReady: _captureReady,
                hasFrame: _latestJpeg is { Length: > 0 },
                privacyShieldEnabled: AppRuntime.Settings.PrivacyShieldEnabled,
                appExiting: AppRuntime.IsExiting,
                windowClosing: _isClosing))
            return;

        AnalyzeRequested?.Invoke(_latestJpeg.ToArray());
    }

    private void MotionTrackingCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if (MotionTrackingCheckBox.IsChecked != true)
        {
            StopMotionTracking(resetCheckbox: false);
            CameraStatusText.Text = _isArabic ? "تم إيقاف تتبع الحركة ومسح حالته المؤقتة." : "Motion tracking stopped and its temporary state was cleared.";
            return;
        }

        if (!_captureReady || _isClosing || _latestJpeg is not { Length: > 0 } ||
            !PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
        {
            MotionTrackingCheckBox.IsChecked = false;
            StopMotionTracking(resetCheckbox: false);
            CameraStatusText.Text = _isArabic
                ? "شغّل الكاميرا وأوقف درع الخصوصية قبل بدء تتبع الحركة."
                : "Start the camera and turn off the privacy shield before tracking motion.";
            return;
        }

        if (_motionTrackingTask is { IsCompleted: false })
        {
            MotionTrackingCheckBox.IsChecked = false;
            CameraStatusText.Text = _isArabic
                ? "جارٍ إيقاف تحليل سابق؛ أعد تفعيل التتبع بعد اكتمال الإيقاف."
                : "A previous analysis is still stopping; enable tracking again after it finishes.";
            return;
        }

        var consent = LayalDialogService.Show(this,
            _isArabic
                ? "ستقارن ليال إطارات متتابعة من الكاميرا محليًا لاكتشاف مناطق تغير هندسية فقط، بحد أقصى مرتين في الثانية. لن تحفظ الصور أو ترسلها إلى نموذج أو شبكة. النتائج لا تحدد هوية شخص أو شيء ولا تصنف النشاط. يتم مسح الحالة المؤقتة عند الإيقاف أو تغيير الكاميرا أو تفعيل درع الخصوصية أو إغلاق النافذة. هل توافق؟"
                : "Layal will compare consecutive camera frames locally to detect geometric change regions only, at no more than two frames per second. Images will not be saved or sent to a model or network. Results do not identify people or objects or classify activity. Temporary state is cleared when tracking stops, the camera changes, Privacy Shield is enabled, or the window closes. Do you consent?",
            _isArabic ? "موافقة تتبع الحركة محليًا" : "Consent to local motion tracking",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (consent != MessageBoxResult.Yes ||
            !PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
        {
            MotionTrackingCheckBox.IsChecked = false;
            StopMotionTracking(resetCheckbox: false);
            CameraStatusText.Text = _isArabic ? "لم يبدأ تتبع الحركة؛ لم تُمنح الموافقة." : "Motion tracking did not start; consent was not granted.";
            return;
        }

        _motionTrackingCancellation.Dispose();
        _motionTrackingCancellation = new CancellationTokenSource();
        _motionTrackingSession.Reset();
        _nextMotionAnalysisUtc = DateTimeOffset.MinValue;
        CameraStatusText.Text = _isArabic
            ? "تتبع هندسي محلي نشط؛ جارٍ تجهيز الإطار المرجعي."
            : "Local geometric motion tracking is active; building the baseline frame.";
    }

    private void StopMotionTracking(bool resetCheckbox)
    {
        if (resetCheckbox && MotionTrackingCheckBox is not null)
            MotionTrackingCheckBox.IsChecked = false;
        _motionTrackingCancellation.Cancel();
        _motionTrackingSession.Reset();
        _nextMotionAnalysisUtc = DateTimeOffset.MinValue;
    }

    private async Task UpdateMotionTrackingAsync(byte[] encodedFrame)
    {
        if (MotionTrackingCheckBox.IsChecked != true || _motionTrackingInProgress ||
            !_captureReady || _isClosing ||
            !PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
            return;

        var now = DateTimeOffset.UtcNow;
        if (now < _nextMotionAnalysisUtc)
            return;

        var source = _capture;
        if (source is null)
            return;

        _nextMotionAnalysisUtc = now.AddMilliseconds(500);
        _motionTrackingInProgress = true;
        var frameCopy = encodedFrame.ToArray();
        var motionToken = _motionTrackingCancellation.Token;
        try
        {
            var report = await Task.Run(
                () => _motionTrackingSession.ProcessFrame(frameCopy, motionToken),
                motionToken);
            if (!LocalMotionTrackingResultPolicy.ShouldPublish(
                    source,
                    _capture,
                    _captureReady,
                    MotionTrackingCheckBox.IsChecked == true,
                    _isClosing,
                    PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting)))
                return;

            if (report is null)
            {
                CameraStatusText.Text = _isArabic
                    ? "تم تجهيز إطار مرجعي محلي؛ جارٍ مقارنة الإطارات التالية."
                    : "Local baseline frame captured; subsequent frames will be compared.";
                return;
            }

            var regions = report.Regions.Count == 0
                ? (_isArabic ? "لا توجد مناطق حركة واضحة في هذه المقارنة." : "No clear motion regions in this comparison.")
                : string.Join("؛ ", report.Regions.Select((region, index) => _isArabic
                    ? $"منطقة مؤقتة {index + 1}: يسار {region.Region.Left:P0}، أعلى {region.Region.Top:P0}، عرض {region.Region.Width:P0}، ارتفاع {region.Region.Height:P0}"
                    : $"Temporary region {index + 1}: left {region.Region.Left:P0}, top {region.Region.Top:P0}, width {region.Region.Width:P0}, height {region.Region.Height:P0}"));

            CameraStatusText.Text = _isArabic
                ? $"تتبع حركة هندسي محلي — تغير البكسلات {report.ChangedPixelPercent:F1}%، المناطق النشطة {report.Regions.Count}. {regions} هذه مناطق مؤقتة وليست أسماء أشياء أو أشخاص."
                : $"Local geometric motion tracking — changed pixels {report.ChangedPixelPercent:F1}%, active regions {report.Regions.Count}. {regions} These temporary regions are not object or person labels.";
        }
        catch (OperationCanceledException) when (motionToken.IsCancellationRequested || _lifetimeToken.IsCancellationRequested || _isClosing)
        {
            // The lifetime shutdown path clears the temporary frame and tracker state.
        }
        catch (Exception exception)
        {
            if (!_isClosing && ReferenceEquals(source, _capture))
            {
                CameraStatusText.Text = (_isArabic
                    ? "تعذر تحليل الحركة محليًا: "
                    : "Local motion analysis failed: ") + SafeCameraError(exception);
                StopMotionTracking(resetCheckbox: true);
            }
        }
        finally
        {
            PrivacyShieldPolicy.ClearCapturedBuffer(frameCopy);
            _motionTrackingInProgress = false;
        }
    }

    private async void AnalyzeSceneSignalsButton_Click(object sender, RoutedEventArgs e)
    {
        if (!PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
        {
            StopForPrivacyShield();
            return;
        }

        if (!_captureReady || _latestJpeg is not { Length: > 0 })
        {
            CameraStatusText.Text = _isArabic ? "لا توجد لقطة متاحة للتحليل." : "No frame is available for analysis.";
            return;
        }

        var consent = LayalDialogService.Show(this,
            _isArabic
                ? "سيحلل التطبيق الإطار الحالي محليًا باستخدام OpenCV، ويقارنه بآخر إطار سبق أن وافقت على تحليله لتتبع مناطق التغير الهندسية. قد يحتفظ بالإطار السابق مؤقتًا في الذاكرة حتى تغيير مصدر الكاميرا أو إيقاف الخصوصية أو إغلاق النافذة. لا تُحفظ الصور كملفات ولا تُرسل إلى نموذج أو شبكة. لا يتعرف هذا التحليل على الأشياء أو الأشخاص ولا يحدد هويتهم. هل توافق؟"
                : "Layal will analyze the current frame locally with OpenCV and compare it with the last frame you approved to track geometric change regions. The prior frame may be retained temporarily in memory until the camera source changes, privacy stops, or the window closes. Images are not saved as files or sent to a model or network. This does not recognize objects or people or identify anyone. Do you consent?",
            _isArabic ? "موافقة تحليل بصري محلي" : "Local visual analysis consent");
        if (consent != MessageBoxResult.Yes)
        {
            CameraStatusText.Text = _isArabic ? "لم يُحلل الإطار؛ لم تُمنح الموافقة." : "Frame not analyzed; consent was not granted.";
            return;
        }

        if (!PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting) ||
            !_captureReady || _latestJpeg is not { Length: > 0 })
        {
            StopForPrivacyShield();
            return;
        }

        var cameraSource = _capture;
        if (cameraSource is null)
            return;
        var frame = _latestJpeg.ToArray();
        var previousFrame = _lastApprovedMotionFrame?.ToArray();
        AnalyzeSceneSignalsButton.IsEnabled = false;
        CameraStatusText.Text = _isArabic ? "جارٍ قياس الإشارات البصرية محليًا..." : "Measuring local visual signals...";
        try
        {
            var report = await Task.Run(() => LocalVisualSignalAnalyzer.Analyze(frame), _lifetimeToken);
            _lifetimeToken.ThrowIfCancellationRequested();
            if (_isClosing || !_captureReady || !ReferenceEquals(cameraSource, _capture) ||
                !PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
                return;

            LocalFrameMotionReport? motionReport = null;
            IReadOnlyList<TrackedMotionRegion> trackedRegions = Array.Empty<TrackedMotionRegion>();
            if (previousFrame is not null)
            {
                motionReport = await Task.Run(
                    () => LocalFrameMotionAnalyzer.Analyze(previousFrame, frame), _lifetimeToken);
                _lifetimeToken.ThrowIfCancellationRequested();
                if (_isClosing || !_captureReady || !ReferenceEquals(cameraSource, _capture) ||
                    !PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
                    return;
                var normalizedRegions = motionReport.MotionRegions.Select(region => new MotionRegionBox(
                    region.LeftPercent / 100d,
                    region.TopPercent / 100d,
                    region.WidthPercent / 100d,
                    region.HeightPercent / 100d)).ToArray();
                trackedRegions = _motionRegionTracker.Update(normalizedRegions);
            }
            else
            {
                _motionRegionTracker.Reset();
            }

            if (!PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting) || _isClosing)
                return;

            // Replace the prior approved still only after both local analyses completed successfully.
            PrivacyShieldPolicy.ClearCapturedBuffer(_lastApprovedMotionFrame);
            _lastApprovedMotionFrame = frame.ToArray();

            var regions = report.ContrastRegions.Count == 0
                ? (_isArabic ? "لا توجد مناطق تباين كبيرة واضحة." : "No large contrast regions were detected.")
                : string.Join("؛ ", report.ContrastRegions.Select((region, index) =>
                    _isArabic
                        ? $"منطقة {index + 1}: يسار {region.LeftPercent:F0}%، أعلى {region.TopPercent:F0}%، عرض {region.WidthPercent:F0}%، ارتفاع {region.HeightPercent:F0}%"
                        : $"Region {index + 1}: left {region.LeftPercent:F0}%, top {region.TopPercent:F0}%, width {region.WidthPercent:F0}%, height {region.HeightPercent:F0}%"));

            var motionSummary = previousFrame is null
                ? (_isArabic ? "تم حفظ إطار أساس مؤقت في الذاكرة للمقارنة بعد موافقة لاحقة." : "A temporary in-memory baseline frame is ready for comparison after a later approval.")
                : motionReport!.MotionRegions.Count == 0
                    ? (_isArabic ? "لم تُرصد مناطق تغير هندسية واضحة بين الإطارين." : "No clear geometric change regions were detected between the two approved stills.")
                    : string.Join("؛ ", trackedRegions.Select((track, index) =>
                        _isArabic
                            ? $"مسار منطقة {index + 1}: يسار {track.Region.Left * 100:F0}%، أعلى {track.Region.Top * 100:F0}%، عرض {track.Region.Width * 100:F0}%، ارتفاع {track.Region.Height * 100:F0}%"
                            : $"Motion region {index + 1}: left {track.Region.Left * 100:F0}%, top {track.Region.Top * 100:F0}%, width {track.Region.Width * 100:F0}%, height {track.Region.Height * 100:F0}%"));

            var motionDetails = motionReport is null
                ? motionSummary
                : $"{motionSummary} {(_isArabic ? "نسبة البكسلات المتغيرة" : "Changed pixels")}: {motionReport.ChangedPixelPercent:F1}%";
            CameraStatusText.Text = _isArabic
                ? $"تحليل بنيوي محلي فقط — {report.ImageWidth}×{report.ImageHeight}. السطوع {report.MeanBrightnessPercent:F1}%، التباين {report.LuminanceContrastPercent:F1}%، مؤشر الحدة {report.LaplacianVariance:F1}، كثافة الحواف {report.EdgeDensityPercent:F1}%. {regions} {motionDetails} المناطق هندسية ولا تمثل أسماء أشياء أو تعرفًا على أشخاص."
                : $"Model-free local analysis only — {report.ImageWidth}×{report.ImageHeight}. Brightness {report.MeanBrightnessPercent:F1}%, contrast {report.LuminanceContrastPercent:F1}%, Laplacian sharpness indicator {report.LaplacianVariance:F1}, edge density {report.EdgeDensityPercent:F1}%. {regions} {motionDetails} Regions are geometric changes, not object labels or person recognition.";
        }
        catch (OperationCanceledException)
        {
            if (!_isClosing)
                CameraStatusText.Text = _isArabic ? "تم إلغاء التحليل المحلي." : "Local analysis was cancelled.";
        }
        catch (Exception ex)
        {
            if (!_isClosing)
                CameraStatusText.Text = (_isArabic ? "تعذر تحليل الإطار محليًا: " : "Local frame analysis failed: ") + SafeCameraError(ex);
        }
        finally
        {
            PrivacyShieldPolicy.ClearCapturedBuffer(previousFrame);
            PrivacyShieldPolicy.ClearCapturedBuffer(frame);
            if (!_isClosing)
                AnalyzeSceneSignalsButton.IsEnabled = _captureReady &&
                    PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting);
        }
    }

    private void ScanSurroundingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_localVisionAvailable)
        {
            CameraStatusText.Text = _isArabic
                ? "جهّز نموذجًا محليًا يدعم الصور؛ لم تُرسل أي لقطة."
                : "Configure a local image-capable model; no frame was sent.";
            return;
        }
        if (!PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
        {
            StopForPrivacyShield();
            return;
        }
        if (!_captureReady || _latestJpeg is null)
        {
            CameraStatusText.Text = _isArabic ? "لا توجد لقطة متاحة لمسح المكان." : "No frame is available to scan the surroundings.";
            return;
        }

        ScanSurroundingsRequested?.Invoke(_latestJpeg.ToArray());
    }

    private void StartRecordingButton_Click(object sender, RoutedEventArgs e)
    {
        if (_cameraRecording.IsRecording) return;
        if (!_captureReady || _latestJpeg is not { Length: > 0 } || _switchingSource || _isClosing ||
            !PrivacyShieldPolicy.CanStartCapture(AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting))
        {
            CameraStatusText.Text = _isArabic
                ? "لا يمكن بدء التسجيل قبل تشغيل الكاميرا وظهور إطار، ومع إيقاف درع الخصوصية."
                : "Recording requires an active camera frame and the privacy shield to be off.";
            UpdateCameraRecordingControls();
            return;
        }

        string folder;
        try
        {
            folder = CameraRecordingService.GetRecordingDirectory();
        }
        catch (Exception ex)
        {
            CameraStatusText.Text = (_isArabic ? "تعذر تحديد مجلد التسجيل المحلي: " : "Could not resolve the local recording folder: ") + SafeCameraError(ex);
            return;
        }

        var consent = LayalDialogService.Show(this,
            _isArabic
                ? $"سيبدأ تسجيل فيديو صامت من الكاميرا الحالية. لن يتم تسجيل الصوت أو الميكروفون ولن يُرفع الملف إلى أي مكان. يُحفظ الملف محليًا في:\n{folder}\nالحد الأقصى خمس دقائق أو 100 ميجابايت للمقطع، و500 ميجابايت إجمالًا. الملف غير مشفر وقد يحتوي مشاهد خاصة. هل توافق على بدء التسجيل؟"
                : $"Start silent video recording from the current camera? No microphone or audio is recorded, and the file is never uploaded. Local folder:\n{folder}\nMaximum duration: five minutes or 100 MiB per clip; total storage budget: 500 MiB. The file is not encrypted and may contain private scenes. Do you consent?",
            _isArabic ? "موافقة صريحة على تسجيل الكاميرا" : "Explicit camera recording consent",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (consent != MessageBoxResult.Yes ||
            !CameraRecordingPolicy.CanStart(
                _captureReady, _latestJpeg is { Length: > 0 }, consent == MessageBoxResult.Yes,
                AppRuntime.Settings.PrivacyShieldEnabled, AppRuntime.IsExiting, _isClosing))
        {
            CameraStatusText.Text = _isArabic ? "لم يبدأ التسجيل؛ لم يتم منح الموافقة أو تغيرت حالة الخصوصية." : "Recording was not started; consent was not granted or privacy state changed.";
            UpdateCameraRecordingControls();
            return;
        }

        try
        {
            var path = _cameraRecording.Start(_latestJpeg!);
            CameraStatusText.Text = _isArabic
                ? "بدأ تسجيل فيديو صامت محليًا: " + path
                : "Silent local video recording started: " + path;
        }
        catch (Exception ex)
        {
            CameraStatusText.Text = (_isArabic ? "تعذر بدء تسجيل الفيديو: " : "Could not start video recording: ") + SafeCameraError(ex);
        }
        UpdateCameraRecordingControls();
    }

    private void StopRecordingButton_Click(object sender, RoutedEventArgs e)
    {
        StopCameraRecording();
    }

    private void StopCameraRecording()
    {
        if (!_cameraRecording.IsRecording)
        {
            UpdateCameraRecordingControls();
            return;
        }

        try
        {
            var path = _cameraRecording.Stop();
            if (!_isClosing)
                CameraStatusText.Text = _isArabic
                    ? "تم حفظ تسجيل الفيديو محليًا: " + (path ?? string.Empty)
                    : "Local video recording saved: " + (path ?? string.Empty);
        }
        catch (Exception ex)
        {
            if (!_isClosing)
                CameraStatusText.Text = (_isArabic ? "تعذر إغلاق ملف التسجيل بأمان: " : "Could not finalize the recording file safely: ") + SafeCameraError(ex);
        }
        UpdateCameraRecordingControls();
    }

    private void UpdateCameraRecordingControls()
    {
        if (StartRecordingButton is null || StopRecordingButton is null) return;
        StartRecordingButton.IsEnabled = !_cameraRecording.IsRecording && _captureReady &&
            _latestJpeg is { Length: > 0 } && !_switchingSource && !_isClosing &&
            !AppRuntime.Settings.PrivacyShieldEnabled && !AppRuntime.IsExiting;
        StopRecordingButton.IsEnabled = _cameraRecording.IsRecording;
        OpenRecordingFolderButton.IsEnabled = !_isClosing;
    }

    private void OpenRecordingFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var folder = CameraRecordingService.GetRecordingDirectory();
            Directory.CreateDirectory(folder);
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The recordings folder cannot be a reparse point.");
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            CameraStatusText.Text = (_isArabic
                ? "تعذر فتح مجلد التسجيلات: "
                : "Could not open the recordings folder: ") + SafeCameraError(ex);
        }
    }

    private void CloseCameraButton_Click(object sender, RoutedEventArgs e) => Close();

    private async void VisionCameraWindow_Closed(object? sender, EventArgs e)
    {
        StopMotionTracking(resetCheckbox: true);
        StopCameraRecording();
        _isClosing = true;
        _captureReady = false;
        _lifetimeCancellation.Cancel();
        CameraStatusChanged?.Invoke(false);
        _previewTimer.Stop();
        _observationTimer.Stop();
        _previewTimer.Tick -= PreviewTimer_Tick;
        _performanceSampleTimer.Stop();
        _performanceSampleTimer.Tick -= PerformanceSampleTimer_Tick;
        _observationTimer.Tick -= ObservationTimer_Tick;
        if (ContinuousObservationCheckBox.IsChecked == true)
            AutomaticObservationChanged?.Invoke(false);
        var motionTask = _motionTrackingTask;
        if (motionTask is not null)
        {
            try { await motionTask; } catch { }
        }
        _motionTrackingSession.Dispose();
        _motionTrackingCancellation.Dispose();
        var currentRead = _frameReadTask;
        if (currentRead is not null)
        {
            try { await currentRead; } catch { }
        }
        try { _capture?.Release(); } catch { }
        _capture?.Dispose();
        _capture = null;
        _cameraRecording.Dispose();
        CameraPasswordInput.Clear();
        ClearLatestFrame();
        try { _lifetimeCancellation.Dispose(); } catch { }
    }
}
