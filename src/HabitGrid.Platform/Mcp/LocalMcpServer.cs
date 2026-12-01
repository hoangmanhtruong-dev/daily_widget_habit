using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HabitGrid.Platform.Mcp;

/// <summary>
/// Local Model Context Protocol (MCP) Server Bridge speaking newline-delimited JSON-RPC 2.0 over stdio
/// (or any in-memory <see cref="TextReader"/> / <see cref="TextWriter"/> pair for deterministic testing).
/// </summary>
public sealed class LocalMcpServer
{
    public const string ProtocolVersion = "2024-11-05";
    public const string ServerName = "habitgrid-studio";
    public const string ServerVersion = "6.0.0";

    public const string ToolGetTodayBentoSummary = "get_today_bento_summary";
    public const string ToolGetGoalsAndRoadmaps = "get_goals_and_roadmaps";
    public const string ToolGetFocusAnalytics = "get_focus_analytics";
    public const string ToolLogHabitCheckIn = "log_habit_checkin";
    public const string ToolScheduleTimeBlock = "schedule_time_block";

    private const int ErrorCodeParseError = -32700;
    private const int ErrorCodeInvalidRequest = -32600;
    private const int ErrorCodeMethodNotFound = -32601;
    private const int ErrorCodeInvalidParams = -32602;

    private static readonly JsonSerializerOptions WireJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly JsonSerializerOptions PayloadJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IMcpDataProvider _dataProvider;
    private readonly string _serverVersion;

    public LocalMcpServer(IMcpDataProvider dataProvider, string serverVersion = ServerVersion)
    {
        _dataProvider = dataProvider ?? throw new ArgumentNullException(nameof(dataProvider));
        _serverVersion = string.IsNullOrWhiteSpace(serverVersion) ? ServerVersion : serverVersion.Trim();
    }

    /// <summary>Runs the MCP server loop over standard input and standard output.</summary>
    public Task RunStdioAsync(CancellationToken ct = default)
        => RunAsync(Console.In, Console.Out, ct);

    /// <summary>
    /// Reads newline-delimited JSON-RPC 2.0 messages from <paramref name="input"/> and writes responses to <paramref name="output"/>.
    /// </summary>
    public async Task RunAsync(TextReader input, TextWriter output, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);

        while (!ct.IsCancellationRequested)
        {
            string? line;
            try
            {
                line = await input.ReadLineAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (line is null)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var response = await HandleMessageAsync(line, ct).ConfigureAwait(false);
            if (response is not null)
            {
                await output.WriteLineAsync(response.AsMemory(), ct).ConfigureAwait(false);
                await output.FlushAsync(ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Processes a single JSON-RPC 2.0 request/notification line and returns the serialized JSON-RPC response,
    /// or <c>null</c> when the message is a notification that requires no reply.
    /// </summary>
    public async Task<string?> HandleMessageAsync(string rawJson, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return BuildJsonRpcError(null, ErrorCodeParseError, "Parse error: empty message.");
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawJson);
        }
        catch (JsonException)
        {
            return BuildJsonRpcError(null, ErrorCodeParseError, "Parse error: invalid JSON.");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return BuildJsonRpcError(null, ErrorCodeInvalidRequest, "Invalid Request: expected a JSON object.");
            }

            var hasId = root.TryGetProperty("id", out var idElement);
            var idNode = hasId ? CloneIdNode(idElement) : null;

            if (root.TryGetProperty("jsonrpc", out var versionElement) &&
                (versionElement.ValueKind != JsonValueKind.String || !string.Equals(versionElement.GetString(), "2.0", StringComparison.Ordinal)))
            {
                return BuildJsonRpcError(idNode, ErrorCodeInvalidRequest, "Invalid Request: jsonrpc version must be '2.0'.");
            }

            if (!root.TryGetProperty("method", out var methodElement) ||
                methodElement.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(methodElement.GetString()))
            {
                return BuildJsonRpcError(idNode, ErrorCodeInvalidRequest, "Invalid Request: missing or invalid 'method'.");
            }

            var method = methodElement.GetString()!;
            var hasParams = root.TryGetProperty("params", out var paramsElement);

            // Standard MCP notifications produce no response.
            if (string.Equals(method, "notifications/initialized", StringComparison.Ordinal) ||
                string.Equals(method, "notifications/cancelled", StringComparison.Ordinal))
            {
                return null;
            }

            // Per JSON-RPC 2.0, unknown notifications (no 'id' property) must not produce a response.
            if (!hasId)
            {
                return null;
            }

            return method switch
            {
                "initialize" => HandleInitialize(idNode),
                "ping" => BuildJsonRpcResult(idNode, new JsonObject()),
                "tools/list" => HandleToolsList(idNode),
                "tools/call" => await HandleToolsCallAsync(idNode, hasParams ? paramsElement : null, ct).ConfigureAwait(false),
                _ => BuildJsonRpcError(idNode, ErrorCodeMethodNotFound, $"Method not found: '{method}'.")
            };
        }
    }

    private string HandleInitialize(JsonNode? idNode)
    {
        var result = new JsonObject
        {
            ["protocolVersion"] = ProtocolVersion,
            ["capabilities"] = new JsonObject
            {
                ["tools"] = new JsonObject()
            },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = ServerName,
                ["version"] = _serverVersion
            }
        };

        return BuildJsonRpcResult(idNode, result);
    }

