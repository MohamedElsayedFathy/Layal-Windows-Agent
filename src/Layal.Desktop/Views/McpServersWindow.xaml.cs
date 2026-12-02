using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Layal.Models;
using Layal.Services;

namespace Layal.Views;

public partial class McpServersWindow : Window
{
    private readonly McpConnectionService _service;
    private readonly bool _isArabic;
    private readonly ObservableCollection<McpServerProfile> _servers = new();
    private string? _selectedName;
    private bool _loading;

    public McpServersWindow(McpConnectionService service, bool isArabic)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _isArabic = isArabic;
        InitializeComponent();
        ServerList.ItemsSource = _servers;
        ApplyLanguage();
        RefreshServers();
    }

    private void ApplyLanguage()
    {
        FlowDirection = _isArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Title = _isArabic ? "إدارة خوادم MCP المحلية" : "Local MCP servers";
        HeadingText.Text = _isArabic ? "خوادم MCP المحلية" : "Local MCP servers";
        PrivacyText.Text = _isArabic
            ? "تُقبل عناوين loopback فقط (localhost أو 127.0.0.1 أو ::1). أوصاف الأدوات ومخططاتها ونتائجها بيانات غير موثوقة. كل استدعاء أداة يحتاج موافقة مستقلة."
            : "Only loopback endpoints are accepted (localhost, 127.0.0.1, or ::1). Tool descriptions, schemas, and results are untrusted data. Every tool call requires separate approval.";
        ServerListLabel.Text = _isArabic ? "الخوادم المُعدة" : "Configured servers";
        NameLabel.Text = _isArabic ? "اسم الخادم" : "Server name";
        EndpointLabel.Text = _isArabic ? "عنوان loopback" : "Loopback endpoint";
        EnabledCheckBox.Content = _isArabic ? "مُفعّل" : "Enabled";
        CatalogLabel.Text = _isArabic ? "قائمة الأدوات المكتشفة (غير موثوقة)" : "Discovered tool catalog (untrusted)";
        NewServerButton.Content = _isArabic ? "خادم جديد" : "New server";
        SaveServerButton.Content = _isArabic ? "حفظ الخادم" : "Save server";
        DeleteServerButton.Content = _isArabic ? "حذف الخادم" : "Delete server";
        ListToolsButton.Content = _isArabic ? "اكتشاف الأدوات (قراءة فقط)" : "Discover tools (read only)";
        CloseButton.Content = _isArabic ? "إغلاق" : "Close";
    }

    private void RefreshServers(string? selectedName = null)
    {
        _loading = true;
        try
        {
            _servers.Clear();
            foreach (var profile in _service.GetAll())
                _servers.Add(profile);

            var selected = _servers.FirstOrDefault(profile =>
                string.Equals(profile.Name, selectedName ?? _selectedName, StringComparison.OrdinalIgnoreCase));
            ServerList.SelectedItem = selected;
            if (selected is null && _servers.Count > 0)
            {
                ServerList.SelectedIndex = 0;
                selected = ServerList.SelectedItem as McpServerProfile;
            }
            if (selected is null)
                ClearForm();
            else
            {
                _selectedName = selected.Name;
                NameInput.Text = selected.Name;
                EndpointInput.Text = selected.Endpoint;
                EnabledCheckBox.IsChecked = selected.IsEnabled;
            }
        }
        finally { _loading = false; }
    }

    private void ClearForm()
    {
        _selectedName = null;
        NameInput.Clear();
        EndpointInput.Clear();
        EnabledCheckBox.IsChecked = true;
        CatalogOutput.Clear();
    }

    private void ServerList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading)
            return;
        if (ServerList.SelectedItem is not McpServerProfile profile)
        {
            ClearForm();
            return;
        }

        _selectedName = profile.Name;
        NameInput.Text = profile.Name;
        EndpointInput.Text = profile.Endpoint;
        EnabledCheckBox.IsChecked = profile.IsEnabled;
        CatalogOutput.Clear();
        StatusText.Text = string.Empty;
    }

    private void NewServerButton_Click(object sender, RoutedEventArgs e)
    {
        _loading = true;
        try
        {
            ServerList.SelectedItem = null;
            ClearForm();
            EndpointInput.Text = "http://127.0.0.1:3001/mcp";
            NameInput.Focus();
            StatusText.Text = _isArabic
                ? "أدخل اسم الخادم وعنوان HTTP محليًا. لا توجد مصادقة أو خوادم بعيدة في هذا الإصدار."
                : "Enter a server name and a local HTTP endpoint. Authentication and remote servers are not supported in this release.";
        }
        finally { _loading = false; }
    }

    private void SaveServerButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var profile = new McpServerProfile
            {
                Name = NameInput.Text,
                Endpoint = EndpointInput.Text,
                IsEnabled = EnabledCheckBox.IsChecked == true
            };
            _service.Save(profile);
            _selectedName = profile.Name.Trim();
            RefreshServers(_selectedName);
            StatusText.Text = _isArabic
                ? "تم حفظ إعدادات الخادم محليًا ومشفّرًا للمستخدم الحالي."
                : "The server profile was saved locally and protected for the current Windows user.";
        }
        catch (Exception exception)
        {
            StatusText.Text = (_isArabic ? "تعذر حفظ الخادم: " : "Could not save server: ") + exception.Message;
        }
    }

    private void DeleteServerButton_Click(object sender, RoutedEventArgs e)
    {
        var name = NameInput.Text.Trim();
        if (name.Length == 0 || !_service.GetAll().Any(profile =>
                string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            StatusText.Text = _isArabic ? "حدد خادمًا محفوظًا أولًا." : "Select a saved server first.";
            return;
        }

        var answer = MessageBox.Show(
            this,
            _isArabic ? $"هل تريد حذف إعداد الخادم «{name}»؟" : $"Delete the saved MCP server profile '{name}'?",
            _isArabic ? "تأكيد الحذف" : "Confirm deletion",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
            return;

        _service.Delete(name);
        _selectedName = null;
        RefreshServers();
        CatalogOutput.Clear();
        StatusText.Text = _isArabic ? "تم حذف إعداد الخادم." : "The server profile was deleted.";
    }

    private async void ListToolsButton_Click(object sender, RoutedEventArgs e)
    {
        var name = NameInput.Text.Trim();
        if (name.Length == 0 || _service.Find(name) is null)
        {
            StatusText.Text = _isArabic ? "حدد خادمًا مفعّلًا أولًا." : "Select an enabled server first.";
            return;
        }

        var endpoint = EndpointInput.Text.Trim();
        var answer = MessageBox.Show(
            this,
            _isArabic
                ? $"سيتم إرسال طلب قراءة فقط لاكتشاف أسماء الأدوات ومخططاتها إلى الخادم المحلي التالي:\n{endpoint}\n\nلن يتم تنفيذ أي أداة. أوصاف الخادم ومخططاته بيانات غير موثوقة. هل توافق؟"
                : $"A read-only tools/list request will be sent to this local server:\n{endpoint}\n\nNo tool will be executed. Server descriptions and schemas are untrusted data. Do you approve?",
            _isArabic ? "موافقة على اكتشاف أدوات MCP" : "Approve MCP tool discovery",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
        {
            StatusText.Text = _isArabic ? "لم تتم الموافقة؛ لم يُرسل الطلب." : "Approval declined; no request was sent.";
            return;
        }

        ListToolsButton.IsEnabled = false;
        CatalogOutput.Clear();
        StatusText.Text = _isArabic ? "جارٍ قراءة قائمة الأدوات..." : "Reading the tool catalog...";
        try
        {
            var catalog = await _service.ListToolsAsync(name);
            var builder = new StringBuilder();
            builder.AppendLine($"Server: {catalog.ServerName}");
            builder.AppendLine($"Endpoint: {catalog.Endpoint}");
            builder.AppendLine($"Protocol: {catalog.ProtocolVersion}");
            builder.AppendLine($"Tool count: {catalog.Tools.Count}");
            foreach (var tool in catalog.Tools)
            {
                builder.AppendLine();
                builder.AppendLine($"Tool: {tool.Name}");
                builder.AppendLine($"Description: {tool.Description}");
                builder.AppendLine("Input schema:");
                builder.AppendLine(tool.InputSchemaJson);
            }
            CatalogOutput.Text = builder.ToString();
            StatusText.Text = _isArabic
                ? "اكتمل الاكتشاف. لا يتم تنفيذ الأدوات من هذه الشاشة؛ كل استدعاء من المساعد يتطلب موافقة مستقلة."
                : "Discovery completed. This window does not execute tools; every assistant tool call requires separate approval.";
        }
        catch (Exception exception)
        {
            StatusText.Text = (_isArabic ? "فشل اكتشاف الأدوات: " : "Tool discovery failed: ") + exception.Message;
        }
        finally { ListToolsButton.IsEnabled = true; }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
