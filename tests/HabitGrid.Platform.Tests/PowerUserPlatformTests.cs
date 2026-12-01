using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using HabitGrid.Core.Domain.Integrations;
using HabitGrid.Platform.Integrations;
using HabitGrid.Platform.Webhook;

namespace HabitGrid.Platform.Tests;

public sealed class PowerUserPlatformTests
{
    [Fact]
    public async Task GitHub_FetchAssignedIssues_SendsRequiredHeadersAndMapsItems()
    {
        HttpRequestMessage? capturedRequest = null;
        const string sampleJson = """
            [
              {
                "id": 1001,
                "number": 42,
                "title": "Fix DPAPI key rotation on startup",
                "html_url": "https://github.com/habitgrid/studio/issues/42",
                "repository": { "full_name": "habitgrid/studio", "name": "studio" },
                "labels": [
                  { "name": "bug" },
                  { "name": "security" }
                ]
              },
              {
                "id": 1002,
                "number": 88,
                "title": "Add loopback webhook documentation",
                "html_url": "https://github.com/habitgrid/docs/pull/88",
                "repository_url": "https://api.github.com/repos/habitgrid/docs",
                "labels": [
                  { "name": "docs" }
                ],
                "pull_request": { "url": "https://api.github.com/repos/habitgrid/docs/pulls/88" }
              }
            ]
            """;

        var handler = new StubHttpMessageHandler(req =>
        {
            capturedRequest = req;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sampleJson, Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler);
        using var client = new ExternalIssueClient(httpClient);

        var items = await client.FetchGitHubIssuesAsync("ghp_super_secret_pat_123");

        capturedRequest.Should().NotBeNull();
        capturedRequest!.Method.Should().Be(HttpMethod.Get);
        capturedRequest.RequestUri!.ToString().Should().Be(ExternalIssueClient.GitHubAssignedIssuesUrl);
        capturedRequest.Headers.Authorization.Should().NotBeNull();
        capturedRequest.Headers.Authorization!.Scheme.Should().Be("Bearer");
        capturedRequest.Headers.Authorization.Parameter.Should().Be("ghp_super_secret_pat_123");
        capturedRequest.Headers.UserAgent.ToString().Should().Contain("HabitGrid-Studio/6.0");

        items.Should().HaveCount(2);
        items[0].Should().BeEquivalentTo(new ExternalIssueItem(
            Id: "1001",
            Provider: ExternalTaskProvider.GitHub,
            Key: "#42",
            Title: "Fix DPAPI key rotation on startup",
            Url: "https://github.com/habitgrid/studio/issues/42",
            RepoOrTeam: "habitgrid/studio",
            Labels: ["bug", "security"]));

        items[1].Id.Should().Be("1002");
        items[1].Key.Should().Be("#88");
        items[1].RepoOrTeam.Should().Be("habitgrid/docs");
        items[1].Labels.Should().Equal("docs");
    }

    [Fact]
    public async Task GitHub_WhenUnauthorized_ThrowsInvalidTokenWithoutLeakingSecret()
    {
        const string secretPat = "ghp_secret_must_never_leak";
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("""{"message":"Bad credentials"}""", Encoding.UTF8, "application/json")
        });

        using var httpClient = new HttpClient(handler);
        using var client = new ExternalIssueClient(httpClient);

