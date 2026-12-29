using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShoeDesigner.Business;
using Xunit;

namespace ShoeDesigner.Tests;

public class FakeGenerator : IImageGenerator
{
    public bool Fail;
    public string? Prompt;
    public int References;
    public Task<byte[]> GenerateAsync(string prompt, IReadOnlyList<ImageData> references, CancellationToken ct)
    {
        Prompt = prompt; References = references.Count;
        return Fail ? throw new ImageGenerationException("fake failure") : Task.FromResult(TestServer.Png);
    }
}

public sealed class TestServer : IAsyncDisposable
{
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    public readonly string Data = Path.Combine(Path.GetTempPath(), "shoe-" + Guid.NewGuid().ToString("N"));
    public readonly FakeGenerator Generator = new();
    private Microsoft.AspNetCore.Builder.WebApplication _app = null!;
    public HttpClient Client = null!;

    public static async Task<TestServer> StartAsync()
    {
        var s = new TestServer();
        s._app = await Program.BuildAsync([], b =>
        {
            b.WebHost.UseUrls("http://127.0.0.1:0");
            b.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            { ["DataPath"] = s.Data, ["Limits:SignupsPerHour"] = "100", ["Limits:GenerationsPerHour"] = "100" });
        }, services => services.AddSingleton<IImageGenerator>(s.Generator)); // registered last, so the fake wins
        await s._app.StartAsync();
        var address = s._app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        s.Client = new HttpClient { BaseAddress = new Uri(address) };
        return s;
    }

    public async Task<HttpClient> LoginAsync(string user = "admin", string password = "1")
    {
        var response = await Client.PostAsJsonAsync("/api/auth/login", new { username = user, password });
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        var client = new HttpClient { BaseAddress = Client.BaseAddress };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", json.GetProperty("token").GetString());
        return client;
    }

    public async Task<HttpClient> UserAsync(string name = "dana")
    {
        await Client.PostAsJsonAsync("/api/users", new { username = name, password = "secret1", role = "Admin" });
        return await LoginAsync(name, "secret1");
    }

    public static MultipartFormDataContent Form(string code, string name = "Name", string color = "cream", int year = 2026, byte[]? image = null) => new()
    {
        { new StringContent(code), "code" }, { new StringContent(name), "name" },
        { new StringContent("desc " + code), "description" }, { new StringContent(color), "color" },
        { new StringContent(year.ToString()), "releaseYear" }, { new ByteArrayContent(image ?? Png), "image", "a.png" }
    };

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
        Directory.Delete(Data, true);
    }
}
