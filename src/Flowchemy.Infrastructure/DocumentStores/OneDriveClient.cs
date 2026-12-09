using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Flowchemy.Infrastructure.DocumentStores;

/// <summary>Tokens from the Microsoft identity platform.</summary>
/// <param name="AccessToken">The access token for Microsoft Graph.</param>
/// <param name="RefreshToken">The refresh token to keep, encrypted; it may change on every refresh.</param>
/// <param name="AllowsAdding">Whether the grant includes <c>Files.ReadWrite</c>.</param>
public sealed record OneDriveTokens(string AccessToken, string RefreshToken, bool AllowsAdding);

/// <summary>
/// Talks to the Microsoft identity platform and Microsoft Graph over plain HTTPS with .NET's HttpClient, no SDK (owner
/// decision Q20): the OAuth authorization code flow with PKCE, token refresh and Graph calls. Errors become
/// <see cref="DocumentStoreException"/>s with Flowchemy's own words; a provider's response text is never shown or logged.
/// </summary>
/// <param name="http">The client, from <see cref="HttpClientName"/>.</param>
/// <param name="options">The document store settings.</param>
public sealed class OneDriveClient(HttpClient http, IOptions<DocumentStoreOptions> options)
{
    /// <summary>The named HttpClient.</summary>
    public const string HttpClientName = "Flowchemy.OneDrive";

    /// <summary>The scope of a store that only reads.</summary>
    public const string ReadScope = "offline_access Files.Read";

    /// <summary>The scope of a store that adds files.</summary>
    public const string ReadWriteScope = "offline_access Files.ReadWrite";

    /// <summary>The largest JSON answer read from Microsoft, in bytes; a larger one is refused unread.</summary>
    public const int MaxJsonBytes = 4 * 1024 * 1024;

    private readonly OneDriveOptions _app = options.Value.OneDrive;

    /// <summary>Whether the owner configured the app.</summary>
    public bool IsConfigured => _app.IsConfigured;

    /// <summary>The sign-in address for one connection.</summary>
    /// <param name="state">The connection's one-time state.</param>
    /// <param name="codeChallenge">The PKCE challenge (SHA-256 of the verifier, base64url).</param>
    /// <param name="redirectUri">Where Microsoft sends the user back.</param>
    /// <param name="allowAdding">Whether to ask for <c>Files.ReadWrite</c> rather than <c>Files.Read</c>.</param>
    /// <returns>The address to send the browser to.</returns>
    public Uri AuthorizeUri(string state, string codeChallenge, string redirectUri, bool allowAdding)
    {
        var query = Query(
            ("client_id", _app.ClientId!),
            ("response_type", "code"),
            ("redirect_uri", redirectUri),
            ("response_mode", "query"),
            ("scope", allowAdding ? ReadWriteScope : ReadScope),
            ("state", state),
            ("code_challenge", codeChallenge),
            ("code_challenge_method", "S256"),
            ("prompt", "select_account"));
        return new Uri(_app.AuthorityHost, $"{Uri.EscapeDataString(_app.Tenant)}/oauth2/v2.0/authorize?{query}");
    }

    /// <summary>Redeems the code Microsoft sent back.</summary>
    /// <param name="code">The authorization code.</param>
    /// <param name="codeVerifier">The connection's PKCE verifier.</param>
    /// <param name="redirectUri">The redirect URI the sign-in used.</param>
    /// <param name="allowAdding">Whether the sign-in asked for adding files.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The tokens.</returns>
    public Task<OneDriveTokens> RedeemCodeAsync(string code, string codeVerifier, string redirectUri, bool allowAdding, CancellationToken cancellationToken) =>
        TokenAsync(
            [("grant_type", "authorization_code"), ("code", code), ("redirect_uri", redirectUri), ("code_verifier", codeVerifier), ("scope", allowAdding ? ReadWriteScope : ReadScope)],
            cancellationToken);

    /// <summary>Gets a new access token with a refresh token.</summary>
    /// <param name="refreshToken">The stored refresh token.</param>
    /// <param name="allowAdding">Whether the store asks for adding files.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The tokens; keep the new refresh token.</returns>
    public Task<OneDriveTokens> RefreshAsync(string refreshToken, bool allowAdding, CancellationToken cancellationToken) =>
        TokenAsync([("grant_type", "refresh_token"), ("refresh_token", refreshToken), ("scope", allowAdding ? ReadWriteScope : ReadScope)], cancellationToken);