    private static string HandleToolsList(JsonNode? idNode)
    {
        var tools = new JsonArray
        {
            CreateToolSchema(
                ToolGetTodayBentoSummary,
                "Returns the HabitGrid Today Bento summary including habits, completion rate, overall momentum, focus minutes, and coin balance.",
                new JsonObject
                {
                    ["date"] = CreateProperty("string", "Optional ISO date (YYYY-MM-DD). Defaults to today.")
                }),

            CreateToolSchema(
                ToolGetGoalsAndRoadmaps,
                "Returns HabitGrid goals, roadmap milestones, progress percentages, and linked habits.",
                new JsonObject
                {
                    ["includeCompleted"] = CreateProperty("boolean", "Whether to include completed goals. Defaults to false.")
                }),

            CreateToolSchema(
                ToolGetFocusAnalytics,
                "Returns Flowmodoro/Focus session analytics and daily breakdown over a rolling window of days.",
                new JsonObject
                {
                    ["days"] = new JsonObject
                    {
                        ["type"] = "integer",
                        ["description"] = "Number of days to analyze (1 to 365). Defaults to 7.",
                        ["minimum"] = 1,
                        ["maximum"] = 365
                    }
                }),

            CreateToolSchema(
                ToolLogHabitCheckIn,
                "Logs a habit check-in for the specified habit and optional date/value/note.",
                new JsonObject
                {
                    ["habitId"] = CreateProperty("string", "Identifier of the habit to check in."),
                    ["value"] = CreateProperty("number", "Check-in value (defaults to 1.0)."),
                    ["date"] = CreateProperty("string", "Optional ISO date (YYYY-MM-DD). Defaults to today."),
                    ["note"] = CreateProperty("string", "Optional check-in note.")
                },
                required: ["habitId"]),

            CreateToolSchema(
                ToolScheduleTimeBlock,
                "Schedules a focus time block on the HabitGrid daily timeline.",
                new JsonObject
                {
                    ["title"] = CreateProperty("string", "Title of the time block."),
                    ["date"] = CreateProperty("string", "Optional ISO date (YYYY-MM-DD). Defaults to today."),
                    ["startTime"] = CreateProperty("string", "Start time in 24-hour HH:mm format (e.g., '09:30')."),
                    ["durationMinutes"] = new JsonObject
                    {
                        ["type"] = "integer",
                        ["description"] = "Duration in minutes (5 to 480).",
                        ["minimum"] = 5,
                        ["maximum"] = 480
                    },
                    ["habitId"] = CreateProperty("string", "Optional linked habit ID."),
                    ["goalId"] = CreateProperty("string", "Optional linked goal ID.")
                },
                required: ["title", "startTime", "durationMinutes"])
        };

        var result = new JsonObject
        {
            ["tools"] = tools
        };

        return BuildJsonRpcResult(idNode, result);
    }

