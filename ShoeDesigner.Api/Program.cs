using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using ShoeDesigner.Api.Infrastructure;
using ShoeDesigner.Business;
using ShoeDesigner.Data;

public class Program
{
    public static async Task Main(string[] args) => await (await BuildAsync(args)).RunAsync();

    /// <summary>Separated from Main so tests can start the real server with overrides.</summary>
    public static async Task<WebApplication> BuildAsync(string[] args, Action<WebApplicationBuilder>? configure = null,
        Action<IServiceCollection>? overrides = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder);
        var config = builder.Configuration;
        var services = builder.Services;

        var data = Path.GetFullPath(config["DataPath"] ?? "DATA", builder.Environment.ContentRootPath);
        services.AddSingleton<IImageStore>(new FileImageStore(data));
        var users = new JsonRepository<User>(data, "UserData.json");
        var soles = new JsonRepository<Sole>(data, "Soles.json");
        var fabrics = new JsonRepository<FabricTypeStructure>(data, "Fabrics.json");
        var laces = new JsonRepository<Laces>(data, "Laces.json");
        var decorations = new JsonRepository<Decoration>(data, "Decorations.json");
        var visualizations = new JsonRepository<ShoeVisualization>(data, "ShoeVisualizations.json");
        services.AddSingleton<IRepository<User>>(users).AddSingleton<IRepository<Sole>>(soles)
            .AddSingleton<IRepository<FabricTypeStructure>>(fabrics).AddSingleton<IRepository<Laces>>(laces)
            .AddSingleton<IRepository<Decoration>>(decorations).AddSingleton<IRepository<ShoeVisualization>>(visualizations);

        services.AddSingleton<IUserService, UserService>();
        services.AddSingleton(typeof(ICatalogService<>), typeof(CatalogService<>));
        services.AddSingleton(config.GetSection("Sizes").Get<SizeOptions>() ?? new SizeOptions());
        services.AddScoped<IVisualizationService, VisualizationService>();
        // Timeout is enforced per attempt inside the generator.
        services.AddHttpClient<IImageGenerator, OpenAiImageGenerator>(c => c.Timeout = Timeout.InfiniteTimeSpan);

        var secret = config["Jwt:Key"];
        var key = string.IsNullOrEmpty(secret) ? RandomNumberGenerator.GetBytes(32) : Encoding.UTF8.GetBytes(secret);
        if (key.Length < 32) throw new InvalidOperationException("Jwt:Key must be at least 32 bytes.");
        JwtTokens.Register(services, key);
        services.AddAuthorization();

        services.AddControllers().AddApplicationPart(typeof(Program).Assembly)
            .AddJsonOptions(o => o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);
        services.AddProblemDetails();
        services.AddExceptionHandler<ErrorHandler>();
        Swagger.Add(services);
        services.AddCors(o => o.AddDefaultPolicy(p => p
            .WithOrigins(config["Cors:Origin"] ?? "http://localhost:4200").AllowAnyHeader().AllowAnyMethod()));

        var signups = config.GetValue("Limits:SignupsPerHour", 5);
        var generations = config.GetValue("Limits:GenerationsPerHour", 10);
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = 429;
            o.AddPolicy("signup", c => Hourly(c.Connection.RemoteIpAddress?.ToString(), signups));
            o.AddPolicy("generation", c => Hourly(c.User.FindFirst("sub")?.Value, generations));
        });

        overrides?.Invoke(services);
        var app = builder.Build();

        // Fail at startup, with a log entry, if any data file is corrupt.
        try
        {
            await users.GetAllAsync(); await soles.GetAllAsync(); await fabrics.GetAllAsync();
            await laces.GetAllAsync(); await decorations.GetAllAsync(); await visualizations.GetAllAsync();
        }
        catch (CorruptDataException ex) { app.Logger.LogCritical(ex, "Startup failed"); throw; }
        await app.Services.GetRequiredService<IUserService>().EnsureAdminAsync();

        app.UseExceptionHandler();
        app.UseStatusCodePages();
        if (app.Environment.IsDevelopment()) Swagger.Use(app);
        app.UseRouting();
        app.UseCors();
        app.UseAuthentication();
        // A token of a deleted user is no longer valid.
        app.Use(async (context, next) =>
        {
            if (context.User.Identity?.IsAuthenticated == true &&
                (!Guid.TryParse(context.User.FindFirst("sub")?.Value, out var id) ||
                 await context.RequestServices.GetRequiredService<IUserService>().FindAsync(id) is null))
            {
                context.Response.StatusCode = 401;
                return;
            }
            await next();
        });
        app.UseAuthorization();
        app.UseRateLimiter();
        app.MapControllers();
        return app;

        static RateLimitPartition<string> Hourly(string? partition, int permits) =>
            RateLimitPartition.GetFixedWindowLimiter(partition ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromHours(1) });
    }
}
