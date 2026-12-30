using System.Globalization;
using System.Text.Json;
using FirebaseAdmin;
using FirebaseAdmin.Auth;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Options;

namespace AuthService.Services;

public sealed record FirebaseIdentity(
    string Uid,
    string Provider,
    string? FullName,
    string? Email,
    string? PhoneNumber,
    bool EmailVerified,
    bool PhoneVerified);

public sealed class FirebaseIdentityVerifier
{
    private const string AppName = "biensovn-auth";
    private readonly FirebaseAuthOptions _options;
    private readonly ILogger<FirebaseIdentityVerifier> _logger;
    private readonly Lazy<FirebaseAuth?> _auth;

    public FirebaseIdentityVerifier(IOptions<FirebaseAuthOptions> options, ILogger<FirebaseIdentityVerifier> logger)
    {
        _options = options.Value;
        _logger = logger;
        _auth = new Lazy<FirebaseAuth?>(CreateAuth, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public bool ClientConfigured =>
        _options.Enabled &&
        !string.IsNullOrWhiteSpace(_options.ProjectId) &&
        !string.IsNullOrWhiteSpace(_options.WebApiKey) &&
        !string.IsNullOrWhiteSpace(_options.WebAuthDomain) &&
        !string.IsNullOrWhiteSpace(_options.WebAppId);

    public bool ServerConfigured =>
        _options.Enabled &&
        !string.IsNullOrWhiteSpace(_options.ProjectId) &&
        (_options.UseEmulator || File.Exists(_options.CredentialPath));

    public bool Enabled => ClientConfigured && ServerConfigured;

    public object PublicConfiguration => new
    {
        enabled = Enabled,
        googleEnabled = Enabled && _options.GoogleEnabled,
        phoneEnabled = Enabled && _options.PhoneEnabled,
        useEmulator = _options.UseEmulator,
        emulatorUrl = _options.WebEmulatorUrl,
        webConfig = Enabled ? new
        {
            apiKey = _options.WebApiKey,
            authDomain = _options.WebAuthDomain,
            projectId = _options.ProjectId,
            appId = _options.WebAppId,
            messagingSenderId = _options.WebMessagingSenderId,
            storageBucket = _options.WebStorageBucket
        } : null
    };

    public async Task<FirebaseIdentity?> VerifyAsync(string idToken, CancellationToken cancellationToken)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(idToken)) return null;

        try
        {
            var auth = _auth.Value;
            if (auth is null) return null;

            var token = await auth.VerifyIdTokenAsync(idToken, cancellationToken);
            var email = NormalizeEmail(GetStringClaim(token, "email"));
            var phone = NormalizePhone(GetStringClaim(token, "phone_number"));
            var fullName = Clean(GetStringClaim(token, "name"));
            var emailVerified = GetBooleanClaim(token, "email_verified");
            var provider = DetectProvider(token, email, phone);

            return new FirebaseIdentity(
                token.Uid,
                provider,
                fullName,
                email,
                phone,
                emailVerified,
                !string.IsNullOrWhiteSpace(phone));
        }
        catch (FirebaseAuthException ex)
        {
            _logger.LogWarning(ex, "Firebase ID token validation failed");
            return null;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException)
        {
            _logger.LogError(ex, "Firebase Authentication is not configured correctly");
            return null;
        }
    }

    private FirebaseAuth? CreateAuth()
    {
        if (!ServerConfigured) return null;

        if (_options.UseEmulator)
        {
            var host = _options.EmulatorHost
                .Replace("http://", string.Empty, StringComparison.OrdinalIgnoreCase)
                .Replace("https://", string.Empty, StringComparison.OrdinalIgnoreCase)
                .TrimEnd('/');
            Environment.SetEnvironmentVariable("FIREBASE_AUTH_EMULATOR_HOST", host);
        }

        GoogleCredential credential = _options.UseEmulator
            ? GoogleCredential.FromAccessToken("owner")
            : GoogleCredential.FromFile(_options.CredentialPath);

        FirebaseApp? app = null;
        try
        {
            app = FirebaseApp.GetInstance(AppName);
        }
        catch (ArgumentException)
        {
            // The named app has not been created yet.
        }

        app ??= FirebaseApp.Create(new AppOptions
        {
            Credential = credential,
            ProjectId = _options.ProjectId
        }, AppName);

        return FirebaseAuth.GetAuth(app);
    }

    private static string DetectProvider(FirebaseToken token, string? email, string? phone)
    {
        if (!string.IsNullOrWhiteSpace(phone)) return "FirebasePhone";

        if (token.Claims.TryGetValue("firebase", out var firebaseValue))
        {
            var signInProvider = ExtractNestedString(firebaseValue, "sign_in_provider");
            if (!string.IsNullOrWhiteSpace(signInProvider))
            {
                return signInProvider switch
                {
                    "google.com" => "FirebaseGoogle",
                    "phone" => "FirebasePhone",
                    "password" => "FirebaseEmail",
                    _ => $"Firebase:{signInProvider}"
                };
            }
        }

        return !string.IsNullOrWhiteSpace(email) ? "FirebaseGoogle" : "Firebase";
    }

    private static string? ExtractNestedString(object? value, string key)
    {
        if (value is IReadOnlyDictionary<string, object> readOnly && readOnly.TryGetValue(key, out var nested))
            return Convert.ToString(nested, CultureInfo.InvariantCulture);
        if (value is IDictionary<string, object> dictionary && dictionary.TryGetValue(key, out var nestedValue))
            return Convert.ToString(nestedValue, CultureInfo.InvariantCulture);
        if (value is JsonElement element && element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var property))
            return property.GetString();
        return null;
    }

    private static string? GetStringClaim(FirebaseToken token, string key)
    {
        if (!token.Claims.TryGetValue(key, out var value) || value is null) return null;
        if (value is JsonElement element)
        {
            return element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString();
        }
        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static bool GetBooleanClaim(FirebaseToken token, string key)
    {
        if (!token.Claims.TryGetValue(key, out var value) || value is null) return false;
        if (value is bool boolean) return boolean;
        if (value is JsonElement element)
        {
            return element.ValueKind == JsonValueKind.True ||
                   (element.ValueKind == JsonValueKind.String && bool.TryParse(element.GetString(), out var parsed) && parsed);
        }
        return bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var result) && result;
    }

    private static string? NormalizeEmail(string? value)
    {
        var cleaned = Clean(value);
        return cleaned?.ToLowerInvariant();
    }

    private static string? NormalizePhone(string? value)
    {
        var cleaned = Clean(value);
        return cleaned is not null && cleaned.StartsWith('+') ? cleaned : null;
    }

    private static string? Clean(string? value)
    {
        var cleaned = value?.Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? null : cleaned;
    }
}
