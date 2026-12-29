using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ShoeDesigner.Business;
using ShoeDesigner.Data;
using Xunit;
using static ShoeDesigner.Tests.TestServer;

namespace ShoeDesigner.Tests;

public class Tests
{
    private static void Is(HttpStatusCode expected, HttpResponseMessage r) => Assert.Equal(expected, r.StatusCode);
    private static Task<JsonElement> Json(HttpClient c, string url) => c.GetFromJsonAsync<JsonElement>(url);
    private static object Request(string? decoration = null, int size = 38) => new
    { size, gender = "female", color = "cream", soleCode = "S-1", fabricCode = "F-1", laceCode = "L-1", decorationCode = decoration };

    private static async Task Seed(HttpClient admin)
    {
        foreach (var (category, code) in new[] { ("soles", "S-1"), ("fabrics", "F-1"), ("laces", "L-1"), ("decorations", "D-1") })
            Is(HttpStatusCode.Created, await admin.PostAsync($"/api/{category}", Form(code)));
    }

    [Fact]
    public async Task Auth_and_users()
    {
        await using var s = await StartAsync();
        var admin = await s.LoginAsync();
        var user = await s.UserAsync(); // asks for role Admin, must get User
        Is(HttpStatusCode.Unauthorized, await s.Client.PostAsJsonAsync("/api/auth/login", new { username = "admin", password = "x" }));
        Is(HttpStatusCode.Conflict, await s.Client.PostAsJsonAsync("/api/users", new { username = "DANA", password = "secret1" }));
        Is(HttpStatusCode.BadRequest, await s.Client.PostAsJsonAsync("/api/users", new { username = "a", password = "" }));
        Is(HttpStatusCode.Unauthorized, await s.Client.GetAsync("/api/users"));
        Is(HttpStatusCode.Forbidden, await user.GetAsync("/api/users"));

        var list = await Json(admin, "/api/users");
        Assert.DoesNotContain("passwordHash", list.ToString());
        string Id(string name) => list.EnumerateArray().Single(u => u.GetProperty("username").GetString() == name).GetProperty("id").GetString()!;
        Assert.Single(list.EnumerateArray(), u => u.GetProperty("role").GetString() == "Admin");

        var body = new { username = "other", password = "secret2" };
        Is(HttpStatusCode.Forbidden, await admin.PutAsJsonAsync($"/api/users/{Id("admin")}", body));
        Is(HttpStatusCode.Forbidden, await admin.DeleteAsync($"/api/users/{Id("admin")}"));
        Is(HttpStatusCode.NotFound, await admin.DeleteAsync($"/api/users/{Guid.NewGuid()}"));
        Is(HttpStatusCode.Forbidden, await user.DeleteAsync($"/api/users/{Id("dana")}"));
        Is(HttpStatusCode.OK, await admin.PutAsJsonAsync($"/api/users/{Id("dana")}", body));
        Is(HttpStatusCode.NoContent, await admin.DeleteAsync($"/api/users/{Id("dana")}"));
        Is(HttpStatusCode.Unauthorized, await user.GetAsync("/api/users"));
    }

