using System.Text.Json;
using DotNetEnv;
using EasyFrete.Api.Configuration;
using EasyFrete.Api.Data;
using EasyFrete.Api.DTOs.Common;
using EasyFrete.Api.Endpoints;
using EasyFrete.Api.Services.Email;
using EasyFrete.Api.Services.Freight;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

if (!string.Equals(
        Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"),
        "Testing",
        StringComparison.OrdinalIgnoreCase))
{
    try
    {
        Env.TraversePath().Load();
    }
    catch (FileNotFoundException)
    {
    }
}

var builder = WebApplication.CreateBuilder(args);

var settings = ApiSettings.FromEnvironment(builder.Configuration);

var dbPath = Path.GetFullPath(settings.SqlitePath);
var dbDirectory = Path.GetDirectoryName(dbPath);
if (!string.IsNullOrEmpty(dbDirectory))
{
    Directory.CreateDirectory(dbDirectory);
}

builder.Services.AddSingleton(settings);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite($"Data Source={dbPath};Foreign Keys=True"));
builder.Services.AddScoped<IMagaluFreightService, MagaluFreightService>();
builder.Services.AddScoped<IAmazonFreightService, AmazonFreightService>();
builder.Services.AddScoped<IPasswordResetEmailSender, MailKitPasswordResetEmailSender>();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.PropertyNameCaseInsensitive = true;
});

builder.Services.AddEasyFreteAuthentication(settings);

// CORS with credentials: explicit origins only (never "*" together with credentials).
var corsOrigins = new List<string>();
if (Uri.TryCreate(settings.FrontendBaseUrl, UriKind.Absolute, out var frontendUri))
{
    corsOrigins.Add(frontendUri.GetLeftPart(UriPartial.Authority));
}
if (builder.Environment.IsDevelopment())
{
    corsOrigins.Add("http://localhost:5173");
}
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        if (corsOrigins.Count > 0)
        {
            policy.WithOrigins([.. corsOrigins.Distinct(StringComparer.OrdinalIgnoreCase)])
                .AllowCredentials()
                .AllowAnyHeader()
                .AllowAnyMethod();
        }
    });
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Clear();
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("172.18.0.0/16"));
    options.ForwardLimit = 1;
});

builder.Services.AddAuthorization();
builder.Services.AddHealthChecks();
builder.Services.AddEasyFreteRateLimiting(builder.Environment);

var app = builder.Build();

await app.InitializeDatabaseAsync();

app.UseForwardedHeaders();

app.UseExceptionHandler(handler => handler.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new ErrorResponse("Erro interno do servidor."));
}));

app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapApiEndpoints();

app.Run();

public partial class Program;
