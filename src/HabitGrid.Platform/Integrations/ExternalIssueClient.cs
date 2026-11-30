using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using HabitGrid.Core.Domain.Integrations;

namespace HabitGrid.Platform.Integrations;

/// <summary>Categorized failure modes for external issue synchronization.</summary>
public enum ExternalIssueErrorKind
{
    InvalidToken = 0,
    RateLimited = 1,
    Offline = 2,
    InvalidResponse = 3,
    HttpError = 4
}

/// <summary>Safe, non-leaky exception raised when GitHub or Linear issue retrieval fails.</summary>
public sealed class ExternalIssueException : Exception
{
    public ExternalIssueException(
        ExternalTaskProvider provider,
        ExternalIssueErrorKind errorKind,
        string message,
        HttpStatusCode? statusCode = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Provider = provider;
        ErrorKind = errorKind;
        StatusCode = statusCode;
    }

    public ExternalTaskProvider Provider { get; }
    public ExternalIssueErrorKind ErrorKind { get; }
    public HttpStatusCode? StatusCode { get; }
}

/// <summary>Non-throwing fetch outcome for UI and presentation consumers.</summary>
public sealed record ExternalIssueFetchResult(
    bool Success,
    IReadOnlyList<ExternalIssueItem> Items,
    ExternalIssueErrorKind? ErrorKind = null,
    string? ErrorMessage = null)
{
    public static ExternalIssueFetchResult Ok(IReadOnlyList<ExternalIssueItem> items) =>
        new(true, items);

    public static ExternalIssueFetchResult Fail(ExternalIssueErrorKind kind, string message) =>
        new(false, Array.Empty<ExternalIssueItem>(), kind, message);
}

/// <summary>
/// Clean-room HTTP client that pulls assigned open issues/PRs from GitHub REST API
/// and Linear GraphQL API into normalized <see cref="ExternalIssueItem"/> records.
/// Accepts an injectable <see cref="HttpClient"/> for deterministic offline tests.
/// </summary>
public sealed class ExternalIssueClient : IDisposable
{
    public const string GitHubAssignedIssuesUrl = "https://api.github.com/issues?filter=assigned&state=open&per_page=25";
    public const string LinearGraphQlUrl = "https://api.linear.app/graphql";
    public const string UserAgentValue = "HabitGrid-Studio/6.0";

    private const string LinearAssignedIssuesQuery =
        "query AssignedIssues { viewer { assignedIssues(first: 25, filter: { state: { type: { nin: [\"completed\", \"canceled\"] } } }) { nodes { id identifier title url team { key name } labels { nodes { name } } } } } }";

    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;

    public ExternalIssueClient(HttpClient? httpClient = null)
    {
        if (httpClient is null)
        {
            _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            _ownsHttpClient = true;
        }
        else
        {
            _httpClient = httpClient;
            _ownsHttpClient = false;
        }
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }

    /// <summary>Fetches assigned open issues and pull requests from GitHub REST API.</summary>
    public async Task<IReadOnlyList<ExternalIssueItem>> FetchGitHubIssuesAsync(
        string personalAccessToken,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(personalAccessToken);

        using var request = new HttpRequestMessage(HttpMethod.Get, GitHubAssignedIssuesUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", personalAccessToken.Trim());
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgentValue);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");

        using var response = await SendSafeAsync(request, ExternalTaskProvider.GitHub, ct).ConfigureAwait(false);
        var body = await ReadBodySafeAsync(response, ExternalTaskProvider.GitHub, ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw ClassifyHttpFailure(ExternalTaskProvider.GitHub, response, body);
        }

        return ParseGitHubIssues(body);
    }

    /// <summary>Fetches assigned non-completed issues from Linear GraphQL API.</summary>
    public async Task<IReadOnlyList<ExternalIssueItem>> FetchLinearIssuesAsync(
        string apiKey,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        var payload = JsonSerializer.Serialize(new { query = LinearAssignedIssuesQuery });
        using var request = new HttpRequestMessage(HttpMethod.Post, LinearGraphQlUrl);
        // Linear personal API keys use raw `Authorization: <apiKey>` without a Bearer scheme.
        request.Headers.TryAddWithoutValidation("Authorization", apiKey.Trim());
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgentValue);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var response = await SendSafeAsync(request, ExternalTaskProvider.Linear, ct).ConfigureAwait(false);
        var body = await ReadBodySafeAsync(response, ExternalTaskProvider.Linear, ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw ClassifyHttpFailure(ExternalTaskProvider.Linear, response, body);
        }

