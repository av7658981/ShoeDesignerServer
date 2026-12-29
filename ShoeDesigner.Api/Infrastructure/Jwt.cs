using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ShoeDesigner.Data;

namespace ShoeDesigner.Api.Infrastructure;

public class JwtTokens(byte[] key)
{
    private const string Name = "ShoeDesigner";
    private readonly SymmetricSecurityKey _key = new(key);

    public string Create(User user) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = Name,
        Audience = Name,
        Expires = DateTime.UtcNow.AddHours(8),
        Subject = new ClaimsIdentity([new("sub", user.Id.ToString()), new("name", user.Username), new("role", user.Role.ToString())]),
        SigningCredentials = new SigningCredentials(_key, SecurityAlgorithms.HmacSha256)
    });

    public static void Register(IServiceCollection services, byte[] key)
    {
        var tokens = new JwtTokens(key);
        services.AddSingleton(tokens);
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false;
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = Name, ValidAudience = Name, IssuerSigningKey = tokens._key,
                NameClaimType = "name", RoleClaimType = "role"
            };
        });
    }
}
