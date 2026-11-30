using System.Text.Encodings.Web;
using System.Text.Json;

namespace HabitGrid.Platform.Mcp;

/// <summary>
/// Generates ready-to-paste MCP client configuration snippets for Claude Desktop, Cursor, and Antigravity.
/// </summary>
public static class McpClientConfigGenerator
{
    private static readonly JsonSerializerOptions PrettyJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// Builds a ready-to-paste <c>mcpServers</c> JSON snippet launching the HabitGrid executable in <c>--mcp</c> stdio mode.
    /// </summary>
    public static string BuildClaudeDesktopJson(string exePath, string serverKey = LocalMcpServer.ServerName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(serverKey);

        var config = new Dictionary<string, object>
        {
            ["mcpServers"] = new Dictionary<string, object>
            {
                [serverKey.Trim()] = new Dictionary<string, object>
                {
                    ["command"] = exePath.Trim(),
                    ["args"] = new[] { "--mcp" }
                }
            }
        };

        return JsonSerializer.Serialize(config, PrettyJsonOptions);
    }
}
