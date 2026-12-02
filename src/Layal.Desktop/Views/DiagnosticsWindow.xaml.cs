using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Layal.Services;
using Microsoft.Win32;

namespace Layal.Views;

public partial class DiagnosticsWindow : Window
{
    private readonly DiagnosticsService _service;
    private readonly bool _isArabic;
    private readonly ObservableCollection<string> _entries = new();

    public DiagnosticsWindow(DiagnosticsService service, bool isArabic)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _isArabic = isArabic;
        InitializeComponent();
        EntriesList.ItemsSource = _entries;
        ApplyLanguage();
        RefreshEntries();
    }

    private void ApplyLanguage()
    {
        FlowDirection = _isArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Title = _isArabic ? "تشخيص ليال المحلي" : "Layal local diagnostics";
        HeadingText.Text = _isArabic ? "التشخيص المحلي" : "Local diagnostics";
        PrivacyText.Text = _isArabic
            ? "يُحفظ عدد محدود من أحداث التشغيل فقط. لا يُجمع نص المحادثة أو الصوت أو الصور أو أجسام الطلبات أو الأسرار. تصدير التقرير إجراء صريح."
            : "Only bounded operational events are stored. Chat text, voice, images, request bodies, and secrets are not collected. Export is explicit.";
        RefreshButton.Content = _isArabic ? "تحديث" : "Refresh";
        ExportButton.Content = _isArabic ? "تصدير التقرير…" : "Export report…";
        CloseButton.Content = _isArabic ? "إغلاق" : "Close";
    }

    private void RefreshEntries()
    {
        _entries.Clear();
        var snapshot = _service.GetRecent(100);
        foreach (var entry in snapshot.Reverse())
        {
            var metadata = entry.Metadata.Count == 0
                ? string.Empty
                : " | " + string.Join(", ", entry.Metadata.Select(pair => pair.Key + "=" + pair.Value));
            var duration = entry.DurationMilliseconds.HasValue
                ? " | " + entry.DurationMilliseconds.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms"
                : string.Empty;
            _entries.Add($"{entry.TimestampUtc:yyyy-MM-dd HH:mm:ss}Z | {entry.Severity} | {entry.Category}/{entry.EventName}{duration}{metadata}");
        }

        SummaryText.Text = _isArabic
            ? $"الأحداث المعروضة: {snapshot.Count}. الحد الأقصى للاحتفاظ: 500 حدث."
            : $"Showing {snapshot.Count} events. Retention is bounded to the latest 500 events.";
        StatusText.Text = string.Empty;
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => RefreshEntries();

    private void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        var consent = MessageBox.Show(
            this,
            _isArabic
                ? "سيُصدّر تقرير JSON يحتوي على أحداث تشغيل منقّحة ونوع النظام وإصدار .NET. لا يتضمن نص المحادثات أو محتوى الصوت/الصور أو مفاتيح API أو كلمات المرور. راجع الملف قبل مشاركته. هل تريد المتابعة؟"
                : "A JSON report will be exported with redacted operational events, OS information, and .NET version. It excludes chat text, audio/image content, API keys, and passwords. Review the file before sharing. Continue?",
            _isArabic ? "موافقة على تصدير التشخيص" : "Approve diagnostics export",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (consent != MessageBoxResult.Yes)
        {
            StatusText.Text = _isArabic ? "لم تتم الموافقة؛ لم يُصدّر أي ملف." : "Approval declined; no report was exported.";
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = _isArabic ? "حفظ تقرير التشخيص" : "Save diagnostics report",
            Filter = "JSON report (*.json)|*.json",
            DefaultExt = ".json",
            AddExtension = true,
            FileName = "layal-diagnostics.json",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            _service.ExportReport(dialog.FileName);
            RefreshEntries();
            StatusText.Text = _isArabic
                ? "تم تصدير التقرير. راجعه واحذف أي بيانات لا تريد مشاركتها."
                : "Report exported. Review it and remove any information you do not want to share.";
        }
        catch (Exception exception)
        {
            StatusText.Text = (_isArabic ? "تعذر تصدير التقرير: " : "Report export failed: ") + DiagnosticsService.Redact(exception.Message);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
