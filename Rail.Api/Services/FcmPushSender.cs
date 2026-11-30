using System.Net.Http.Headers;
using System.Text.Json;
using Google.Apis.Auth.OAuth2;

namespace Rail.Api.Services;

public sealed class FcmPushSender(IConfiguration configuration, IHttpClientFactory clients) : IDisposable
{
    private const string Topic = "rail-announcements-android";
    private readonly SemaphoreSlim credentialLock = new(1, 1);
    private GoogleCredential? credential;

    private string? ProjectId => configuration["PushNotifications:FirebaseProjectId"]?.Trim();
    private string? CredentialsPath => configuration["GOOGLE_APPLICATION_CREDENTIALS"];

    public bool Configured => !string.IsNullOrWhiteSpace(ProjectId) && File.Exists(CredentialsPath);

    public async Task<string> SendAsync(string title, string message, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var signal = timeout.Token;
        var google = await GetCredentialAsync(signal);
        var token = await google.UnderlyingCredential.GetAccessTokenForRequestAsync(cancellationToken: signal);
        using var client = clients.CreateClient(nameof(FcmPushSender));
        var project = Uri.EscapeDataString(ProjectId!);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://fcm.googleapis.com/v1/projects/{project}/messages:send");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new
        {
            message = new
            {
                topic = Topic,
                data = new { title, message },
                android = new { priority = "high" }
            }
        });
        // The provider may already have accepted a send when a connection drops. Do not replay it.
        using var response = await client.SendAsync(request, signal);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<SendResponse>(signal);
        return result?.Name ?? throw new JsonException("Firebase did not return a message ID.");
    }

    private async Task<GoogleCredential> GetCredentialAsync(CancellationToken cancellationToken)
    {
        await credentialLock.WaitAsync(cancellationToken);
        try
        {
            return credential ??= (await CredentialFactory.FromFileAsync(CredentialsPath!, "service_account", cancellationToken))
                .CreateScoped("https://www.googleapis.com/auth/firebase.messaging");
        }
        finally { credentialLock.Release(); }
    }

    public void Dispose() => credentialLock.Dispose();

    private sealed record SendResponse(string Name);
}
