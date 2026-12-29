using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ShoeDesigner.Api.Infrastructure;
using ShoeDesigner.Business;
using ShoeDesigner.Data;

namespace ShoeDesigner.Api.Controllers;

public record Credentials(string? Username, string? Password);
public record UserDto(Guid Id, string Username, string Role)
{
    public static UserDto From(User u) => new(u.Id, u.Username, u.Role.ToString());
}
public record ImageDto(string MediaType, string Data)
{
    public static ImageDto? From(ImageData? i) => i is null ? null : new(i.MediaType, Convert.ToBase64String(i.Content));
}
public record ItemDto(string Code, string Name, string Image, string Description, string? Color, int ReleaseYear, string Collection);
public class ItemForm
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? Color { get; set; }
    public int? ReleaseYear { get; set; }
    public IFormFile? Image { get; set; }
}

[ApiController, Route("api/auth")]
public class AuthController(IUserService users, JwtTokens tokens) : ControllerBase
{
    [HttpPost("login")]
    public async Task<IActionResult> Login(Credentials c)
    {
        var user = await users.AuthenticateAsync(c.Username, c.Password);
        return user is null
            ? Problem(statusCode: 401, detail: "Wrong username or password.")
            : Ok(new { token = tokens.Create(user) });
    }
}

[ApiController, Route("api/users"), Authorize(Roles = nameof(Role.Admin))]
public class UsersController(IUserService users) : ControllerBase
{
    [HttpPost, AllowAnonymous, EnableRateLimiting("signup")]
    public async Task<IActionResult> Add(Credentials c) =>
        StatusCode(201, UserDto.From(await users.AddAsync(c.Username, c.Password)));

    [HttpGet]
    public async Task<IEnumerable<UserDto>> List() => (await users.ListAsync()).Select(UserDto.From);

    [HttpPut("{id:guid}")]
    public async Task<UserDto> Update(Guid id, Credentials c) => UserDto.From(await users.UpdateAsync(id, c.Username, c.Password));

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id) { await users.DeleteAsync(id); return NoContent(); }
}

[ApiController, Authorize(Roles = nameof(Role.Admin))]
public abstract class CatalogController<T>(ICatalogService<T> service) : ControllerBase where T : CatalogItem
{
    [HttpGet, AllowAnonymous]
    public async Task<IEnumerable<ItemDto>> All() => (await service.SearchAsync(new(null, null, null, null, null, null))).Select(ToDto);

    [HttpGet("search"), AllowAnonymous]
    public async Task<IEnumerable<ItemDto>> Search(string? code, string? name, string? description, string? color, int? year, string? q) =>
        (await service.SearchAsync(new(code, name, description, color, year, q))).Select(ToDto);

    [HttpGet("{code}"), AllowAnonymous]
    public async Task<ItemDto> Get(string code) => ToDto(await service.GetAsync(code));

    [HttpPost, Consumes("multipart/form-data")]
    public async Task<IActionResult> Add([FromForm] ItemForm form)
    {
        var item = await service.AddAsync(await ToInput(form));
        return CreatedAtAction(nameof(Get), new { code = item.Code }, ToDto(item));
    }

    [HttpPut("{code}"), Consumes("multipart/form-data")]
    public async Task<ItemDto> Update(string code, [FromForm] ItemForm form) => ToDto(await service.UpdateAsync(code, await ToInput(form)));

    [HttpDelete("{code}")]
    public async Task<IActionResult> Delete(string code) { await service.DeleteAsync(code); return NoContent(); }

    private static async Task<CatalogInput> ToInput(ItemForm f)
    {
        byte[]? bytes = null;
        if (f.Image is not null)
        {
            if (f.Image.Length > ImageData.MaxBytes) throw new ValidationException("The image exceeds 10 MB.");
            using var stream = new MemoryStream();
            await f.Image.CopyToAsync(stream);
            bytes = stream.ToArray();
        }
        return new(f.Code, f.Name, f.Description, f.Color, f.ReleaseYear, bytes);
    }

    private static ItemDto ToDto(T i) => new(i.Code, i.Name, $"/api/images/catalog/{Path.GetFileName(i.Image)}",
        i.Description, (i as IColored)?.Color, i.ReleaseYear, $"{i.ReleaseYear} Collection");
}

[Route("api/soles")] public class SolesController(ICatalogService<Sole> s) : CatalogController<Sole>(s);
[Route("api/fabrics")] public class FabricsController(ICatalogService<FabricTypeStructure> s) : CatalogController<FabricTypeStructure>(s);
[Route("api/laces")] public class LacesController(ICatalogService<Laces> s) : CatalogController<Laces>(s);
[Route("api/decorations")] public class DecorationsController(ICatalogService<Decoration> s) : CatalogController<Decoration>(s);

[ApiController]
public class ImagesController(IImageStore images) : ControllerBase
{
    [HttpGet("api/images/catalog/{file}")]
    public async Task<IActionResult> Catalog(string file)
    {
        var bytes = file == Path.GetFileName(file) && !file.Contains('\\') ? await images.ReadAsync($"Images/Catalog/{file}") : null;
        return bytes is null ? NotFound() : File(bytes, ImageData.From(bytes).MediaType);
    }
}

[ApiController, Route("api/visualizations")]
public class VisualizationsController(IVisualizationService service) : ControllerBase
{
    [HttpPost, Authorize, EnableRateLimiting("generation")]
    public async Task<IActionResult> Create(VisualizationRequest request, CancellationToken ct)
    {
        var result = await service.CreateAsync(request, User.Identity!.Name!, ct);
        return StatusCode(201, new { code = result.Record.Code, image = ImageDto.From(result.Image) });
    }

    [HttpGet, Authorize(Roles = nameof(Role.Admin))]
    public async Task<IEnumerable<object>> List() => (await service.ListAsync()).Select(r => new
    {
        r.Record.Code, r.Record.Size, r.Record.Gender, r.Record.Color, r.Record.ColorParts,
        r.Record.SoleCode, r.Record.FabricCode, r.Record.LaceCode, r.Record.DecorationCode,
        r.Record.CreatedBy, r.Record.CreatedAtUtc, image = ImageDto.From(r.Image)
    });
}
