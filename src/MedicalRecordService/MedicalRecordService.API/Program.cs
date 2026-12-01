using System.Security.Cryptography;
using MedicalRecordService.Application.Interfaces;
using MedicalRecordService.Application.UseCases;
using MedicalRecordService.Application.UseCases.FillNotes;
using MedicalRecordService.Application.UseCases.GetMedicalRecords;
using MedicalRecordService.Domain.Entities;
using MedicalRecordService.Infrastructure.Data;
using MedicalRecordService.Infrastructure.Workers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using RabbitMQ.Client;
using System.IdentityModel.Tokens.Jwt;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// ============================================================
// 1. BASE DE DATOS
// ============================================================
builder.Services.AddDbContext<MedicalRecordDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// ============================================================
// 2. RABBITMQ
// ============================================================
builder.Services.AddSingleton<IConnection>(sp =>
{
    var factory = new ConnectionFactory
    {
        HostName = builder.Configuration["RabbitMQ:HostName"]!,
        UserName = builder.Configuration["RabbitMQ:UserName"]!,
        Password = builder.Configuration["RabbitMQ:Password"]!
    };

    return factory.CreateConnectionAsync().GetAwaiter().GetResult();
});

// ============================================================
// 3. INYECCIÓN DE DEPENDENCIAS
// ============================================================
builder.Services.AddScoped<IMedicalRecordRepository, MedicalRecordRepository>();
builder.Services.AddScoped<CreateEmptyRecordHandler>();
builder.Services.AddScoped<FillNotesHandler>();
builder.Services.AddScoped<GetMedicalRecordsHandler>();
builder.Services.AddScoped<MedicalRecordService.Application.UseCases.PatientClinicalData.PatientClinicalDataHandler>();

// Service-to-service HTTP: the doctor's JWT is forwarded to the Appointment Service
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<MedicalRecordService.Infrastructure.Services.ForwardAuthorizationHandler>();
builder.Services.AddHttpClient<IAppointmentServiceClient, MedicalRecordService.Infrastructure.Services.AppointmentServiceClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:AppointmentService"]
        ?? throw new InvalidOperationException("Missing configuration: Services:AppointmentService"));
})
.AddHttpMessageHandler<MedicalRecordService.Infrastructure.Services.ForwardAuthorizationHandler>()
// Retries with backoff, circuit breaker and timeouts: a slow or failing service
// fails fast instead of piling up waiting requests in this one.
.AddStandardResilienceHandler(options =>
{
    options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
    options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(15);
});

// ============================================================
// 4. EL BACKGROUND SERVICE
// ============================================================
builder.Services.AddHostedService<AppointmentCompletedWorker>();

// ============================================================
// 5. JWT — este servicio SÍ expone endpoints HTTP (para el médico)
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
builder.Services.AddExceptionHandler<MedicalRecordService.API.Middleware.ApiExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Medical Record Service API",
        Version = "v1",
        Description = "Servicio de historial clínico del Sistema de Citas Médicas"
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
    var db = scope.ServiceProvider.GetRequiredService<MedicalRecordDbContext>();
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