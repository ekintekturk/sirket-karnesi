using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SirketKarnesi.Api;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// The real API against the test database and Redis. The test server has no network peer, so a test
/// names it with <see cref="PeerHeader"/>; that header exists in the test project only and is removed
/// before the application sees the request, ahead of the forwarded-header handling.
/// </summary>
public sealed class TestApi : IAsyncDisposable
{
    public const string PeerHeader = "X-Test-Peer";

    private readonly WebApplicationFactory<ApiHost> _factory;

    public TestApi(DatabaseFixture database, Action<IServiceCollection>? services = null)
    {
        _factory = new WebApplicationFactory<ApiHost>().WithWebHostBuilder(web =>
        {
            web.UseSetting("environment", "Production");
            foreach (var (key, value) in database.Settings())
            {
                web.UseSetting(key, value);
            }

            web.ConfigureTestServices(collection =>
            {
                collection.AddSingleton<IStartupFilter, PeerFilter>();
                services?.Invoke(collection);
            });
        });
        _factory.ClientOptions.BaseAddress = new Uri("https://localhost");
    }

    public IServiceProvider Services => _factory.Services;

    /// <summary>A browser-like client: keeps its cookies, sends the allowed origin, has its own address.</summary>
    public HttpClient Client(string peer = "192.0.2.1")
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("Origin", DatabaseFixture.Origin);
        client.DefaultRequestHeaders.Add(PeerHeader, peer);
        return client;
    }

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private sealed class PeerFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, follow) =>
            {
                if (context.Request.Headers.Remove(PeerHeader, out var peer))
                {
                    context.Connection.RemoteIpAddress = IPAddress.Parse(peer.ToString());
                }

                return follow(context);
            });
            next(app);
        };
    }
}

public static class AuthClient
{
    public static Task<HttpResponseMessage> SignInAsync(this HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/auth/sign-in", new { email, password }, TestContext.Current.CancellationToken);

    public static Task<HttpResponseMessage> RenewAsync(this HttpClient client) =>
        client.PostAsync("/api/auth/refresh", null, TestContext.Current.CancellationToken);

    public static async Task<string> AccessTokenAsync(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<AccessResponse>(TestContext.Current.CancellationToken))!.AccessToken;

    public static Task<HttpResponseMessage> GetSessionAsync(this HttpClient client, string token, string path = "/api/session")
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>The renewal credential the service set, as the browser keeps it.</summary>
    public static string? Credential(this HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.Select(c => c.Split(';')[0]).Where(c => c.StartsWith(AuthEndpoints.CredentialCookie + "=", StringComparison.Ordinal))
                .Select(c => c[(AuthEndpoints.CredentialCookie.Length + 1)..]).LastOrDefault()
            : null;
}
