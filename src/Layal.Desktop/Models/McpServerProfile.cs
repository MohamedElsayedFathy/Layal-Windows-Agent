namespace Layal.Models;

/// <summary>A manually configured local MCP server endpoint. Authentication headers and remote URLs are intentionally unsupported.</summary>
public sealed class McpServerProfile
{
    public string Name { get; set; } = string.Empty;
    public string Endpoint { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