    private async Task<string> HandleToolsCallAsync(JsonNode? idNode, JsonElement? paramsElement, CancellationToken ct)
    {
        if (paramsElement is null || paramsElement.Value.ValueKind != JsonValueKind.Object)
        {
            return BuildJsonRpcError(idNode, ErrorCodeInvalidParams, "Invalid params: expected an object with 'name'.");
        }

        var p = paramsElement.Value;
        if (!p.TryGetProperty("name", out var nameElement) ||
            nameElement.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(nameElement.GetString()))
        {
            return BuildJsonRpcError(idNode, ErrorCodeInvalidParams, "Invalid params: 'name' is required.");
        }

        var toolName = nameElement.GetString()!;
        JsonElement? arguments = null;
        if (p.TryGetProperty("arguments", out var argsElement))
        {
            if (argsElement.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null))
            {
                return BuildJsonRpcError(idNode, ErrorCodeInvalidParams, "Invalid params: 'arguments' must be a JSON object.");
            }

            if (argsElement.ValueKind == JsonValueKind.Object)
            {
                arguments = argsElement;
            }
        }

        // Pro entitlement gate: Free tier is cleanly rejected with an actionable MCP tool error.
        if (!_dataProvider.IsProUnlocked)
        {
            return BuildToolErrorResult(
                idNode,
                "HabitGrid Pro is required to execute Local MCP Server tools. Upgrade to HabitGrid Pro to connect Claude Desktop, Cursor, or Antigravity.");
        }

        try
        {
            return toolName switch
            {
                ToolGetTodayBentoSummary => await DispatchTodayBentoSummaryAsync(idNode, arguments, ct).ConfigureAwait(false),
                ToolGetGoalsAndRoadmaps => await DispatchGoalsAndRoadmapsAsync(idNode, arguments, ct).ConfigureAwait(false),
                ToolGetFocusAnalytics => await DispatchFocusAnalyticsAsync(idNode, arguments, ct).ConfigureAwait(false),
                ToolLogHabitCheckIn => await DispatchLogHabitCheckInAsync(idNode, arguments, ct).ConfigureAwait(false),
                ToolScheduleTimeBlock => await DispatchScheduleTimeBlockAsync(idNode, arguments, ct).ConfigureAwait(false),
                _ => BuildJsonRpcError(idNode, ErrorCodeInvalidParams, $"Unknown tool: '{toolName}'.")
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return BuildToolErrorResult(idNode, $"Tool '{toolName}' failed: {ex.Message}");
        }
    }

    private async Task<string> DispatchTodayBentoSummaryAsync(JsonNode? idNode, JsonElement? arguments, CancellationToken ct)
    {
        if (!TryGetOptionalDate(arguments, "date", out var date, out var error))
        {
            return BuildToolErrorResult(idNode, error!);
        }

        var summary = await _dataProvider.GetTodayBentoSummaryAsync(date, ct).ConfigureAwait(false);
        return BuildToolSuccessResult(idNode, summary);
    }

    private async Task<string> DispatchGoalsAndRoadmapsAsync(JsonNode? idNode, JsonElement? arguments, CancellationToken ct)
    {
        var includeCompleted = false;
        if (arguments is { } args && args.TryGetProperty("includeCompleted", out var prop) && prop.ValueKind != JsonValueKind.Null)
        {
            if (prop.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return BuildToolErrorResult(idNode, "Parameter 'includeCompleted' must be a boolean.");
            }

            includeCompleted = prop.GetBoolean();
        }

        var goals = await _dataProvider.GetGoalsAndRoadmapsAsync(includeCompleted, ct).ConfigureAwait(false);
        return BuildToolSuccessResult(idNode, goals);
    }

