using System.Security.Cryptography;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.IdentityModel.Tokens;
using RedisRateLimiting;
using StackExchange.Redis;
using Yarp.ReverseProxy.Transforms;

const string AuthCookieName = "medic_token";

var builder = WebApplication.CreateBuilder(args);

// ============================================================
// 1. YARP — routes and clusters come from appsettings.json.
//    The JWT lives in an httpOnly cookie; downstream services expect
//    an Authorization header, so we copy the cookie into it.
// ============================================================
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddTransforms(context =>
    {
        context.AddRequestTransform(transform =>
        {
            var token = transform.HttpContext.Request.Cookies[AuthCookieName];
            if (!string.IsNullOrEmpty(token) && transform.ProxyRequest.Headers.Authorization is null)
            {
                transform.ProxyRequest.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", token);
            }
            return ValueTask.CompletedTask;
        });
    });

// ============================================================
// 2. RATE LIMITING — partitioned per client IP, so one client
//    cannot exhaust the quota for everyone else.
//    Each YARP route picks its policy via "RateLimiterPolicy".
// ============================================================
var rateLimits = builder.Configuration.GetSection("RateLimiting");
var globalPermitLimit = rateLimits.GetValue("GlobalPermitLimit", 100);
var authPermitLimit = rateLimits.GetValue("AuthPermitLimit", 10);

static string ClientKey(HttpContext context) =>
    context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

// With Redis configured the counters are shared, so the limit holds across every
// gateway replica. Without it (local dev) each instance counts in memory.
var redisConnectionString = builder.Configuration["Redis:ConnectionString"];
IConnectionMultiplexer? redis = null;
if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    var redisOptions = ConfigurationOptions.Parse(redisConnectionString);
    redisOptions.AbortOnConnectFail = false; // keep retrying in the background instead of crashing at startup
    redis = ConnectionMultiplexer.Connect(redisOptions);
    builder.Services.AddSingleton(redis);
}

RateLimitPartition<string> FixedWindow(string policy, HttpContext context, int permitLimit)
{
    var key = $"{policy}:{ClientKey(context)}";
    var window = TimeSpan.FromMinutes(1);

    return redis is not null
        ? RedisRateLimitPartition.GetFixedWindowRateLimiter(key, _ => new RedisFixedWindowRateLimiterOptions
        {
            ConnectionMultiplexerFactory = () => redis,
            PermitLimit = permitLimit,
            Window = window
        })
        : RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = window,
            QueueLimit = 0
        });
}

builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("global", context => FixedWindow("global", context, globalPermitLimit));

    // Stricter policy for auth endpoints — slows down brute-force login attempts
    options.AddPolicy("auth", context => FixedWindow("auth", context, authPermitLimit));

    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsync(
            JsonSerializer.Serialize(new { message = "Too many requests. Please try again in a moment." }),
            token);
    };
});

// ============================================================
// 3. AUTHENTICATION — the gateway validates the JWT before proxying.
//    Routes opt in/out via "AuthorizationPolicy" ("default" / "anonymous").
// ============================================================
var jwt = builder.Configuration.GetSection("Jwt");
// RS256: tokens are signed by AuthService with its RSA private key. This service
// only holds the public key, so it can validate tokens but never issue them.
var jwtPublicKey = builder.Configuration["Jwt:PublicKey"];
if (string.IsNullOrWhiteSpace(jwtPublicKey))
    throw new InvalidOperationException("Missing configuration: Jwt:PublicKey (base64 RSA public key, see README)");
var jwtRsa = RSA.Create();
jwtRsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(jwtPublicKey), out _);
var jwtSigningKey = new RsaSecurityKey(jwtRsa);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwt["Issuer"],
            ValidAudience = jwt["Audience"],
            IssuerSigningKey = jwtSigningKey,
            ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 }
        };

        // Read the token from the httpOnly cookie when there is no Authorization header
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (string.IsNullOrEmpty(context.Token))
                    context.Token = context.Request.Cookies[AuthCookieName];
                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization();

// ============================================================
// 4. HEALTH CHECKS — one per proxied cluster, built from the
//    ReverseProxy config so no service URL is hard-coded here.
// ============================================================
var healthChecks = builder.Services.AddHealthChecks();
foreach (var cluster in builder.Configuration.GetSection("ReverseProxy:Clusters").GetChildren())
{
    var address = cluster.GetSection("Destinations").GetChildren()
        .Select(d => d["Address"])
        .FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));

    if (address is null) continue;

    healthChecks.AddUrlGroup(
        new Uri(new Uri(address), "health"),
        name: cluster.Key.Replace("-cluster", "-service"),
        tags: new[] { "services" });
}

// ============================================================
// 5. CORS — the browser sends the auth cookie, so credentials are allowed
//    and origins must be explicit.
// ============================================================
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                     ?? new[] { "http://localhost:3000" };

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

// The frontend proxies /api/* through Next.js, so the real client IP arrives in
// X-Forwarded-For. Only loopback proxies are trusted by default.
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

app.UseCors("AllowFrontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// ============================================================
// Health endpoint
// ============================================================
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";

        var result = JsonSerializer.Serialize(new
        {
            status = report.Status.ToString(),
            services = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                responseTime = e.Value.Duration.TotalMilliseconds
            })
        });

        await context.Response.WriteAsync(result);
    }
});

app.MapReverseProxy();

app.Run();
