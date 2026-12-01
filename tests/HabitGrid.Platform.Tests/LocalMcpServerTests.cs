using System.Text.Json;
using FluentAssertions;
using HabitGrid.Platform.Mcp;

namespace HabitGrid.Platform.Tests;

public sealed class LocalMcpServerTests
{
    [Fact]
    public async Task Initialize_ReturnsProtocolVersionCapabilitiesAndServerInfo()
    {
        var server = new LocalMcpServer(new FakeMcpDataProvider { IsProUnlocked = true });

        var response = await server.HandleMessageAsync(
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05","capabilities":{},"clientInfo":{"name":"test-client","version":"1.0"}}}""");

        response.Should().NotBeNull();
        using var doc = JsonDocument.Parse(response!);
        var root = doc.RootElement;

        root.GetProperty("jsonrpc").GetString().Should().Be("2.0");
        root.GetProperty("id").GetInt32().Should().Be(1);

        var result = root.GetProperty("result");
        result.GetProperty("protocolVersion").GetString().Should().Be("2024-11-05");
        result.GetProperty("serverInfo").GetProperty("name").GetString().Should().Be("habitgrid-studio");
        result.GetProperty("serverInfo").GetProperty("version").GetString().Should().Be(LocalMcpServer.ServerVersion);
        result.GetProperty("capabilities").GetProperty("tools").ValueKind.Should().Be(JsonValueKind.Object);
    }

