using System;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Layal.Services;

namespace Layal.Views;

/// <summary>
/// Read-only review surface for bounded self-evaluation proposals.
/// It never applies recommendations, changes permissions, or edits source.
/// </summary>
public sealed class SelfEvaluationReviewWindow : Window
{
    private readonly SelfEvaluationReport _report;
    private readonly bool _isArabic;
    private readonly TextBlock _statusText;

    public SelfEvaluationReviewWindow(SelfEvaluationReport report, bool isArabic)
    {
        _report = report ?? throw new ArgumentNullException(nameof(report));
        _isArabic = isArabic;
        Title = isArabic ? "مراجعة تحسينات ليال" : "Layal improvement review";
        Width = 760;
        Height = 590;
        MinWidth = 560;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FlowDirection = isArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        LayalWindowChrome.ApplyGlass(this, isArabic);
        AutomationProperties.SetName(this, isArabic
            ? "مراجعة مقترحات تحسين ليال"
            : "Review Layal improvement proposals");

        var root = new Grid { Margin = new Thickness(20) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = root;

        var heading = new TextBlock
        {
            Text = isArabic ? "مراجعة الأداء والتحسين" : "Performance and improvement review",
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
            Foreground = ResourceBrush("Layal.Text", Brushes.Black)
        };
        root.Children.Add(heading);

        var summary = new TextBlock
        {
            Text = BuildSummary(),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
            Foreground = ResourceBrush("Layal.Muted", Brushes.DimGray)
        };
        Grid.SetRow(summary, 1);
        root.Children.Add(summary);

        var body = new Border
        {
            Background = ResourceBrush("Layal.Panel", Brushes.White),
            BorderBrush = ResourceBrush("Layal.Border", Brushes.LightGray),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 0, 12)
        };
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var proposals = new StackPanel();
        if (_report.Proposals.Count == 0)
        {
            proposals.Children.Add(new TextBlock
            {
                Text = BuildEmptyState(),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(12),
                Foreground = ResourceBrush("Layal.Muted", Brushes.DimGray)
            });
        }
        else
        {
            foreach (var proposal in _report.Proposals)
                proposals.Children.Add(BuildProposalCard(proposal));
        }
        scroll.Content = proposals;
        body.Child = scroll;
        Grid.SetRow(body, 2);
        root.Children.Add(body);

        var footer = new DockPanel { LastChildFill = true };
        Grid.SetRow(footer, 3);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var copy = new Button
        {
            Content = isArabic ? "نسخ التقرير" : "Copy report",
            MinWidth = 120,
            MinHeight = 38,
            Margin = new Thickness(3),
            Padding = new Thickness(12, 4, 12, 4)
        };
        copy.Click += CopyReport_Click;
        AutomationProperties.SetName(copy, isArabic
            ? "نسخ تقرير مراجعة التحسين"
            : "Copy improvement review report");
        actions.Children.Add(copy);

        var close = new Button
        {
            Content = isArabic ? "إغلاق" : "Close",
            MinWidth = 92,
            MinHeight = 38,
            Margin = new Thickness(3),
            Padding = new Thickness(12, 4, 12, 4),
            IsCancel = true
        };
        close.Click += (_, _) => Close();
        actions.Children.Add(close);
        DockPanel.SetDock(actions, Dock.Right);
        footer.Children.Add(actions);

        _statusText = new TextBlock
        {
            Text = string.Empty,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4),
            Foreground = ResourceBrush("Layal.Muted", Brushes.DimGray)
        };
        AutomationProperties.SetName(_statusText, isArabic
            ? "حالة تقرير المراجعة"
            : "Review report status");
        footer.Children.Add(_statusText);
        root.Children.Add(footer);
    }

    private string BuildSummary()
    {
        if (!_report.HasSufficientEvidence)
            return _isArabic
                ? $"تتوفر {_report.TotalExperienceCount} سجلات فقط. يلزم {SelfEvaluationService.MinimumTotalSamples} سجلات على الأقل قبل إصدار أي مقترح."
                : $"Only {_report.TotalExperienceCount} experience records are available. At least {SelfEvaluationService.MinimumTotalSamples} are required before any proposal is produced.";

        if (_report.Proposals.Count == 0)
            return _isArabic
                ? $"تم فحص {_report.TotalExperienceCount} سجلًا عبر {_report.EvaluatedIntentCount} نية. لم تنتج القواعد الحالية مقترحات تحتاج مراجعة."
                : $"Reviewed {_report.TotalExperienceCount} records across {_report.EvaluatedIntentCount} intents. The current rules produced no proposals requiring review.";

        return _isArabic
            ? $"تم فحص {_report.TotalExperienceCount} سجلًا عبر {_report.EvaluatedIntentCount} نية. عدد المقترحات: {_report.Proposals.Count}. هذه المقترحات لا تغيّر السلوك تلقائيًا."
            : $"Reviewed {_report.TotalExperienceCount} records across {_report.EvaluatedIntentCount} intents. Proposals: {_report.Proposals.Count}. Nothing is changed automatically.";
    }

    private string BuildEmptyState() =>
        !_report.HasSufficientEvidence
            ? (_isArabic
                ? "لا توجد بيانات كافية لإصدار اقتراح. شغّل مهامًا مدعومة ثم أعد المراجعة."
                : "There is not enough evidence to produce a proposal. Run supported tasks and review again.")
            : (_isArabic
                ? "لا توجد مقترحات حالية وفق حدود التقييم. هذا لا يثبت خلو النظام من العيوب."
                : "No current proposals were produced by the evaluation thresholds. This does not prove the system is defect-free.");

    private Border BuildProposalCard(SelfEvaluationProposal proposal)
    {
        if (!proposal.RequiresHumanApproval)
            throw new InvalidOperationException("Self-evaluation proposals must require human approval.");

        var priority = proposal.Priority == "High"
            ? (_isArabic ? "أولوية مرتفعة" : "High priority")
            : (_isArabic ? "تحتاج مراجعة" : "Review");
        var success = (proposal.VerifiedSuccessRate * 100)
            .ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        var recommendation = _isArabic
            ? $"راجع قاعدة التنفيذ الخاصة بـ «{proposal.Intent}»، وأضف اختبار انحدار للنتيجة المرصودة. تحقق من الشروط المسبقة والموافقة لكل إجراء والإلغاء ودليل ما بعد التنفيذ. لا توسع صلاحيات الأدوات تلقائيًا."
            : proposal.Recommendation;
        var text = _isArabic
            ? $"{proposal.Intent} — {priority}\nالعينات: {proposal.SampleCount} | المتحقق: {proposal.VerifiedCount} | غير المتحقق: {proposal.UnverifiedCount}\nنسبة التحقق: {success}%\n{recommendation}\nالمراجعة البشرية مطلوبة؛ لا يوجد تنفيذ تلقائي."
            : $"{proposal.Intent} — {priority}\nSamples: {proposal.SampleCount} | verified: {proposal.VerifiedCount} | unverified: {proposal.UnverifiedCount}\nVerified rate: {success}%\n{recommendation}\nHuman review is required; no automatic action is performed.";

        var card = new Border
        {
            Background = ResourceBrush("Layal.CardGradient", Brushes.WhiteSmoke),
            BorderBrush = ResourceBrush("Layal.Border", Brushes.LightGray),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Margin = new Thickness(3)
        };
        var content = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            Foreground = ResourceBrush("Layal.Text", Brushes.Black),
            Margin = new Thickness(2)
        };
        AutomationProperties.SetName(content, _isArabic
            ? $"مقترح تحسين: {proposal.Intent}"
            : $"Improvement proposal: {proposal.Intent}");
        card.Child = content;
        return card;
    }

    private void CopyReport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var lines = new[]
            {
                Title,
                BuildSummary(),
                $"Generated UTC: {_report.GeneratedAtUtc:O}"
            }.Concat(_report.Proposals.Select(FormatProposalForCopy));
            Clipboard.SetText(string.Join(Environment.NewLine + Environment.NewLine, lines));
            _statusText.Text = _isArabic ? "تم نسخ تقرير المراجعة." : "Review report copied.";
        }
        catch (Exception exception)
        {
            _statusText.Text = _isArabic
                ? "تعذر نسخ التقرير: " + exception.Message
                : "Could not copy the report: " + exception.Message;
        }
    }

    private string FormatProposalForCopy(SelfEvaluationProposal proposal)
    {
        var rate = (proposal.VerifiedSuccessRate * 100)
            .ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        return $"{proposal.Intent} | {proposal.Priority} | {proposal.SampleCount} samples | verified {rate}% | {proposal.Recommendation}";
    }

    private static Brush ResourceBrush(string key, Brush fallback) =>
        Application.Current?.TryFindResource(key) as Brush ?? fallback;
}