        return ParseLinearIssues(body);
    }

    /// <summary>Non-throwing wrapper around <see cref="FetchGitHubIssuesAsync"/>.</summary>
    public async Task<ExternalIssueFetchResult> TryFetchGitHubIssuesAsync(
        string? personalAccessToken,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(personalAccessToken))
        {
            return ExternalIssueFetchResult.Fail(ExternalIssueErrorKind.InvalidToken, "GitHub token is missing.");
        }

        try
        {
            var items = await FetchGitHubIssuesAsync(personalAccessToken, ct).ConfigureAwait(false);
            return ExternalIssueFetchResult.Ok(items);
        }
        catch (ExternalIssueException ex)
        {
            return ExternalIssueFetchResult.Fail(ex.ErrorKind, ex.Message);
        }
    }

    /// <summary>Non-throwing wrapper around <see cref="FetchLinearIssuesAsync"/>.</summary>
    public async Task<ExternalIssueFetchResult> TryFetchLinearIssuesAsync(
        string? apiKey,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return ExternalIssueFetchResult.Fail(ExternalIssueErrorKind.InvalidToken, "Linear API key is missing.");
        }

        try
        {
            var items = await FetchLinearIssuesAsync(apiKey, ct).ConfigureAwait(false);
            return ExternalIssueFetchResult.Ok(items);
        }
        catch (ExternalIssueException ex)
        {
            return ExternalIssueFetchResult.Fail(ex.ErrorKind, ex.Message);
        }
    }

    private async Task<HttpResponseMessage> SendSafeAsync(
        HttpRequestMessage request,
        ExternalTaskProvider provider,
        CancellationToken ct)
    {
        try
        {
            return await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            throw new ExternalIssueException(
                provider,
                ExternalIssueErrorKind.Offline,
                $"{provider} request timed out. Check your internet connection and try again.",
                innerException: ex);
        }
        catch (HttpRequestException ex)
        {
            throw new ExternalIssueException(
                provider,
                ExternalIssueErrorKind.Offline,
                $"{provider} is unreachable (offline or network error).",
                ex.StatusCode,
                ex);
        }
    }

    private static async Task<string> ReadBodySafeAsync(
        HttpResponseMessage response,
        ExternalTaskProvider provider,
        CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            throw new ExternalIssueException(
                provider,
                ExternalIssueErrorKind.Offline,
                $"Failed reading response from {provider}.",
                response.StatusCode,
                ex);
        }
    }

    private static ExternalIssueException ClassifyHttpFailure(
        ExternalTaskProvider provider,
        HttpResponseMessage response,
        string body)
    {
        var status = response.StatusCode;

        if (status == HttpStatusCode.Unauthorized)
        {
            return new ExternalIssueException(
                provider,
                ExternalIssueErrorKind.InvalidToken,
                $"{provider} rejected the access token (401 Unauthorized).",
                status);
        }

        if (status == HttpStatusCode.TooManyRequests || IsRateLimitedResponse(response, body))
        {
            return new ExternalIssueException(
                provider,
                ExternalIssueErrorKind.RateLimited,
                $"{provider} API rate limit exceeded. Please retry later.",
                status);
        }

        if (status == HttpStatusCode.Forbidden)
        {
            return new ExternalIssueException(
                provider,
                ExternalIssueErrorKind.InvalidToken,
                $"{provider} token lacks required permissions (403 Forbidden).",
                status);
        }

        return new ExternalIssueException(
            provider,
            ExternalIssueErrorKind.HttpError,
            $"{provider} API returned HTTP {(int)status} ({status}).",
            status);
    }

    private static bool IsRateLimitedResponse(HttpResponseMessage response, string body)
    {
        if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var remainingValues) &&
            remainingValues.Any(v => string.Equals(v.Trim(), "0", StringComparison.Ordinal)))
        {
            return true;
        }

        if (response.Headers.Contains("Retry-After"))
        {
            return true;
        }

        return !string.IsNullOrEmpty(body) &&
               (body.Contains("rate limit", StringComparison.OrdinalIgnoreCase) ||
                body.Contains("RATELIMITED", StringComparison.OrdinalIgnoreCase));
    }

    private static IReadOnlyList<ExternalIssueItem> ParseGitHubIssues(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new ExternalIssueException(
                ExternalTaskProvider.GitHub,
                ExternalIssueErrorKind.InvalidResponse,
                "GitHub returned invalid JSON.",
                innerException: ex);
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new ExternalIssueException(
                    ExternalTaskProvider.GitHub,
                    ExternalIssueErrorKind.InvalidResponse,
                    "GitHub response was not a JSON array of issues.");
            }

            var items = new List<ExternalIssueItem>();
            foreach (var elem in doc.RootElement.EnumerateArray())
            {
                if (elem.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var title = GetString(elem, "title");
                if (string.IsNullOrWhiteSpace(title))
                {
                    continue;
                }

                var id = GetScalarString(elem, "id")
                         ?? GetString(elem, "node_id")
                         ?? GetScalarString(elem, "number")
                         ?? title;

                var number = GetScalarString(elem, "number");
                var key = string.IsNullOrWhiteSpace(number) ? id : $"#{number}";
                var url = GetString(elem, "html_url");
                var repo = ExtractGitHubRepoName(elem);
                var labels = ExtractGitHubLabels(elem);

                items.Add(new ExternalIssueItem(
                    Id: id,
                    Provider: ExternalTaskProvider.GitHub,
                    Key: key,
                    Title: title.Trim(),
                    Url: url,
                    RepoOrTeam: repo,
                    Labels: labels));
            }

            return items;
        }
    }

    private static string? ExtractGitHubRepoName(JsonElement issueObj)
    {
        if (issueObj.TryGetProperty("repository", out var repoObj) && repoObj.ValueKind == JsonValueKind.Object)
        {
            var fullName = GetString(repoObj, "full_name") ?? GetString(repoObj, "name");
            if (!string.IsNullOrWhiteSpace(fullName))
            {
                return fullName.Trim();
            }
        }

        var repoUrl = GetString(issueObj, "repository_url");
        if (!string.IsNullOrWhiteSpace(repoUrl) &&
            Uri.TryCreate(repoUrl, UriKind.Absolute, out var uri))
        {
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length >= 2)
            {
                return $"{segments[^2]}/{segments[^1]}";
            }
        }

        return null;
    }

    private static IReadOnlyList<string> ExtractGitHubLabels(JsonElement issueObj)
    {
        if (!issueObj.TryGetProperty("labels", out var labelsProp) || labelsProp.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        var labels = new List<string>();
        foreach (var label in labelsProp.EnumerateArray())
        {
            var name = label.ValueKind switch
            {
                JsonValueKind.Object => GetString(label, "name"),
                JsonValueKind.String => label.GetString(),
                _ => null
            };

            if (!string.IsNullOrWhiteSpace(name))
            {
                labels.Add(name.Trim());
            }
        }

        return labels;
    }

    private static IReadOnlyList<ExternalIssueItem> ParseLinearIssues(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new ExternalIssueException(
                ExternalTaskProvider.Linear,
                ExternalIssueErrorKind.InvalidResponse,
                "Linear returned invalid JSON.",
                innerException: ex);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new ExternalIssueException(
                    ExternalTaskProvider.Linear,
                    ExternalIssueErrorKind.InvalidResponse,
                    "Linear response was not a JSON object.");
            }

            if (root.TryGetProperty("errors", out var errorsProp) &&
                errorsProp.ValueKind == JsonValueKind.Array &&
                errorsProp.GetArrayLength() > 0)
            {
                throw ClassifyLinearGraphQlError(errorsProp);
            }

            if (!root.TryGetProperty("data", out var dataProp) ||
                dataProp.ValueKind != JsonValueKind.Object ||
                !dataProp.TryGetProperty("viewer", out var viewerProp) ||
                viewerProp.ValueKind != JsonValueKind.Object ||
                !viewerProp.TryGetProperty("assignedIssues", out var assignedProp) ||
                assignedProp.ValueKind != JsonValueKind.Object ||
                !assignedProp.TryGetProperty("nodes", out var nodesProp) ||
                nodesProp.ValueKind != JsonValueKind.Array)
            {
                throw new ExternalIssueException(
                    ExternalTaskProvider.Linear,
                    ExternalIssueErrorKind.InvalidResponse,
                    "Linear response did not contain viewer.assignedIssues.nodes.");
            }

            var items = new List<ExternalIssueItem>();
            foreach (var elem in nodesProp.EnumerateArray())
            {
                if (elem.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var title = GetString(elem, "title");
                if (string.IsNullOrWhiteSpace(title))
                {
                    continue;
                }

                var identifier = GetString(elem, "identifier");
                var id = GetString(elem, "id") ?? identifier ?? title;
                var key = string.IsNullOrWhiteSpace(identifier) ? id : identifier.Trim();
                var url = GetString(elem, "url");

                string? team = null;
                if (elem.TryGetProperty("team", out var teamProp) && teamProp.ValueKind == JsonValueKind.Object)
                {
                    team = GetString(teamProp, "name") ?? GetString(teamProp, "key");
                }

                var labels = ExtractLinearLabels(elem);

                items.Add(new ExternalIssueItem(
                    Id: id,
                    Provider: ExternalTaskProvider.Linear,
                    Key: key,
                    Title: title.Trim(),
                    Url: url,
                    RepoOrTeam: team?.Trim(),
                    Labels: labels));
            }

            return items;
        }
    }

    private static ExternalIssueException ClassifyLinearGraphQlError(JsonElement errorsArray)
    {
        var firstMessage = string.Empty;
        var code = string.Empty;

        foreach (var err in errorsArray.EnumerateArray())
        {
            if (err.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            firstMessage = GetString(err, "message") ?? string.Empty;
            if (err.TryGetProperty("extensions", out var ext) && ext.ValueKind == JsonValueKind.Object)
            {
                code = GetString(ext, "code") ?? string.Empty;
            }
            break;
        }

        if (code.Contains("AUTH", StringComparison.OrdinalIgnoreCase) ||
            firstMessage.Contains("auth", StringComparison.OrdinalIgnoreCase) ||
            firstMessage.Contains("token", StringComparison.OrdinalIgnoreCase) ||
            firstMessage.Contains("invalid api key", StringComparison.OrdinalIgnoreCase))
        {
            return new ExternalIssueException(
                ExternalTaskProvider.Linear,
                ExternalIssueErrorKind.InvalidToken,
                "Linear rejected the API key.");
        }

        if (code.Contains("RATE", StringComparison.OrdinalIgnoreCase) ||
            firstMessage.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
        {
            return new ExternalIssueException(
                ExternalTaskProvider.Linear,
                ExternalIssueErrorKind.RateLimited,
                "Linear API rate limit exceeded. Please retry later.");
        }

        var safeMessage = string.IsNullOrWhiteSpace(firstMessage)
            ? "Linear GraphQL query returned an error."
            : $"Linear GraphQL error: {firstMessage}";

        return new ExternalIssueException(
            ExternalTaskProvider.Linear,
            ExternalIssueErrorKind.InvalidResponse,
            safeMessage);
    }

    private static IReadOnlyList<string> ExtractLinearLabels(JsonElement issueObj)
    {
        if (!issueObj.TryGetProperty("labels", out var labelsProp))
        {
            return Array.Empty<string>();
        }

        JsonElement arrayProp;
        if (labelsProp.ValueKind == JsonValueKind.Object &&
            labelsProp.TryGetProperty("nodes", out var nodesProp) &&
            nodesProp.ValueKind == JsonValueKind.Array)
        {
            arrayProp = nodesProp;
        }
        else if (labelsProp.ValueKind == JsonValueKind.Array)
        {
            arrayProp = labelsProp;
        }
        else
        {
            return Array.Empty<string>();
        }

        var labels = new List<string>();
        foreach (var label in arrayProp.EnumerateArray())
        {
            var name = label.ValueKind switch
            {
                JsonValueKind.Object => GetString(label, "name"),
                JsonValueKind.String => label.GetString(),
                _ => null
            };

            if (!string.IsNullOrWhiteSpace(name))
            {
                labels.Add(name.Trim());
            }
        }

        return labels;
    }

    private static string? GetString(JsonElement obj, string propertyName)
    {
        if (obj.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            return prop.GetString();
        }

        return null;
    }

    private static string? GetScalarString(JsonElement obj, string propertyName)
    {
        if (!obj.TryGetProperty(propertyName, out var prop))
        {
            return null;
        }

        return prop.ValueKind switch
        {
            JsonValueKind.String => prop.GetString(),
            JsonValueKind.Number => prop.GetRawText(),
            _ => null
        };
    }
}