    [Fact]
    public async Task NotificationsInitialized_ReturnsNoResponse()
    {
        var server = new LocalMcpServer(new FakeMcpDataProvider { IsProUnlocked = true });

        var response = await server.HandleMessageAsync(
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""");

        response.Should().BeNull();
    }

    [Fact]
    public async Task ToolsList_ReturnsAllFiveExpectedToolSchemas()
    {
        var server = new LocalMcpServer(new FakeMcpDataProvider { IsProUnlocked = false });

        var response = await server.HandleMessageAsync(
            """{"jsonrpc":"2.0","id":"req-tools","method":"tools/list"}""");

        response.Should().NotBeNull();
        using var doc = JsonDocument.Parse(response!);
        var root = doc.RootElement;

        root.GetProperty("id").GetString().Should().Be("req-tools");
        var tools = root.GetProperty("result").GetProperty("tools").EnumerateArray().ToList();
        tools.Should().HaveCount(5);

        var names = tools.Select(t => t.GetProperty("name").GetString()).ToList();
        names.Should().BeEquivalentTo(
            [
                "get_today_bento_summary",
                "get_goals_and_roadmaps",
                "get_focus_analytics",
                "log_habit_checkin",
                "schedule_time_block"
            ]);

        foreach (var tool in tools)
        {
            tool.GetProperty("description").GetString().Should().NotBeNullOrWhiteSpace();
            var schema = tool.GetProperty("inputSchema");
            schema.GetProperty("type").GetString().Should().Be("object");
            schema.GetProperty("properties").ValueKind.Should().Be(JsonValueKind.Object);
        }

        var checkInSchema = tools.Single(t => t.GetProperty("name").GetString() == "log_habit_checkin").GetProperty("inputSchema");
        checkInSchema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).Should().Contain("habitId");

        var scheduleSchema = tools.Single(t => t.GetProperty("name").GetString() == "schedule_time_block").GetProperty("inputSchema");
        scheduleSchema.GetProperty("required").EnumerateArray().Select(e => e.GetString())
            .Should().BeEquivalentTo(["title", "startTime", "durationMinutes"]);
    }

    [Fact]
    public async Task ToolsCall_WhenFreeTier_ReturnsProRequiredToolErrorWithoutInvokingProvider()
    {
        var provider = new FakeMcpDataProvider { IsProUnlocked = false };
        var server = new LocalMcpServer(provider);

        var response = await server.HandleMessageAsync(
            """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"get_today_bento_summary","arguments":{}}}""");

        response.Should().NotBeNull();
        using var doc = JsonDocument.Parse(response!);
        var result = doc.RootElement.GetProperty("result");

        result.GetProperty("isError").GetBoolean().Should().BeTrue();
        var text = result.GetProperty("content")[0].GetProperty("text").GetString();
        text.Should().Contain("HabitGrid Pro");
        provider.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task ToolsCall_GetTodayBentoSummary_DispatchesAndReturnsStructuredJson()
    {
        var provider = new FakeMcpDataProvider { IsProUnlocked = true };
        var server = new LocalMcpServer(provider);

        var response = await server.HandleMessageAsync(
            """{"jsonrpc":"2.0","id":10,"method":"tools/call","params":{"name":"get_today_bento_summary","arguments":{"date":"2026-11-29"}}}""");

        provider.LastSummaryDate.Should().Be(new DateOnly(2026, 11, 29));

        using var payload = ParseSuccessfulToolPayload(response);
        payload.RootElement.GetProperty("date").GetString().Should().Be("2026-11-29");
        payload.RootElement.GetProperty("completedCount").GetInt32().Should().Be(3);
        payload.RootElement.GetProperty("totalCount").GetInt32().Should().Be(4);
        payload.RootElement.GetProperty("overallMomentum").GetDouble().Should().BeApproximately(84.5, 0.01);
        payload.RootElement.GetProperty("habits").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task ToolsCall_GetGoalsAndRoadmaps_DispatchesIncludeCompletedFlag()
    {
        var provider = new FakeMcpDataProvider { IsProUnlocked = true };
        var server = new LocalMcpServer(provider);

        var response = await server.HandleMessageAsync(
            """{"jsonrpc":"2.0","id":11,"method":"tools/call","params":{"name":"get_goals_and_roadmaps","arguments":{"includeCompleted":true}}}""");

        provider.LastIncludeCompleted.Should().BeTrue();

        using var payload = ParseSuccessfulToolPayload(response);
        payload.RootElement.GetProperty("totalGoals").GetInt32().Should().Be(2);
        payload.RootElement.GetProperty("goals")[0].GetProperty("title").GetString().Should().Be("Ship HabitGrid 6.0");
        payload.RootElement.GetProperty("goals")[0].GetProperty("milestones").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task ToolsCall_GetFocusAnalytics_DispatchesDaysWindow()
    {
        var provider = new FakeMcpDataProvider { IsProUnlocked = true };
        var server = new LocalMcpServer(provider);

        var response = await server.HandleMessageAsync(
            """{"jsonrpc":"2.0","id":12,"method":"tools/call","params":{"name":"get_focus_analytics","arguments":{"days":14}}}""");

        provider.LastAnalyticsDays.Should().Be(14);

        using var payload = ParseSuccessfulToolPayload(response);
        payload.RootElement.GetProperty("windowDays").GetInt32().Should().Be(14);
        payload.RootElement.GetProperty("totalMinutes").GetInt32().Should().Be(420);
        payload.RootElement.GetProperty("peakFocusHour").GetInt32().Should().Be(10);
    }

    [Fact]
    public async Task ToolsCall_LogHabitCheckIn_DispatchesRequestAndReturnsResult()
    {
        var provider = new FakeMcpDataProvider { IsProUnlocked = true };
        var server = new LocalMcpServer(provider);

        var response = await server.HandleMessageAsync(
            """{"jsonrpc":"2.0","id":13,"method":"tools/call","params":{"name":"log_habit_checkin","arguments":{"habitId":"h-deep-work","value":2,"date":"2026-11-29","note":"Finished MCP bridge"}}}""");

        provider.LastCheckInRequest.Should().NotBeNull();
        provider.LastCheckInRequest!.HabitId.Should().Be("h-deep-work");
        provider.LastCheckInRequest.Value.Should().Be(2.0);
        provider.LastCheckInRequest.Date.Should().Be(new DateOnly(2026, 11, 29));
        provider.LastCheckInRequest.Note.Should().Be("Finished MCP bridge");

        using var payload = ParseSuccessfulToolPayload(response);
        payload.RootElement.GetProperty("success").GetBoolean().Should().BeTrue();
        payload.RootElement.GetProperty("habitId").GetString().Should().Be("h-deep-work");
        payload.RootElement.GetProperty("xpAwarded").GetInt32().Should().Be(25);
    }

    [Fact]
    public async Task ToolsCall_ScheduleTimeBlock_DispatchesRequestAndReturnsResult()
    {
        var provider = new FakeMcpDataProvider { IsProUnlocked = true };
        var server = new LocalMcpServer(provider);

        var response = await server.HandleMessageAsync(
            """{"jsonrpc":"2.0","id":14,"method":"tools/call","params":{"name":"schedule_time_block","arguments":{"title":"Deep Work Sprint","date":"2026-11-29","startTime":"09:30","durationMinutes":90,"habitId":"h-deep-work","goalId":"g-v6"}}}""");

        provider.LastTimeBlockRequest.Should().NotBeNull();
        provider.LastTimeBlockRequest!.Title.Should().Be("Deep Work Sprint");
        provider.LastTimeBlockRequest.Date.Should().Be(new DateOnly(2026, 11, 29));
        provider.LastTimeBlockRequest.StartTime.Should().Be("09:30");
        provider.LastTimeBlockRequest.DurationMinutes.Should().Be(90);
        provider.LastTimeBlockRequest.HabitId.Should().Be("h-deep-work");
        provider.LastTimeBlockRequest.GoalId.Should().Be("g-v6");

        using var payload = ParseSuccessfulToolPayload(response);
        payload.RootElement.GetProperty("success").GetBoolean().Should().BeTrue();
        payload.RootElement.GetProperty("blockId").GetString().Should().Be("blk-101");
        payload.RootElement.GetProperty("durationMinutes").GetInt32().Should().Be(90);
    }

    [Fact]
    public async Task InvalidJson_ReturnsParseErrorMinus32700()
    {
        var server = new LocalMcpServer(new FakeMcpDataProvider { IsProUnlocked = true });

        var response = await server.HandleMessageAsync("{not-valid-json");

        using var doc = JsonDocument.Parse(response!);
        var error = doc.RootElement.GetProperty("error");
        error.GetProperty("code").GetInt32().Should().Be(-32700);
        doc.RootElement.GetProperty("id").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task UnknownMethod_WithId_ReturnsMethodNotFoundMinus32601()
    {
        var server = new LocalMcpServer(new FakeMcpDataProvider { IsProUnlocked = true });

        var response = await server.HandleMessageAsync(
            """{"jsonrpc":"2.0","id":99,"method":"resources/unknown"}""");

        using var doc = JsonDocument.Parse(response!);
        doc.RootElement.GetProperty("id").GetInt32().Should().Be(99);
        var error = doc.RootElement.GetProperty("error");
        error.GetProperty("code").GetInt32().Should().Be(-32601);
        error.GetProperty("message").GetString().Should().Contain("resources/unknown");
    }

    [Fact]
    public async Task UnknownToolName_ReturnsInvalidParamsMinus32602()
    {
        var server = new LocalMcpServer(new FakeMcpDataProvider { IsProUnlocked = true });

        var response = await server.HandleMessageAsync(
            """{"jsonrpc":"2.0","id":100,"method":"tools/call","params":{"name":"delete_everything","arguments":{}}}""");

        using var doc = JsonDocument.Parse(response!);
        var error = doc.RootElement.GetProperty("error");
        error.GetProperty("code").GetInt32().Should().Be(-32602);
        error.GetProperty("message").GetString().Should().Contain("delete_everything");
    }

    [Theory]
    [InlineData("""{"jsonrpc":"2.0","id":21,"method":"tools/call","params":{"name":"log_habit_checkin","arguments":{}}}""", "habitId")]
    [InlineData("""{"jsonrpc":"2.0","id":22,"method":"tools/call","params":{"name":"get_today_bento_summary","arguments":{"date":"29-11-2026"}}}""", "YYYY-MM-DD")]
    [InlineData("""{"jsonrpc":"2.0","id":23,"method":"tools/call","params":{"name":"schedule_time_block","arguments":{"title":"Focus","startTime":"9:30am","durationMinutes":30}}}""", "HH:mm")]
    [InlineData("""{"jsonrpc":"2.0","id":24,"method":"tools/call","params":{"name":"schedule_time_block","arguments":{"title":"Focus","startTime":"09:30","durationMinutes":2}}}""", "5 and 480")]
    [InlineData("""{"jsonrpc":"2.0","id":25,"method":"tools/call","params":{"name":"get_focus_analytics","arguments":{"days":999}}}""", "1 and 365")]
    public async Task ToolsCall_InvalidArguments_ReturnsCleanToolError(string requestJson, string expectedHint)
    {
        var server = new LocalMcpServer(new FakeMcpDataProvider { IsProUnlocked = true });

        var response = await server.HandleMessageAsync(requestJson);

        using var doc = JsonDocument.Parse(response!);
        var result = doc.RootElement.GetProperty("result");
        result.GetProperty("isError").GetBoolean().Should().BeTrue();
        result.GetProperty("content")[0].GetProperty("text").GetString().Should().Contain(expectedHint);
    }

    [Fact]
    public async Task RunAsync_ProcessesNewlineDelimitedSessionOverTextReaderAndTextWriter()
    {
        var provider = new FakeMcpDataProvider { IsProUnlocked = true };
        var server = new LocalMcpServer(provider);

        var inputLines = string.Join(
            Environment.NewLine,
            """{"jsonrpc":"2.0","id":1,"method":"initialize"}""",
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""",
            "",
            """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""",
            """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"get_focus_analytics","arguments":{"days":7}}}""",
            """{"jsonrpc":"2.0","id":4,"method":"ping"}""");

        using var reader = new StringReader(inputLines);
        using var writer = new StringWriter();

        await server.RunAsync(reader, writer);

        var outputLines = writer.ToString()
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

        // 4 requests with IDs -> 4 responses (notifications/initialized and blank line emit nothing).
        outputLines.Should().HaveCount(4);

        using var r1 = JsonDocument.Parse(outputLines[0]);
        r1.RootElement.GetProperty("id").GetInt32().Should().Be(1);
        r1.RootElement.GetProperty("result").GetProperty("protocolVersion").GetString().Should().Be("2024-11-05");

        using var r2 = JsonDocument.Parse(outputLines[1]);
        r2.RootElement.GetProperty("id").GetInt32().Should().Be(2);
        r2.RootElement.GetProperty("result").GetProperty("tools").GetArrayLength().Should().Be(5);

        using var r3 = JsonDocument.Parse(outputLines[2]);
        r3.RootElement.GetProperty("id").GetInt32().Should().Be(3);
        r3.RootElement.GetProperty("result").GetProperty("isError").GetBoolean().Should().BeFalse();

        using var r4 = JsonDocument.Parse(outputLines[3]);
        r4.RootElement.GetProperty("id").GetInt32().Should().Be(4);
        r4.RootElement.GetProperty("result").ValueKind.Should().Be(JsonValueKind.Object);
    }

    [Fact]
    public async Task ToolsCall_WhenProviderThrows_ReturnsToolErrorAndServerStaysAlive()
    {
        var provider = new FakeMcpDataProvider { IsProUnlocked = true, ThrowOnFocusAnalytics = true };
        var server = new LocalMcpServer(provider);

        var response = await server.HandleMessageAsync(
            """{"jsonrpc":"2.0","id":55,"method":"tools/call","params":{"name":"get_focus_analytics"}}""");

        using var doc = JsonDocument.Parse(response!);
        var result = doc.RootElement.GetProperty("result");
        result.GetProperty("isError").GetBoolean().Should().BeTrue();
        result.GetProperty("content")[0].GetProperty("text").GetString().Should().Contain("Simulated SQLite error");
    }

    [Fact]
    public void BuildClaudeDesktopJson_ProducesValidReadyToPasteConfigSnippet()
    {
        const string exePath = @"C:\Program Files\HabitGrid\HabitGrid.WinUI.exe";

        var json = McpClientConfigGenerator.BuildClaudeDesktopJson(exePath);

        using var doc = JsonDocument.Parse(json);
        var serverEntry = doc.RootElement
            .GetProperty("mcpServers")
            .GetProperty("habitgrid-studio");

        serverEntry.GetProperty("command").GetString().Should().Be(exePath);
        serverEntry.GetProperty("args").EnumerateArray().Select(a => a.GetString())
            .Should().Equal("--mcp");
    }

    [Fact]
    public void BuildClaudeDesktopJson_RejectsBlankExePath()
    {
        var act = () => McpClientConfigGenerator.BuildClaudeDesktopJson("   ");
        act.Should().Throw<ArgumentException>();
    }

    private static JsonDocument ParseSuccessfulToolPayload(string? response)
    {
        response.Should().NotBeNull();
        using var envelope = JsonDocument.Parse(response!);
        var result = envelope.RootElement.GetProperty("result");
        result.GetProperty("isError").GetBoolean().Should().BeFalse();
        var content = result.GetProperty("content");
        content.GetArrayLength().Should().Be(1);
        content[0].GetProperty("type").GetString().Should().Be("text");
        var text = content[0].GetProperty("text").GetString();
        text.Should().NotBeNullOrWhiteSpace();
        return JsonDocument.Parse(text!);
    }

    private sealed class FakeMcpDataProvider : IMcpDataProvider
    {
        public bool IsProUnlocked { get; set; }
        public bool ThrowOnFocusAnalytics { get; set; }
        public int CallCount { get; private set; }
        public DateOnly? LastSummaryDate { get; private set; }
        public bool LastIncludeCompleted { get; private set; }
        public int LastAnalyticsDays { get; private set; }
        public McpCheckInRequest? LastCheckInRequest { get; private set; }
        public McpScheduleTimeBlockRequest? LastTimeBlockRequest { get; private set; }

        public Task<McpTodayBentoSummary> GetTodayBentoSummaryAsync(DateOnly? date = null, CancellationToken ct = default)
        {
            CallCount++;
            LastSummaryDate = date;
            var dateStr = (date ?? new DateOnly(2026, 11, 29)).ToString("yyyy-MM-dd");
            return Task.FromResult(new McpTodayBentoSummary(
                Date: dateStr,
                CompletedCount: 3,
                TotalCount: 4,
                CompletionRate: 0.75,
                OverallMomentum: 84.5,
                FocusMinutesToday: 95,
                CoinsBalance: 320,
                Habits:
                [
                    new McpHabitSummary("h-deep-work", "Deep Work", "Duration", true, 90, 90, 12, 91.0)
                ]));
        }

        public Task<McpGoalsOverview> GetGoalsAndRoadmapsAsync(bool includeCompleted = false, CancellationToken ct = default)
        {
            CallCount++;
            LastIncludeCompleted = includeCompleted;
            return Task.FromResult(new McpGoalsOverview(
                TotalGoals: 2,
                ActiveGoals: 1,
                CompletedGoals: 1,
                Goals:
                [
                    new McpGoalRoadmap(
                        Id: "g-v6",
                        Title: "Ship HabitGrid 6.0",
                        Status: "Active",
                        ProgressPercent: 72.5,
                        TargetDate: "2026-12-15",
                        LinkedHabitIds: ["h-deep-work"],
                        Milestones:
                        [
                            new McpGoalMilestone("m-1", "Local MCP Server Bridge", true, "2026-11-29")
                        ])
                ]));
        }

        public Task<McpFocusAnalytics> GetFocusAnalyticsAsync(int days = 7, CancellationToken ct = default)
        {
            CallCount++;
            LastAnalyticsDays = days;
            if (ThrowOnFocusAnalytics)
            {
                throw new InvalidOperationException("Simulated SQLite error");
            }

            return Task.FromResult(new McpFocusAnalytics(
                WindowDays: days,
                TotalMinutes: 420,
                TotalSessions: 14,
                AverageSessionMinutes: 30.0,
                PeakFocusHour: 10,
                DailyBreakdown:
                [
                    new McpDailyFocusMetric("2026-11-29", 95, 3)
                ]));
        }

        public Task<McpCheckInResult> LogHabitCheckInAsync(McpCheckInRequest request, CancellationToken ct = default)
        {
            CallCount++;
            LastCheckInRequest = request;
            return Task.FromResult(new McpCheckInResult(
                Success: true,
                HabitId: request.HabitId,
                Date: (request.Date ?? new DateOnly(2026, 11, 29)).ToString("yyyy-MM-dd"),
                NewValue: request.Value,
                IsCompleted: true,
                NewStreak: 13,
                XpAwarded: 25,
                Message: "Check-in recorded."));
        }

        public Task<McpTimeBlockResult> ScheduleTimeBlockAsync(McpScheduleTimeBlockRequest request, CancellationToken ct = default)
        {
            CallCount++;
            LastTimeBlockRequest = request;
            return Task.FromResult(new McpTimeBlockResult(
                Success: true,
                BlockId: "blk-101",
                Title: request.Title,
                Date: (request.Date ?? new DateOnly(2026, 11, 29)).ToString("yyyy-MM-dd"),
                StartTime: request.StartTime,
                DurationMinutes: request.DurationMinutes,
                Message: "Time block scheduled."));
        }
    }
}
