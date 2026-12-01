using System.Security.Cryptography;
using AppointmentService.Application.Interfaces;
using AppointmentService.Application.UseCases.CreateAppointment;
using AppointmentService.Application.UsesCases.GetAppointment;
using AppointmentService.Application.UsesCases.CancelAppointment;
using AppointmentService.Application.UsesCases.CompleteAppointmentHandler;
using AppointmentService.Application.UsesCases.ConfirmAppointment;
using AppointmentService.Application.UsesCases.DoctorPatients;
using AppointmentService.Application.UsesCases.DoctorStats;
using AppointmentService.Application.UsesCases.RescheduleAppointment;
using AppointmentService.Application.UsesCases.Scheduling;
using AppointmentService.Infrastructure.Data;
using AppointmentService.Infrastructure.Data.Repositories;
using AppointmentService.Infrastructure.Outbox;
using AppointmentService.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using RabbitMQ.Client;
using StackExchange.Redis;
using System.IdentityModel.Tokens.Jwt;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// ============================================================
// 1. BASE DE DATOS
// ============================================================
builder.Services.AddDbContext<AppointmentDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// ============================================================
// 2. REDIS
// ============================================================
builder.Services.AddSingleton<IConnectionMultiplexer>(sp =>
{
    var connectionString = builder.Configuration["Redis:ConnectionString"]!;
    return ConnectionMultiplexer.Connect(connectionString);
});

// ============================================================
// 3. RABBITMQ
// ============================================================
builder.Services.AddSingleton<IConnection>(sp =>
{
    var factory = new ConnectionFactory
    {
        HostName = builder.Configuration["RabbitMQ:HostName"]!,
        UserName = builder.Configuration["RabbitMQ:UserName"]!,
        Password = builder.Configuration["RabbitMQ:Password"]!
    };

    // CreateConnectionAsync es async — lo esperamos de forma síncrona solo al arrancar
    return factory.CreateConnectionAsync().GetAwaiter().GetResult();
});

// ============================================================
// 4. INYECCIÓN DE DEPENDENCIAS
// ============================================================
builder.Services.AddScoped<IAppointmentRepository, AppointmentRepository>();
builder.Services.AddScoped<ICacheService, RedisCacheService>();
// Transactional outbox: handlers store events with their changes; OutboxProcessor sends them
builder.Services.AddScoped<IEventPublisher, OutboxEventPublisher>();
builder.Services.AddScoped<RabbitMqMessageSender>();
builder.Services.AddHostedService<OutboxProcessor>();
builder.Services.AddScoped<CreateAppointmentHandler>();
builder.Services.AddScoped<CancelAppointmentHandler>();
builder.Services.AddScoped<GetAppointmentService>();
builder.Services.AddScoped<CompleteAppointmentHandler>();
builder.Services.AddScoped<ConfirmAppointmentHandler>();
builder.Services.AddScoped<RescheduleAppointmentHandler>();
builder.Services.AddScoped<DoctorPatientsHandler>();
builder.Services.AddScoped<DoctorStatsHandler>();
builder.Services.AddScoped<SlotAvailabilityService>();
builder.Services.AddScoped<DoctorLookup>();
builder.Services.AddSingleton(builder.Configuration.GetSection("Scheduling").Get<SchedulingOptions>() ?? new SchedulingOptions());

// Service-to-service HTTP: the current user's JWT is forwarded to the Doctor Service
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<ForwardAuthorizationHandler>();
builder.Services.AddHttpClient<IDoctorServiceClient, DoctorServiceClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:DoctorService"]
        ?? throw new InvalidOperationException("Missing configuration: Services:DoctorService"));
})
.AddHttpMessageHandler<ForwardAuthorizationHandler>()
// Retries with backoff, circuit breaker and timeouts: a slow or failing service
// fails fast instead of piling up waiting requests in this one.
.AddStandardResilienceHandler(options =>
{
    options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
    options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(15);
});

// ============================================================
// 5. JWT
// ============================================================
JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();

// RS256: tokens are signed by AuthService with its RSA private key. This service
// only holds the public key, so it can validate tokens but never issue them.
var jwtPublicKey = builder.Configuration["Jwt:PublicKey"];
if (string.IsNullOrWhiteSpace(jwtPublicKey))
    throw new InvalidOperationException("Missing configuration: Jwt:PublicKey (base64 RSA public key, see README)");
var jwtRsa = RSA.Create();
jwtRsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(jwtPublicKey), out _);
var jwtSigningKey = new RsaSecurityKey(jwtRsa);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = jwtSigningKey,
        ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 }
    };
});

builder.Services.AddAuthorization();

// ============================================================
// 6. CONTROLLERS Y SWAGGER
// ============================================================
builder.Services.AddControllers();
builder.Services.AddHealthChecks();
builder.Services.AddExceptionHandler<AppointmentService.API.Middleware.ApiExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Appointment Service API",
        Version = "v1",
        Description = "Servicio de citas del Sistema de Citas Médicas"
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Ingresá el token así: Bearer {tu token}"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// ============================================================
// 7. CORS
// ============================================================
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins("http://localhost:3000")
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

var app = builder.Build();

// ============================================================
// 8. MIGRACIONES AUTOMÁTICAS
// ============================================================
// Development migrates on startup. Production runs an EF migration bundle once per
// deploy (see README) so several replicas never race to migrate the same database.
if (app.Environment.IsDevelopment() || app.Configuration.GetValue("Database:MigrateOnStartup", false))
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppointmentDbContext>();
    db.Database.Migrate();
}

// ============================================================
// 9. MIDDLEWARE PIPELINE
// ============================================================
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseCors("AllowFrontend");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();