    private async Task<string> DispatchFocusAnalyticsAsync(JsonNode? idNode, JsonElement? arguments, CancellationToken ct)
    {
        var days = 7;
        if (arguments is { } args && args.TryGetProperty("days", out var prop) && prop.ValueKind != JsonValueKind.Null)
        {
            if (prop.ValueKind != JsonValueKind.Number || !prop.TryGetInt32(out days))
            {
                return BuildToolErrorResult(idNode, "Parameter 'days' must be an integer.");
            }

            if (days is < 1 or > 365)
            {
                return BuildToolErrorResult(idNode, "Parameter 'days' must be between 1 and 365.");
            }
        }

        var analytics = await _dataProvider.GetFocusAnalyticsAsync(days, ct).ConfigureAwait(false);
        return BuildToolSuccessResult(idNode, analytics);
    }

    private async Task<string> DispatchLogHabitCheckInAsync(JsonNode? idNode, JsonElement? arguments, CancellationToken ct)
    {
        if (arguments is not { } args)
        {
            return BuildToolErrorResult(idNode, "Missing required argument 'habitId'.");
        }

        if (!TryGetRequiredString(args, "habitId", out var habitId, out var idError))
        {
            return BuildToolErrorResult(idNode, idError!);
        }

        var value = 1.0;
        if (args.TryGetProperty("value", out var valueProp) && valueProp.ValueKind != JsonValueKind.Null)
        {
            if (valueProp.ValueKind != JsonValueKind.Number || !valueProp.TryGetDouble(out value) || double.IsNaN(value) || double.IsInfinity(value))
            {
                return BuildToolErrorResult(idNode, "Parameter 'value' must be a finite number.");
            }
        }

        if (!TryGetOptionalDate(args, "date", out var date, out var dateError))
        {
            return BuildToolErrorResult(idNode, dateError!);
        }

        if (!TryGetOptionalString(args, "note", out var note, out var noteError))
        {
            return BuildToolErrorResult(idNode, noteError!);
        }

        var result = await _dataProvider
            .LogHabitCheckInAsync(new McpCheckInRequest(habitId!, value, date, note), ct)
            .ConfigureAwait(false);

        return BuildToolSuccessResult(idNode, result);
    }

