using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Win11UpdateChecker.Models;

namespace Win11UpdateChecker.Services;

public sealed record GitHubAuthTestResult(
    bool Success,
    string? AuthenticatedUser,
    int RateLimitRemaining,
    int RateLimitLimit,
    DateTime? RateLimitResetLocal,
    bool? CookieSessionValid,
    string SummaryText);

/// <summary>
/// Handles GitHub Personal Access Tokens (PAT/API keys), browser session cookies (including Netscape cookies.txt),
/// Windows DPAPI local encryption (zero external dependencies), safe host-scoped HTTP authentication,
/// manual redirect following (so tokens/cookies never leak to S3/CDN), GitHub CLI (gh) token import,
/// and live connection/rate-limit verification.
/// </summary>
public static class GitHubAuthHelper
{
    private const string DpapiPrefix = "dpapi:";
    private const int CryptProtectUiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DataBlob pDataIn,
        string? szDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn,
        IntPtr ppszDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    /// <summary>
    /// Encrypts a sensitive string with Windows DPAPI (CurrentUser scope) for safe local storage in settings.json.
    /// </summary>
    public static string Protect(string? plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText))
            return string.Empty;

        var trimmed = plainText.Trim();
        if (trimmed.StartsWith(DpapiPrefix, StringComparison.Ordinal))
            return trimmed;

        var rawBytes = Encoding.UTF8.GetBytes(trimmed);
        var inBlob = new DataBlob();
        var outBlob = new DataBlob();
        try
        {
            inBlob.cbData = rawBytes.Length;
            inBlob.pbData = Marshal.AllocHGlobal(rawBytes.Length);
            Marshal.Copy(rawBytes, 0, inBlob.pbData, rawBytes.Length);

            if (!CryptProtectData(ref inBlob, "Win11UpdateChecker-GitHub", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outBlob))
                return trimmed;

            var protectedBytes = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, protectedBytes, 0, outBlob.cbData);
            return DpapiPrefix + Convert.ToBase64String(protectedBytes);
        }
        catch
        {
            return trimmed;
        }
        finally
        {
            if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
        }
    }

    /// <summary>
    /// Decrypts a DPAPI-protected string (or passes through legacy plaintext values seamlessly).
    /// </summary>
    public static string Unprotect(string? storedValue)
    {
        if (string.IsNullOrWhiteSpace(storedValue))
            return string.Empty;

        var trimmed = storedValue.Trim();
        if (!trimmed.StartsWith(DpapiPrefix, StringComparison.Ordinal))
            return trimmed;

        var inBlob = new DataBlob();
        var outBlob = new DataBlob();
        try
        {
            var protectedBytes = Convert.FromBase64String(trimmed[DpapiPrefix.Length..]);
            inBlob.cbData = protectedBytes.Length;
            inBlob.pbData = Marshal.AllocHGlobal(protectedBytes.Length);
            Marshal.Copy(protectedBytes, 0, inBlob.pbData, protectedBytes.Length);

            if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outBlob))
                return string.Empty;

            var plainBytes = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, plainBytes, 0, outBlob.cbData);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch
        {
            return string.Empty;
        }
        finally
        {
            if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
        }
    }

    public static bool HasToken(AppSettings? settings) =>
        settings is not null && !string.IsNullOrWhiteSpace(settings.GitHubPersonalAccessToken);

    public static bool HasCookies(AppSettings? settings) =>
        settings is not null && !string.IsNullOrWhiteSpace(NormalizeGitHubCookies(settings.GitHubSessionCookies));

    public static bool HasAnyAuth(AppSettings? settings) => HasToken(settings) || HasCookies(settings);

    public static bool IsGitHubApiHost(Uri uri) =>
        uri.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase) ||
        uri.Host.Equals("uploads.github.com", StringComparison.OrdinalIgnoreCase);

    public static bool IsGitHubWebHost(Uri uri) =>
        uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
        uri.Host.Equals("www.github.com", StringComparison.OrdinalIgnoreCase);

    public static bool IsGitHubOriginHost(Uri uri) => IsGitHubApiHost(uri) || IsGitHubWebHost(uri);

    /// <summary>
    /// Accepts either a raw browser Cookie header ("user_session=...; logged_in=yes")
    /// OR a pasted/imported Netscape cookies.txt file and extracts a clean Cookie header string for github.com.
    /// </summary>
    public static string NormalizeGitHubCookies(string? rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
            return string.Empty;

        var text = rawInput.Trim();
        if (text.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase))
            text = text["Cookie:".Length..].Trim();

        // Detect Netscape cookies.txt format (tab-separated lines with domain in col 0, name in col 5, value in col 6)
        if (text.Contains('\t') || text.StartsWith("# Netscape", StringComparison.OrdinalIgnoreCase) || text.Contains('\n'))
        {
            var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
            var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            bool foundNetscapeLine = false;

            foreach (var rawLine in lines)
            {
                var line = rawLine.Trim();
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (line.StartsWith('#') && !line.StartsWith("#HttpOnly_", StringComparison.OrdinalIgnoreCase)) continue;

                var normalizedLine = line.StartsWith("#HttpOnly_", StringComparison.OrdinalIgnoreCase)
                    ? line["#HttpOnly_".Length..]
                    : line;

                var parts = normalizedLine.Split('\t');
                if (parts.Length >= 7)
                {
                    foundNetscapeLine = true;
                    var domain = parts[0].Trim().TrimStart('.');
                    var name = parts[5].Trim();
                    var value = parts[6].Trim();
                    if ((domain.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
                         domain.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase)) &&
                        !string.IsNullOrWhiteSpace(name))
                    {
                        pairs[name] = value;
                    }
                }
            }

            if (foundNetscapeLine)
            {
                return string.Join("; ", pairs.Select(kv => $"{kv.Key}={kv.Value}"));
            }
        }

        // Otherwise treat as inline "name=value; name2=value2" cookie header string
        var inlinePairs = new List<string>();
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Trim();
            var eq = p.IndexOf('=');
            if (eq > 0)
            {
                var name = p[..eq].Trim();
                var val = p[(eq + 1)..].Trim();
                if (!string.IsNullOrWhiteSpace(name))
                    inlinePairs.Add($"{name}={val}");
            }
        }

        return string.Join("; ", inlinePairs);
    }

    public static int CountParsedCookies(string? rawInput)
    {
        var normalized = NormalizeGitHubCookies(rawInput);
        if (string.IsNullOrWhiteSpace(normalized)) return 0;
        return normalized.Split(';', StringSplitOptions.RemoveEmptyEntries).Length;
    }

    /// <summary>
    /// Attaches GitHub auth headers strictly to github.com / api.github.com hosts.
    /// Never sends tokens or cookies to third-party or S3 CDN hosts (objects.githubusercontent.com).
    /// </summary>
    public static void ApplyGitHubHeaders(HttpRequestMessage request, Uri targetUri, AppSettings? settings)
    {
        if (settings is null || !IsGitHubOriginHost(targetUri))
            return;

        var token = settings.GitHubPersonalAccessToken?.Trim();
        if (!string.IsNullOrWhiteSpace(token))
        {
            // Standard GitHub PATs / OAuth tokens use Bearer; allow Basic auth if user explicitly entered username + custom non-gh secret
            bool looksLikeGitHubToken =
                token.StartsWith("ghp_", StringComparison.Ordinal) ||
                token.StartsWith("github_pat_", StringComparison.Ordinal) ||
                token.StartsWith("gho_", StringComparison.Ordinal) ||
                token.StartsWith("ghu_", StringComparison.Ordinal) ||
                token.StartsWith("ghs_", StringComparison.Ordinal);

            if (looksLikeGitHubToken || string.IsNullOrWhiteSpace(settings.GitHubUsername))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
            else
            {
                var basicBytes = Encoding.UTF8.GetBytes($"{settings.GitHubUsername.Trim()}:{token}");
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(basicBytes));
            }
        }

        // Send browser session cookies strictly to github.com web endpoints
        if (IsGitHubWebHost(targetUri))
        {
            var cookies = NormalizeGitHubCookies(settings.GitHubSessionCookies);
            if (!string.IsNullOrWhiteSpace(cookies))
            {
                request.Headers.TryAddWithoutValidation("Cookie", cookies);
            }
        }
    }

    /// <summary>
    /// Sends a GET request following up to 8 redirects manually so GitHub Authorization/Cookie headers
    /// are attached ONLY on github.com / api.github.com hops and stripped on redirects to S3 / CDN hosts.
    /// </summary>
    public static async Task<HttpResponseMessage> SendWithSafeGitHubAuthAsync(
        HttpClient noRedirectClient,
        string url,
        AppSettings? settings,
        string? acceptHeader = null,
        CancellationToken ct = default)
    {
        var currentUri = new Uri(url);

        for (int hop = 0; hop < 8; hop++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, currentUri);
            if (!string.IsNullOrWhiteSpace(acceptHeader) && IsGitHubApiHost(currentUri))
            {
                req.Headers.Accept.Clear();
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(acceptHeader));
            }

            ApplyGitHubHeaders(req, currentUri, settings);

            var resp = await noRedirectClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

            if (resp.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect
                && resp.Headers.Location is not null)
            {
                var nextUri = resp.Headers.Location.IsAbsoluteUri
                    ? resp.Headers.Location
                    : new Uri(currentUri, resp.Headers.Location);
                resp.Dispose();
                currentUri = nextUri;
                continue;
            }

            return resp;
        }

        throw new HttpRequestException($"Too many redirects while downloading '{url}'.");
    }

    /// <summary>
    /// Attempts to import the user's active GitHub token &amp; username from an already-authenticated GitHub CLI (`gh`).
    /// Never logs the token value.
    /// </summary>
    public static async Task<(bool Success, string? Token, string? Username, string Message)> TryImportFromGitHubCliAsync(CancellationToken ct = default)
    {
        try
        {
            var tokenRes = await ProcessRunner.RunAsync("gh", "auth token", timeoutMs: 10_000, cancellationToken: ct);
            if (tokenRes.ExitCode != 0 || string.IsNullOrWhiteSpace(tokenRes.StandardOutput))
            {
                return (false, null, null, "GitHub CLI (gh) is not installed or not signed in. Install GitHub CLI or paste a Personal Access Token directly.");
            }

            var token = tokenRes.StandardOutput.Trim().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
            if (string.IsNullOrWhiteSpace(token))
                return (false, null, null, "GitHub CLI returned an empty token.");

            string? username = null;
            var userRes = await ProcessRunner.RunAsync("gh", "api user --jq .login", timeoutMs: 10_000, cancellationToken: ct);
            if (userRes.ExitCode == 0 && !string.IsNullOrWhiteSpace(userRes.StandardOutput))
                username = userRes.StandardOutput.Trim().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();

            var msg = !string.IsNullOrWhiteSpace(username)
                ? $"Imported GitHub CLI token for @{username}."
                : "Imported active token from GitHub CLI (gh).";
            return (true, token, username, msg);
        }
        catch
        {
            return (false, null, null, "GitHub CLI (gh) was not found on PATH.");
        }
    }

    /// <summary>
    /// Tests the configured GitHub Personal Access Token, live API rate limit, and optional browser session cookies.
    /// </summary>
    public static async Task<GitHubAuthTestResult> TestConnectionAsync(AppSettings settings, CancellationToken ct = default)
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Win11UpdateChecker", "1.0"));

        string? userLogin = null;
        int remaining = 0;
        int limit = 60;
        DateTime? resetLocal = null;
        bool? cookieValid = null;
        bool tokenValid = false;
        string? tokenError = null;

        // 1. Check PAT / API Key against /user
        if (HasToken(settings))
        {
            using var userReq = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/user");
            userReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            ApplyGitHubHeaders(userReq, userReq.RequestUri!, settings);

            using var userResp = await client.SendAsync(userReq, ct);
            if (userResp.IsSuccessStatusCode)
            {
                tokenValid = true;
                var json = await userResp.Content.ReadAsStringAsync(ct);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("login", out var loginProp))
                    userLogin = loginProp.GetString();
            }
            else
            {
                tokenError = $"Token rejected (HTTP {(int)userResp.StatusCode} {userResp.ReasonPhrase})";
            }
        }

        // 2. Check /rate_limit (works for both authenticated and anonymous)
        using (var rateReq = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/rate_limit"))
        {
            rateReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            if (HasToken(settings) && tokenValid)
                ApplyGitHubHeaders(rateReq, rateReq.RequestUri!, settings);

            using var rateResp = await client.SendAsync(rateReq, ct);
            if (rateResp.IsSuccessStatusCode)
            {
                var json = await rateResp.Content.ReadAsStringAsync(ct);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("resources", out var resources) &&
                    resources.TryGetProperty("core", out var core))
                {
                    if (core.TryGetProperty("remaining", out var rem)) remaining = rem.GetInt32();
                    if (core.TryGetProperty("limit", out var lim)) limit = lim.GetInt32();
                    if (core.TryGetProperty("reset", out var rst))
                        resetLocal = DateTimeOffset.FromUnixTimeSeconds(rst.GetInt64()).LocalDateTime;
                }
            }
        }

        // 3. Validate optional github.com session cookies (if provided)
        if (HasCookies(settings))
        {
            using var cookieReq = new HttpRequestMessage(HttpMethod.Get, "https://github.com/settings/profile");
            ApplyGitHubHeaders(cookieReq, cookieReq.RequestUri!, settings);
            using var cookieResp = await client.SendAsync(cookieReq, ct);
            cookieValid = cookieResp.StatusCode == HttpStatusCode.OK;
        }

        var parts = new List<string>();
        if (HasToken(settings))
        {
            parts.Add(tokenValid
                ? $"✅ Token OK (@{userLogin ?? "authenticated"})"
                : $"❌ {tokenError}");
        }
        else
        {
            parts.Add("Anonymous API (no token)");
        }

        var resetText = resetLocal.HasValue ? $", resets {resetLocal.Value:HH:mm}" : string.Empty;
        parts.Add($"API Quota: {remaining:N0}/{limit:N0}{resetText}");

        if (cookieValid.HasValue)
        {
            parts.Add(cookieValid.Value
                ? "✅ Session cookies active"
                : "⚠ Session cookies expired/invalid");
        }

        bool overallOk = (!HasToken(settings) || tokenValid) && (!cookieValid.HasValue || cookieValid.Value);
        return new GitHubAuthTestResult(
            overallOk,
            userLogin,
            remaining,
            limit,
            resetLocal,
            cookieValid,
            string.Join(" · ", parts));
    }

    public static string BuildLocalStatusSummary(AppSettings settings)
    {
        bool hasToken = HasToken(settings);
        int cookieCount = CountParsedCookies(settings.GitHubSessionCookies);

        if (!hasToken && cookieCount == 0)
            return "Not configured — using anonymous GitHub API (60 req/hr). Add a token or cookies for 5,000 req/hr & uninterrupted downloads.";

        var items = new List<string>();
        if (hasToken)
        {
            var acct = !string.IsNullOrWhiteSpace(settings.GitHubUsername)
                ? $"@{settings.GitHubUsername.Trim()}"
                : "Personal Access Token";
            items.Add($"🔑 {acct} configured (5,000 req/hr)");
        }
        if (cookieCount > 0)
            items.Add($"🍪 {cookieCount} GitHub cookie{(cookieCount == 1 ? "" : "s")} loaded");

        items.Add("Encrypted locally with Windows DPAPI");
        return string.Join(" · ", items);
    }
}
