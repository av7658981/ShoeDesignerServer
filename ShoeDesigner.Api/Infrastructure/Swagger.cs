using Microsoft.OpenApi;

namespace ShoeDesigner.Api.Infrastructure;

public static class Swagger
{
    public static void Add(IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(o =>
        {
            o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" });
            o.AddSecurityRequirement(doc => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", doc)] = [] });
        });
    }

    public static void Use(WebApplication app) { app.UseSwagger(); app.UseSwaggerUI(); }
}
