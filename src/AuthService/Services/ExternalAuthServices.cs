using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace AuthService.Services;

public sealed record GoogleIdentity(string Subject, string Email, string FullName, bool EmailVerified);

public sealed class GoogleIdentityVerifier
{
    private readonly HttpClient _httpClient;
    private readonly GoogleAuthOptions _options;

    public GoogleIdentityVerifier(HttpClient httpClient, IOptions<GoogleAuthOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public bool Enabled => _options.Enabled && !string.IsNullOrWhiteSpace(_options.ClientId);
    public string ClientId => Enabled ? _options.ClientId : string.Empty;

    public async Task<GoogleIdentity?> VerifyAsync(string credential, CancellationToken cancellationToken)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(credential)) return null;
        using var response = await _httpClient.GetAsync($"https://oauth2.googleapis.com/tokeninfo?id_token={Uri.EscapeDataString(credential)}", cancellationToken);
        if (!response.IsSuccessStatusCode) return null;

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = doc.RootElement;
        var audience = root.TryGetProperty("aud", out var aud) ? aud.GetString() : null;
        var subject = root.TryGetProperty("sub", out var sub) ? sub.GetString() : null;
        var email = root.TryGetProperty("email", out var emailElement) ? emailElement.GetString() : null;
        var name = root.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
        var verifiedText = root.TryGetProperty("email_verified", out var verified) ? verified.ToString() : "false";
        var isVerified = string.Equals(verifiedText, "true", StringComparison.OrdinalIgnoreCase);

        if (!string.Equals(audience, _options.ClientId, StringComparison.Ordinal) || string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(email) || !isVerified)
            return null;

        return new GoogleIdentity(subject, email.Trim().ToLowerInvariant(), string.IsNullOrWhiteSpace(name) ? email : name.Trim(), true);
    }
}

public sealed class TwilioVerifyClient
{
    private readonly HttpClient _httpClient;
    private readonly PhoneOtpOptions _options;
    private readonly ILogger<TwilioVerifyClient> _logger;

    public TwilioVerifyClient(HttpClient httpClient, IOptions<PhoneOtpOptions> options, ILogger<TwilioVerifyClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public bool Enabled => _options.Enabled && string.Equals(_options.Mode, "Twilio", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(_options.TwilioAccountSid)
        && !string.IsNullOrWhiteSpace(_options.TwilioAuthToken)
        && !string.IsNullOrWhiteSpace(_options.TwilioVerifyServiceSid);

    public async Task<bool> SendAsync(string phoneNumber, CancellationToken cancellationToken)
    {
        if (!Enabled) return false;
        using var request = CreateRequest(HttpMethod.Post, $"https://verify.twilio.com/v2/Services/{_options.TwilioVerifyServiceSid}/Verifications");
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["To"] = phoneNumber, ["Channel"] = "sms" });
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode) return true;

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        _logger.LogWarning("Twilio Verify send failed. StatusCode={StatusCode}, Body={Body}", (int)response.StatusCode, Truncate(body, 1000));
        return false;
    }

    public async Task<bool> VerifyAsync(string phoneNumber, string code, CancellationToken cancellationToken)
    {
        if (!Enabled) return false;
        using var request = CreateRequest(HttpMethod.Post, $"https://verify.twilio.com/v2/Services/{_options.TwilioVerifyServiceSid}/VerificationCheck");
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["To"] = phoneNumber, ["Code"] = code });
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogWarning("Twilio Verify check failed. StatusCode={StatusCode}, Body={Body}", (int)response.StatusCode, Truncate(body, 1000));
            return false;
        }
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return doc.RootElement.TryGetProperty("status", out var status) && string.Equals(status.GetString(), "approved", StringComparison.OrdinalIgnoreCase);
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.TwilioAccountSid}:{_options.TwilioAuthToken}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        return request;
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
