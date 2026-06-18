using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CorganUMAPI;

public class AdobeOptions
{
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public string OrgId { get; set; } = "";
    public string ImsTokenUrl { get; set; } = "https://ims-na1.adobelogin.com/ims/token/v2";
    public string UmapiBaseUrl { get; set; } = "https://usermanagement.adobe.io/v2/usermanagement";
    public string Scopes { get; set; } = "openid,AdobeID,user_management_sdk";
}

// Create a user
public record CreateUserRequest(
    string Email,
    string FirstName,
    string LastName,
    string Country = "US",
    string Type = "enterpriseID");

// Adobe HTTP status + raw body for error handling
public class AdobeApiException : Exception
{
    public int StatusCode { get; }
    public string ResponseBody { get; }
    public AdobeApiException(int statusCode, string body)
        : base($"Adobe API error {statusCode}: {body}")
    {
        StatusCode = statusCode;
        ResponseBody = body;
    }
}

public class AdobeApi
{
    private readonly HttpClient _http;
    private readonly AdobeOptions _opt;
    private string? _token;
    private DateTimeOffset _tokenExpiresAt = DateTimeOffset.MinValue;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    public AdobeApi(HttpClient http, AdobeOptions opt)
    {
        _http = http;
        _opt = opt;
    }

    //Authenticate the user and get an access token from Adobe IMS
    public async Task<string> GetAccessTokenAsync()
    {
        if (_token is not null && DateTimeOffset.UtcNow < _tokenExpiresAt)
            return _token;
        await _tokenLock.WaitAsync();
        try
        {
            if (_token is not null && DateTimeOffset.UtcNow < _tokenExpiresAt)
                return _token;
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = _opt.ClientId,
                ["client_secret"] = _opt.ClientSecret,
                ["scope"] = _opt.Scopes
            });
            using var resp = await _http.PostAsync(_opt.ImsTokenUrl, form);
            var body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                throw new AdobeApiException((int)resp.StatusCode, body);
            var token = JsonSerializer.Deserialize<TokenResponse>(body)!;
            var seconds = token.ExpiresIn > 172800 ? token.ExpiresIn / 1000 : token.ExpiresIn;
            _token = token.AccessToken;
            _tokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(seconds - 300);
            return _token;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    // Every UMAPI request needs the access token in the Authorization header, plus the client ID in X-Api-Key.
    private async Task<HttpRequestMessage> BuildRequestAsync(HttpMethod method, string url, HttpContent? content = null)
    {
        var token = await GetAccessTokenAsync();
        var req = new HttpRequestMessage(method, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.Add("X-Api-Key", _opt.ClientId);        // required on every UMAPI call
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (content is not null) req.Content = content;
        return req;
    }

    // Get all users in the organization from Adobe HQ
    public async Task<JsonElement> GetUsersAsync(int page = 0)
    {
        var url = $"{_opt.UmapiBaseUrl}/users/{_opt.OrgId}/{page}";
        using var req = await BuildRequestAsync(HttpMethod.Get, url);
        using var resp = await _http.SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new AdobeApiException((int)resp.StatusCode, body);
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    public async Task<JsonElement?> GetUserAsync(string email)
    {
        var url = $"{_opt.UmapiBaseUrl}/organizations/{_opt.OrgId}/users/{Uri.EscapeDataString(email)}";
        using var req = await BuildRequestAsync(HttpMethod.Get, url);
        using var resp = await _http.SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();
        if (resp.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!resp.IsSuccessStatusCode)
            throw new AdobeApiException((int)resp.StatusCode, body);

        var json = JsonSerializer.Deserialize<JsonElement>(body);
        // Checks to see if the response contains an error message instead of a user object, which can happen if the email is not found
        if (json.TryGetProperty("result", out var result) &&
            result.GetString() is string r &&
            r.StartsWith("error", StringComparison.OrdinalIgnoreCase))
            return null;

        return json;
    }

    // Check if a user exists by email address
    public async Task<bool> UserExistsAsync(string email)
       => await GetUserAsync(email) is not null;

    // Create a user with the specified details. Type can be "adobeID", "federatedID", or "enterpriseID" (default).
    public async Task<JsonElement> CreateUserAsync(CreateUserRequest r, bool testOnly = false)
    {
        var createStep = r.Type.ToLowerInvariant() switch
        {
            "adobeid" => "addAdobeID",
            "federatedid" => "createFederatedID",
            _ => "createEnterpriseID"
        };

        var command = new[]
        {
            new Dictionary<string, object>
            {
                ["user"] = r.Email,
                ["do"] = new[]
                {
                    new Dictionary<string, object>
                    {
                        [createStep] = new
                        {
                            email = r.Email,
                            firstname = r.FirstName,
                            lastname = r.LastName,
                            country = r.Country
                        }
                    }
                }
            }
        };

        return await PostActionAsync(command, testOnly);
    }


    // Delete a user from the organization. If deleteAccount is true, the user's Adobe account will also be deleted, which is irreversible and will remove access to all Adobe services for that user. Use with caution!
    //Terminated users mostly 
    public async Task<JsonElement> DeleteUserAsync(
        string email, bool deleteAccount = false, bool testOnly = false)
    {
        var command = new[]
        {
            new Dictionary<string, object>
            {
                ["user"] = email,
                ["do"] = new[]
                {
                    new Dictionary<string, object>
                    {
                        ["removeFromOrg"] = new { deleteAccount }
                    }
                }
            }
        };
        return await PostActionAsync(command, testOnly);
    }

    private async Task<JsonElement> PostActionAsync(object command, bool testOnly)
    {
        var url = $"{_opt.UmapiBaseUrl}/action/{_opt.OrgId}";
        if (testOnly) url += "?testOnly=true";

        var json = JsonSerializer.Serialize(command);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        using var req = await BuildRequestAsync(HttpMethod.Post, url, content);
        using var resp = await _http.SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();

        if (!resp.IsSuccessStatusCode)
            throw new AdobeApiException((int)resp.StatusCode, body);

        var result = JsonSerializer.Deserialize<JsonElement>(body);

        if (result.TryGetProperty("errors", out var errors) &&
            errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
            throw new AdobeApiException((int)resp.StatusCode, body);

        return result;
    }

    private record TokenResponse
    {
        [JsonPropertyName("access_token")] public string AccessToken { get; init; } = "";
        [JsonPropertyName("expires_in")] public int ExpiresIn { get; init; }
    }

}