    private async Task<string> DispatchScheduleTimeBlockAsync(JsonNode? idNode, JsonElement? arguments, CancellationToken ct)
    {
        if (arguments is not { } args)
        {
            return BuildToolErrorResult(idNode, "Missing required arguments 'title', 'startTime', and 'durationMinutes'.");
        }

        if (!TryGetRequiredString(args, "title", out var title, out var titleError))
        {
            return BuildToolErrorResult(idNode, titleError!);
        }

        if (!TryGetRequiredString(args, "startTime", out var startTime, out var startError))
        {
            return BuildToolErrorResult(idNode, startError!);
        }

        if (!TimeOnly.TryParseExact(startTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            return BuildToolErrorResult(idNode, "Parameter 'startTime' must be in 24-hour 'HH:mm' format (e.g., '09:30').");
        }

        if (!args.TryGetProperty("durationMinutes", out var durProp) ||
            durProp.ValueKind != JsonValueKind.Number ||
            !durProp.TryGetInt32(out var durationMinutes))
        {
            return BuildToolErrorResult(idNode, "Missing or invalid required integer argument 'durationMinutes'.");
        }

        if (durationMinutes is < 5 or > 480)
        {
            return BuildToolErrorResult(idNode, "Parameter 'durationMinutes' must be between 5 and 480.");
        }

        if (!TryGetOptionalDate(args, "date", out var date, out var dateError))
        {
            return BuildToolErrorResult(idNode, dateError!);
        }

        if (!TryGetOptionalString(args, "habitId", out var habitId, out var habitError))
        {
            return BuildToolErrorResult(idNode, habitError!);
        }

        if (!TryGetOptionalString(args, "goalId", out var goalId, out var goalError))
        {
            return BuildToolErrorResult(idNode, goalError!);
        }

        var result = await _dataProvider
            .ScheduleTimeBlockAsync(
                new McpScheduleTimeBlockRequest(title!, date, startTime!, durationMinutes, habitId, goalId),
                ct)
            .ConfigureAwait(false);

        return BuildToolSuccessResult(idNode, result);
    }

    private static bool TryGetRequiredString(JsonElement obj, string name, out string? value, out string? error)
    {
        value = null;
        error = null;
        if (!obj.TryGetProperty(name, out var prop) ||
            prop.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(prop.GetString()))
        {
            error = $"Missing or empty required string argument '{name}'.";
            return false;
        }

        value = prop.GetString()!.Trim();
        return true;
    }

    private static bool TryGetOptionalString(JsonElement obj, string name, out string? value, out string? error)
    {
        value = null;
        error = null;
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (prop.ValueKind != JsonValueKind.String)
        {
            error = $"Parameter '{name}' must be a string.";
            return false;
        }

        value = prop.GetString();
        return true;
    }

    private static bool TryGetOptionalDate(JsonElement? obj, string name, out DateOnly? value, out string? error)
    {
        value = null;
        error = null;
        if (obj is not { } element || !element.TryGetProperty(name, out var prop) || prop.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (prop.ValueKind != JsonValueKind.String)
        {
            error = $"Parameter '{name}' must be an ISO date string (YYYY-MM-DD).";
            return false;
        }

        var raw = prop.GetString();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        if (!DateOnly.TryParseExact(raw.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            error = $"Parameter '{name}' must be formatted as YYYY-MM-DD.";
            return false;
        }

        value = parsed;
        return true;
    }

    private static JsonObject CreateProperty(string type, string description) => new()
    {
        ["type"] = type,
        ["description"] = description
    };

    private static JsonObject CreateToolSchema(
        string name,
        string description,
        JsonObject properties,
        string[]? required = null)
    {
        var inputSchema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["additionalProperties"] = false
        };

        if (required is { Length: > 0 })
        {
            var reqArray = new JsonArray();
            foreach (var r in required)
            {
                reqArray.Add(r);
            }

            inputSchema["required"] = reqArray;
        }

        return new JsonObject
        {
            ["name"] = name,
            ["description"] = description,
            ["inputSchema"] = inputSchema
        };
    }

    private static string BuildToolSuccessResult<T>(JsonNode? idNode, T payload)
    {
        var jsonText = JsonSerializer.Serialize(payload, PayloadJsonOptions);
        var result = new JsonObject
        {
            ["content"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "text",
                    ["text"] = jsonText
                }
            },
            ["isError"] = false
        };

        return BuildJsonRpcResult(idNode, result);
    }

    private static string BuildToolErrorResult(JsonNode? idNode, string message)
    {
        var result = new JsonObject
        {
            ["content"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "text",
                    ["text"] = message
                }
            },
            ["isError"] = true
        };

        return BuildJsonRpcResult(idNode, result);
    }

    private static string BuildJsonRpcResult(JsonNode? idNode, JsonNode result)
    {
        var envelope = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = idNode?.DeepClone(),
            ["result"] = result
        };

        return envelope.ToJsonString(WireJsonOptions);
    }

    private static string BuildJsonRpcError(JsonNode? idNode, int code, string message)
    {
        var envelope = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = idNode?.DeepClone(),
            ["error"] = new JsonObject
            {
                ["code"] = code,
                ["message"] = message
            }
        };

        return envelope.ToJsonString(WireJsonOptions);
    }

    private static JsonNode? CloneIdNode(JsonElement idElement) => idElement.ValueKind switch
    {
        JsonValueKind.String => JsonValue.Create(idElement.GetString()),
        JsonValueKind.Number when idElement.TryGetInt64(out var l) => JsonValue.Create(l),
        JsonValueKind.Number => JsonValue.Create(idElement.GetDouble()),
        JsonValueKind.Null => null,
        _ => JsonNode.Parse(idElement.GetRawText())
    };
}