    [Theory]
    [InlineData("soles")] [InlineData("fabrics")] [InlineData("laces")] [InlineData("decorations")]
    public async Task Catalog(string category)
    {
        await using var s = await StartAsync();
        var admin = await s.LoginAsync();
        var user = await s.UserAsync();
        var url = $"/api/{category}";
        Is(HttpStatusCode.Unauthorized, await s.Client.PostAsync(url, Form("A-1")));
        Is(HttpStatusCode.Forbidden, await user.PostAsync(url, Form("A-1")));
        Is(HttpStatusCode.BadRequest, await admin.PostAsync(url, Form("A-1", image: [1, 2, 3])));
        Is(HttpStatusCode.Created, await admin.PostAsync(url, Form("A-1", "Alpha", "red", 2025)));
        Is(HttpStatusCode.Created, await admin.PostAsync(url, Form("B-2", "Beta", "blue", 2026)));
        Is(HttpStatusCode.Conflict, await admin.PostAsync(url, Form("a-1")));

        Assert.Equal(2, (await Json(s.Client, url)).GetArrayLength());
        Assert.Equal(1, (await Json(s.Client, url + "/search?name=alp")).GetArrayLength());
        Assert.Equal(1, (await Json(s.Client, url + "/search?year=2026&q=BET")).GetArrayLength());
        Assert.Equal(0, (await Json(s.Client, url + "/search?year=2025&name=beta")).GetArrayLength());
        Is(HttpStatusCode.BadRequest, await s.Client.GetAsync(url + "/search?year=abc"));

        var item = await Json(s.Client, url + "/A-1");
        Assert.Equal("2025 Collection", item.GetProperty("collection").GetString());
        Is(HttpStatusCode.OK, await s.Client.GetAsync(item.GetProperty("image").GetString()));
        Is(HttpStatusCode.NotFound, await s.Client.GetAsync(url + "/none"));
        Is(HttpStatusCode.NotFound, await s.Client.GetAsync("/api/images/catalog/none.png"));

        Is(HttpStatusCode.OK, await admin.PutAsync(url + "/A-1", Form("A-1", "Gamma")));
        Is(HttpStatusCode.BadRequest, await admin.PutAsync(url + "/A-1", Form("Z-9")));
        Is(HttpStatusCode.Forbidden, await user.PutAsync(url + "/A-1", Form("A-1")));
        Is(HttpStatusCode.Forbidden, await user.DeleteAsync(url + "/A-1"));
        Is(HttpStatusCode.NoContent, await admin.DeleteAsync(url + "/A-1"));
        Is(HttpStatusCode.NotFound, await admin.DeleteAsync(url + "/A-1"));
    }

    [Fact]
    public async Task Visualizations()
    {
        await using var s = await StartAsync();
        var admin = await s.LoginAsync();
        var user = await s.UserAsync();
        await Seed(admin);
        const string url = "/api/visualizations";
        Is(HttpStatusCode.Unauthorized, await s.Client.PostAsJsonAsync(url, Request()));
        Is(HttpStatusCode.BadRequest, await user.PostAsJsonAsync(url, Request(size: 50)));
        Is(HttpStatusCode.BadRequest, await user.PostAsJsonAsync(url, Request("nope")));

        s.Generator.Fail = true;
        Is(HttpStatusCode.BadGateway, await user.PostAsJsonAsync(url, Request()));
        Assert.Equal(0, (await Json(admin, url)).GetArrayLength());
        Assert.Empty(Directory.GetFiles(Path.Combine(s.Data, "Images", "Visualizations")));

        s.Generator.Fail = false;
        Is(HttpStatusCode.Created, await user.PostAsJsonAsync(url, Request()));
        Assert.Equal(3, s.Generator.References);
        Assert.Contains("\"decoration\": null", s.Generator.Prompt);
        Assert.Contains("no decoration", s.Generator.Prompt);
        Is(HttpStatusCode.Created, await user.PostAsJsonAsync(url, Request("D-1")));
        Assert.Equal(4, s.Generator.References);
        foreach (var code in new[] { "S-1", "F-1", "L-1", "D-1" }) Assert.Contains("desc " + code, s.Generator.Prompt);
        Assert.Contains("must not show any woman", s.Generator.Prompt);

        Is(HttpStatusCode.Forbidden, await user.GetAsync(url));
        Assert.Equal(2, (await Json(admin, url)).GetArrayLength());
    }

    [Fact]
    public async Task Concurrent_writes_keep_all_records()
    {
        var folder = Path.Combine(Path.GetTempPath(), "shoe-" + Guid.NewGuid().ToString("N"));
        var repo = new JsonRepository<Sole>(folder, "Soles.json");
        await Task.WhenAll(Enumerable.Range(0, 50).Select(i => Task.Run(() =>
            repo.ChangeAsync(l => { l.Add(new Sole { Code = $"S{i}" }); return true; }))));
        Assert.Equal(50, (await repo.GetAllAsync()).Count);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task Corrupt_file_is_not_overwritten()
    {
        var folder = Path.Combine(Path.GetTempPath(), "shoe-" + Guid.NewGuid().ToString("N"));
        var repo = new JsonRepository<Sole>(folder, "Soles.json");
        var file = Path.Combine(folder, "Soles.json");
        await File.WriteAllTextAsync(file, "{broken");
        await Assert.ThrowsAsync<CorruptDataException>(() => repo.ChangeAsync(_ => true));
        Assert.Equal("{broken", await File.ReadAllTextAsync(file));
        Directory.Delete(folder, true);
    }
}
