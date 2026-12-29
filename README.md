# Shoe Designer server

Requires the .NET 10 SDK.

    dotnet restore
    dotnet test
    dotnet run --project ShoeDesigner.Api

Server: http://localhost:5000, Swagger (Development only): http://localhost:5000/swagger

## Keys
    cd ShoeDesigner.Api
    dotnet user-secrets set "OpenAI:ApiKey" "<key>"
    dotnet user-secrets set "Jwt:Key" "<at least 32 random characters>"

`OPENAI_API_KEY` also works. Without an OpenAI key, generation returns 503.
Without `Jwt:Key` a random key is used and tokens expire on restart.
User secrets load only in Development; elsewhere use environment variables (`Jwt__Key`).

## Settings (appsettings.json)
Data folder, Angular origin for CORS, EU size ranges, hourly limits, model name and timeout.

## Security
The first start creates `admin` / `1`, for local development only. Do not expose this server publicly.
