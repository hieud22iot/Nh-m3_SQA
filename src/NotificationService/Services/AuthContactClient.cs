using System.Text.Json;
using Microsoft.Extensions.Options;

namespace NotificationService.Services;

public sealed record UserContact(Guid UserId, string FullName, string? Email, string? PhoneNumber);

public sealed class AuthContactClient
{
    private readonly HttpClient _httpClient;
    private readonly AuthServiceOptions _options;

    public AuthContactClient(HttpClient httpClient, IOptions<AuthServiceOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _httpClient.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/') + "/");
    }

    public async Task<UserContact?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"internal/users/{userId}");
        request.Headers.Add("X-Internal-Key", _options.InternalKey);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        return JsonSerializer.Deserialize<UserContact>(await response.Content.ReadAsStringAsync(cancellationToken), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    }
}
