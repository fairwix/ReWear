using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dapper;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ReWear;

public class Fault(int status, string code, string message) : Exception(message)
{
    public int Status => status;
    public string Code => code;
    public static Fault Invalid(string message = "Проверьте поля запроса") => new(422, "INVALID_BODY", message);
    public static Fault Missing() => new(404, "NOT_FOUND", "Запись не найдена");
    public static Fault Busy() => new(503, "UNAVAILABLE", "Сервис временно недоступен");
    public static Fault Conflict(string code, string message) => new(409, code, message);
}

public static class Hosting
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    public static readonly ActivitySource Traces = new("ReWear");
    public static string Required(string key) => Environment.GetEnvironmentVariable(key) is { Length: >0 } value
        ? value : throw new InvalidOperationException($"Missing {key}");

    public static NpgsqlDataSource AddStore(this WebApplicationBuilder builder, string name, string? connection = null)
    {
        DefaultTypeMap.MatchNamesWithUnderscores = true;
        var db = NpgsqlDataSource.Create(connection ?? Required("DATABASE_URL"));
        builder.Services.AddSingleton(db);
        if (name != "image") builder.Services.AddHostedService<OutboxPublisher>();
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = Json.PropertyNamingPolicy;
            o.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
        });
        var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(Required("JWT_PUBLIC_KEY_FILE")));
        builder.Services.AddAuthentication("Bearer").AddJwtBearer(o =>
        {
            o.MapInboundClaims = false;
            o.Events.OnTokenValidated = context =>
            {
                if (!Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var user) || user == Guid.Empty)
                    context.Fail("Invalid subject");
                return Task.CompletedTask;
            };
            o.TokenValidationParameters = new TokenValidationParameters
            {
                RoleClaimType = "role", ValidIssuer = "rewear-auth", ValidAudience = "rewear-api",
                IssuerSigningKey = new RsaSecurityKey(rsa),
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ValidateIssuerSigningKey = true, ValidateLifetime = true, ClockSkew = TimeSpan.Zero
            };
        });
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
        builder.Logging.AddFilter("System.Net.Http", LogLevel.Warning);
        if (Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT") != null)
        {
            builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService(name))
                .WithTracing(t => t.AddSource("ReWear").AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter())
                .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddMeter("ReWear").AddOtlpExporter());
            builder.Logging.AddOpenTelemetry(o =>
            {
                o.SetResourceBuilder(ResourceBuilder.CreateDefault().AddService(name));
                o.IncludeFormattedMessage = true;
                o.AddOtlpExporter();
            });
        }
        return db;
    }

    public static async Task StartStore(this WebApplication app, bool migrate = true, bool outbox = true)
    {
        var db = app.Services.GetRequiredService<NpgsqlDataSource>();
        await using var connection = await db.OpenConnectionAsync();
        if (migrate) await connection.ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "schema.sql")));
        if (outbox) await connection.ExecuteAsync(Outbox.Schema);
        app.Use(async (http, next) =>
        {
            var id = Guid.NewGuid().ToString();
            http.Response.Headers["X-Request-Id"] = id;
            http.Response.Headers.CacheControl = "no-store";
            Fault error;
            try
            {
                await next();
                if (http.Response.HasStarted || http.Response.StatusCode < 400) return;
                error = http.Response.StatusCode switch
                {
                    400 => Fault.Invalid(),
                    404 => Fault.Missing(),
                    401 => new Fault(401, "UNAUTHORIZED", "Требуется вход"),
                    403 => new Fault(403, "FORBIDDEN", "Недостаточно прав"),
                    _ => new Fault(http.Response.StatusCode, "REQUEST_ERROR", "Запрос отклонён")
                };
            }
            catch (Fault f) { error = f; }
            catch (BadHttpRequestException) { error = Fault.Invalid(); }
            catch (Exception e) when (!http.Response.HasStarted)
            {
                app.Logger.LogError("Request {RequestId} failed {ExceptionType} at {Method}", id,
                    e.GetType().Name, e.TargetSite?.Name);
                error = Fault.Busy();
            }
            http.Response.StatusCode = error.Status;
            await http.Response.WriteAsJsonAsync(new { error = new { error.Code, error.Message, request_id = id } });
        });
        app.UseAuthentication();
        app.MapGet("/health/live", () => Results.Ok());
        app.MapGet("/health/ready", async () =>
        {
            await using var c = await db.OpenConnectionAsync();
            await c.ExecuteAsync("SELECT 1", commandTimeout: 1);
            return Results.Ok();
        });
    }

    public static Guid Customer(this HttpContext ctx, bool admin = false)
    {
        if (!Guid.TryParse(ctx.User.FindFirst("sub")?.Value, out var user) || user == Guid.Empty)
            throw new Fault(401, "UNAUTHORIZED", "Требуется вход");
        var role = ctx.User.FindFirst("role")?.Value;
        if (role != "admin" && (admin || role != "customer"))
            throw new Fault(403, "FORBIDDEN", "Недостаточно прав");
        return user;
    }

    public static void CheckService(this HttpContext ctx, string key = "ORDER_SERVICE_KEY")
    {
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Required(key)),
                Encoding.UTF8.GetBytes(ctx.Request.Headers["X-Service-Key"].ToString())))
            throw new Fault(401, "INVALID_KEY", "Требуется сервисный ключ");
    }

    public static bool ValidIds(Guid[]? ids) =>
        ids is { Length: > 0 and <= 10 } && !ids.Contains(Guid.Empty) && ids.Distinct().Count() == ids.Length;
}

public sealed class StoreClient(string key) : IDisposable
{
    private readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromMilliseconds(500) };

    public async Task<T> Send<T>(HttpMethod method, string uri, object? body = null, CancellationToken ct = default)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                using var msg = new HttpRequestMessage(method, uri);
                msg.Headers.Add("X-Service-Key", key);
                if (body != null) msg.Content = System.Net.Http.Json.JsonContent.Create(body, options: Hosting.Json);
                using var response = await client.SendAsync(msg, ct);
                if ((int)response.StatusCode is >=400 and <500)
                    throw new Fault((int)response.StatusCode, "DEPENDENCY_ERROR", "Запрос отклонён сервисом");
                response.EnsureSuccessStatusCode();
                return JsonSerializer.Deserialize<T>(await response.Content.ReadAsStringAsync(ct), Hosting.Json)
                    ?? throw Fault.Busy();
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                if (attempt > 0 || ct.IsCancellationRequested) throw Fault.Busy();
            }
        }
    }

    public void Dispose() => client.Dispose();
}