        var act = () => client.FetchGitHubIssuesAsync(secretPat);
        var ex = await act.Should().ThrowAsync<ExternalIssueException>();
        ex.Which.Provider.Should().Be(ExternalTaskProvider.GitHub);
        ex.Which.ErrorKind.Should().Be(ExternalIssueErrorKind.InvalidToken);
        ex.Which.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        ex.Which.Message.Should().NotContain(secretPat);
    }

    [Fact]
    public async Task GitHub_WhenRateLimited_ClassifiesAsRateLimited()
    {
        var handler = new StubHttpMessageHandler(_ =>
        {
            var resp = new HttpResponseMessage(HttpStatusCode.Forbidden)
            {
                Content = new StringContent("""{"message":"API rate limit exceeded"}""", Encoding.UTF8, "application/json")
            };
            resp.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
            return resp;
        });

        using var httpClient = new HttpClient(handler);
        using var client = new ExternalIssueClient(httpClient);

        var result = await client.TryFetchGitHubIssuesAsync("ghp_valid_but_throttled");
        result.Success.Should().BeFalse();
        result.ErrorKind.Should().Be(ExternalIssueErrorKind.RateLimited);
        result.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task GitHub_WhenOffline_ReturnsOfflineError()
    {
        var handler = new StubHttpMessageHandler(_ => throw new HttpRequestException("No such host is known."));

        using var httpClient = new HttpClient(handler);
        using var client = new ExternalIssueClient(httpClient);

        var result = await client.TryFetchGitHubIssuesAsync("ghp_test");
        result.Success.Should().BeFalse();
        result.ErrorKind.Should().Be(ExternalIssueErrorKind.Offline);
    }

    [Fact]
    public async Task Linear_FetchAssignedIssues_SendsGraphQlPostAndMapsItems()
    {
        HttpRequestMessage? capturedRequest = null;
        string? capturedBody = null;

        const string sampleLinearJson = """
            {
              "data": {
                "viewer": {
                  "assignedIssues": {
                    "nodes": [
                      {
                        "id": "lin-uuid-1",
                        "identifier": "ENG-304",
                        "title": "Ship HabitGrid v6.0.0.3 webhook server",
                        "url": "https://linear.app/habitgrid/issue/ENG-304/ship-webhook-server",
                        "team": { "key": "ENG", "name": "Engineering" },
                        "labels": {
                          "nodes": [
                            { "name": "Platform" },
                            { "name": "P0" }
                          ]
                        }
                      }
                    ]
                  }
                }
              }
            }
            """;

        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedRequest = req;
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sampleLinearJson, Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler);
        using var client = new ExternalIssueClient(httpClient);

        var items = await client.FetchLinearIssuesAsync("lin_api_test_key_999");

        capturedRequest.Should().NotBeNull();
        capturedRequest!.Method.Should().Be(HttpMethod.Post);
        capturedRequest.RequestUri!.ToString().Should().Be(ExternalIssueClient.LinearGraphQlUrl);
        capturedRequest.Headers.TryGetValues("Authorization", out var authValues).Should().BeTrue();
        authValues!.Single().Should().Be("lin_api_test_key_999");
        capturedBody.Should().Contain("assignedIssues");
        capturedBody.Should().Contain("viewer");

        items.Should().ContainSingle();
        items[0].Should().BeEquivalentTo(new ExternalIssueItem(
            Id: "lin-uuid-1",
            Provider: ExternalTaskProvider.Linear,
            Key: "ENG-304",
            Title: "Ship HabitGrid v6.0.0.3 webhook server",
            Url: "https://linear.app/habitgrid/issue/ENG-304/ship-webhook-server",
            RepoOrTeam: "Engineering",
            Labels: ["Platform", "P0"]));
    }

    [Fact]
    public async Task Linear_WhenGraphQlReturnsAuthError_ClassifiesAsInvalidToken()
    {
        const string errorJson = """
            {
              "errors": [
                {
                  "message": "Authentication required",
                  "extensions": { "code": "AUTHENTICATION_ERROR" }
                }
              ]
            }
            """;

        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(errorJson, Encoding.UTF8, "application/json")
        });

        using var httpClient = new HttpClient(handler);
        using var client = new ExternalIssueClient(httpClient);

        var result = await client.TryFetchLinearIssuesAsync("lin_api_bad");
        result.Success.Should().BeFalse();
        result.ErrorKind.Should().Be(ExternalIssueErrorKind.InvalidToken);
    }

    [Fact]
    public async Task LocalWebhookServer_HealthEndpoint_ReturnsOkWithoutAuthOrUserData()
    {
        var token = WebhookSnippetGenerator.GenerateToken();
        var bridge = new FakeWebhookBridge();
        await using var server = new LocalWebhookServer(bridge, token, port: 0);
        server.Start();
        server.ActualPort.Should().BeGreaterThan(0);

        using var http = new HttpClient();
        using var response = await http.GetAsync($"http://127.0.0.1:{server.ActualPort}/health");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        doc.RootElement.GetProperty("ok").GetBoolean().Should().BeTrue();
        doc.RootElement.GetProperty("app").GetString().Should().Be("HabitGrid");
        doc.RootElement.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(["ok", "app"]);
    }

    [Fact]
    public async Task LocalWebhookServer_ProtectedRoutes_RejectMissingOrInvalidTokenWith401()
    {
        var token = WebhookSnippetGenerator.GenerateToken();
        var bridge = new FakeWebhookBridge();
        await using var server = new LocalWebhookServer(bridge, token, port: 0);
        server.Start();

        using var http = new HttpClient();

        // Missing token on /habits
        using var unauthHabits = await http.GetAsync($"http://127.0.0.1:{server.ActualPort}/habits");
        unauthHabits.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Wrong Bearer token on POST /checkin/{id}
        using var req = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{server.ActualPort}/checkin/{bridge.PinnedHabitId:D}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "wrong-token");
        using var badBearer = await http.SendAsync(req);
        badBearer.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Wrong query token
        using var badQuery = await http.PostAsync($"http://127.0.0.1:{server.ActualPort}/checkin/{bridge.PinnedHabitId:D}?token=wrong", content: null);
        badQuery.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        bridge.CheckInCalls.Should().Be(0);
    }

    [Fact]
    public async Task LocalWebhookServer_HabitsAndCheckIn_WorkWithBearerAndQueryTokens()
    {
        var token = WebhookSnippetGenerator.GenerateToken();
        var bridge = new FakeWebhookBridge { IsProUnlocked = true };
        await using var server = new LocalWebhookServer(bridge, token, port: 0);
        server.Start();

        using var http = new HttpClient();

        // 1. GET /habits with Bearer token
        using var habitsReq = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{server.ActualPort}/habits");
        habitsReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var habitsResp = await http.SendAsync(habitsReq);
        habitsResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var habitsDoc = JsonDocument.Parse(await habitsResp.Content.ReadAsStringAsync());
        habitsDoc.RootElement.GetArrayLength().Should().Be(2);
        habitsDoc.RootElement[0].GetProperty("name").GetString().Should().Be("Deep Work");
        habitsDoc.RootElement[0].GetProperty("doneToday").GetBoolean().Should().BeFalse();

        // 2. POST /checkin/{habitId} with Bearer token
        using var checkInReq = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{server.ActualPort}/checkin/{bridge.PinnedHabitId:D}");
        checkInReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var checkInResp = await http.SendAsync(checkInReq);
        checkInResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var checkInDoc = JsonDocument.Parse(await checkInResp.Content.ReadAsStringAsync());
        checkInDoc.RootElement.GetProperty("ok").GetBoolean().Should().BeTrue();
        checkInDoc.RootElement.GetProperty("habitId").GetString().Should().Be(bridge.PinnedHabitId.ToString("D"));
        checkInDoc.RootElement.GetProperty("name").GetString().Should().Be("Deep Work");
        checkInDoc.RootElement.GetProperty("doneToday").GetBoolean().Should().BeTrue();

        // 3. POST /checkin?name=...&token=... (Stream Deck style)
        using var streamDeckResp = await http.PostAsync(
            $"http://127.0.0.1:{server.ActualPort}/checkin?name=Read%2020%20Pages&token={Uri.EscapeDataString(token)}",
            content: null);
        streamDeckResp.StatusCode.Should().Be(HttpStatusCode.OK);
        bridge.LastToken.Should().Be(token);
        bridge.LastHabitTarget.Should().Be("Read 20 Pages");
    }

    [Fact]
    public async Task LocalWebhookServer_FreeTierExceededAndNotFound_Return403And404()
    {
        var token = WebhookSnippetGenerator.GenerateToken();
        var bridge = new FakeWebhookBridge { IsProUnlocked = false };
        await using var server = new LocalWebhookServer(bridge, token, port: 0);
        server.Start();

        using var http = new HttpClient();

        // Pinned habit succeeds on Free tier
        using var pinnedResp = await http.PostAsync(
            $"http://127.0.0.1:{server.ActualPort}/checkin/{bridge.PinnedHabitId:D}?token={token}",
            content: null);
        pinnedResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // Second habit exceeds Free limit -> 403 Forbidden
        using var secondResp = await http.PostAsync(
            $"http://127.0.0.1:{server.ActualPort}/checkin/{bridge.SecondHabitId:D}?token={token}",
            content: null);
        secondResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Unknown habit -> 404 Not Found
        using var missingResp = await http.PostAsync(
            $"http://127.0.0.1:{server.ActualPort}/checkin/non-existent?token={token}",
            content: null);
        missingResp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task LocalWebhookServer_UpdateToken_RotatesAcceptedTokenLive()
    {
        var initialToken = WebhookSnippetGenerator.GenerateToken();
        var rotatedToken = WebhookSnippetGenerator.GenerateToken();
        var bridge = new FakeWebhookBridge();
        await using var server = new LocalWebhookServer(bridge, initialToken, port: 0);
        server.Start();

        server.UpdateToken(rotatedToken);

        using var http = new HttpClient();
        using var oldResp = await http.GetAsync($"http://127.0.0.1:{server.ActualPort}/habits?token={initialToken}");
        oldResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var newResp = await http.GetAsync($"http://127.0.0.1:{server.ActualPort}/habits?token={rotatedToken}");
        newResp.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public void WebhookSnippetGenerator_Generates32CharHexTokenAndValidSnippets()
    {
        var t1 = WebhookSnippetGenerator.GenerateToken();
        var t2 = WebhookSnippetGenerator.GenerateToken();

        t1.Should().HaveLength(32);
        Regex.IsMatch(t1, "^[0-9a-f]{32}$").Should().BeTrue();
        t1.Should().NotBe(t2);

        var habitId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var curl = WebhookSnippetGenerator.BuildCurlSnippet(47890, t1, habitId);
        curl.Should().Contain("curl -X POST");
        curl.Should().Contain($"http://127.0.0.1:47890/checkin/{habitId:D}");
        curl.Should().Contain($"Authorization: Bearer {t1}");

        var streamDeckUrl = WebhookSnippetGenerator.BuildStreamDeckUrl(47890, t1, habitName: "Deep Work");
        streamDeckUrl.Should().Be($"http://127.0.0.1:47890/checkin?name=Deep%20Work&token={t1}");
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = (req, _) => Task.FromResult(responder(req));
        }

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return _responder(request, cancellationToken);
        }
    }

    private sealed class FakeWebhookBridge : IWebhookHabitBridge
    {
        public Guid PinnedHabitId { get; } = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        public Guid SecondHabitId { get; } = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        public bool IsProUnlocked { get; set; }
        public int CheckInCalls { get; private set; }
        public string? LastHabitTarget { get; private set; }
        public string? LastToken { get; private set; }

        private bool _firstDone;
        private bool _secondDone;

        public Task<IReadOnlyList<WebhookHabitSummary>> GetActiveHabitsAsync(CancellationToken ct = default)
        {
            IReadOnlyList<WebhookHabitSummary> list =
            [
                new WebhookHabitSummary(PinnedHabitId.ToString("D"), "Deep Work", _firstDone),
                new WebhookHabitSummary(SecondHabitId.ToString("D"), "Read 20 Pages", _secondDone)
            ];
            return Task.FromResult(list);
        }

        public Task<WebhookCheckInResult> CheckInAsync(string habitIdOrName, string token, CancellationToken ct = default)
        {
            CheckInCalls++;
            LastHabitTarget = habitIdOrName;
            LastToken = token;

            if (string.Equals(habitIdOrName, PinnedHabitId.ToString("D"), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(habitIdOrName, "Deep Work", StringComparison.OrdinalIgnoreCase))
            {
                _firstDone = true;
                return Task.FromResult(WebhookCheckInResult.Ok(PinnedHabitId.ToString("D"), "Deep Work", true));
            }

            if (string.Equals(habitIdOrName, SecondHabitId.ToString("D"), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(habitIdOrName, "Read 20 Pages", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsProUnlocked)
                {
                    return Task.FromResult(WebhookCheckInResult.FreeLimitExceeded());
                }

                _secondDone = true;
                return Task.FromResult(WebhookCheckInResult.Ok(SecondHabitId.ToString("D"), "Read 20 Pages", true));
            }

            return Task.FromResult(WebhookCheckInResult.NotFound());
        }
    }
}