    /// <summary>Calls Microsoft Graph.</summary>
    /// <param name="method">The method.</param>
    /// <param name="relativeUri">The address relative to Graph, such as <c>me/drive</c>.</param>
    /// <param name="accessToken">The access token.</param>
    /// <param name="content">The body, if any.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The response; the caller disposes it.</returns>
    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string relativeUri, string accessToken, HttpContent? content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri(_app.GraphBase, relativeUri)) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        try
        {
            return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            throw Unreachable();
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw Unreachable();
        }
    }

    /// <summary>The connected account's name, from its drive's owner.</summary>
    /// <param name="accessToken">The access token.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The display name, or <see langword="null"/> when Graph doesn't say.</returns>
    public async Task<string?> AccountNameAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, "me/drive?$select=owner", accessToken, null, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        // The name is only shown with the store: an answer Flowchemy can't read leaves it out.
        JsonDocument json;
        try
        {
            json = await ReadJsonAsync(response, cancellationToken).ConfigureAwait(false);
        }
        catch (DocumentStoreException)
        {
            return null;
        }

        using (json)
        {
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("owner", out var owner)
            && owner.TryGetProperty("user", out var user)
            && user.TryGetProperty("displayName", out var name)
            && name.ValueKind == JsonValueKind.String
                    ? name.GetString()
                    : null;
        }
    }

    /// <summary>
    /// Reads a JSON answer from Microsoft, at most <see cref="MaxJsonBytes"/>. An answer that is too large, breaks off
    /// or isn't JSON becomes a <see cref="DocumentStoreException"/>, never an unhandled error.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The parsed answer; the caller disposes it.</returns>
    /// <exception cref="DocumentStoreException">The answer can't be read.</exception>
    public static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (response.Content.Headers.ContentLength > MaxJsonBytes)
        {
            throw Unreadable();
        }

        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > MaxJsonBytes)
                {
                    throw Unreadable();
                }

                buffer.Write(chunk, 0, read);
            }

            return JsonDocument.Parse(buffer.GetBuffer().AsMemory(0, (int)buffer.Length));
        }
        catch (Exception exception) when (exception is JsonException or HttpRequestException or IOException)
        {
            throw Unreadable();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw Unreachable();
        }
    }

    /// <summary>The error for a provider that can't be reached.</summary>
    /// <returns>The exception to throw.</returns>
    public static DocumentStoreException Unreachable() => new(DocumentStoreError.Unavailable, "Flowchemy can't reach OneDrive right now.");

    private async Task<OneDriveTokens> TokenAsync(IEnumerable<(string Name, string Value)> fields, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            throw new DocumentStoreException(DocumentStoreError.Unavailable, "OneDrive isn't set up on this server. Ask the administrator.");
        }

        var form = new FormUrlEncodedContent([new("client_id", _app.ClientId!), new("client_secret", _app.ClientSecret!), .. fields.Select(field => new KeyValuePair<string, string>(field.Name, field.Value))]);
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsync(new Uri(_app.AuthorityHost, $"{Uri.EscapeDataString(_app.Tenant)}/oauth2/v2.0/token"), form, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            throw Unreachable();
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw Unreachable();
        }

        using (response)
        {
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
            {
                // invalid_grant and its kin: the grant was revoked, expired or never valid.
                throw new DocumentStoreException(DocumentStoreError.NotConnected, "OneDrive asks to connect this store again.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new DocumentStoreException(DocumentStoreError.Unavailable, $"OneDrive's sign-in service answered {(int)response.StatusCode}.");
            }

            using var json = await ReadJsonAsync(response, cancellationToken).ConfigureAwait(false);
            var root = json.RootElement;
            var access = Text(root, "access_token");
            var refresh = Text(root, "refresh_token");
            if (access is null || refresh is null)
            {
                throw new DocumentStoreException(DocumentStoreError.Unavailable, "OneDrive's sign-in service gave no usable token.");
            }

            var scope = Text(root, "scope") ?? string.Empty;
            return new OneDriveTokens(access, refresh, scope.Split(' ').Any(part => part.EndsWith("Files.ReadWrite", StringComparison.OrdinalIgnoreCase)));
        }
    }

    private static DocumentStoreException Unreadable() => new(DocumentStoreError.Unavailable, "OneDrive gave an answer Flowchemy can't read.");

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Query(params (string Name, string Value)[] pairs) =>
        string.Join('&', pairs.Select(pair => $"{Uri.EscapeDataString(pair.Name)}={Uri.EscapeDataString(pair.Value)}"));
}
