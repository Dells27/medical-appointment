using System.Security.Cryptography;
using DoctorService.Application.Interfaces;
using DoctorService.Application.UseCases.CreateDoctor;
using DoctorService.Application.UseCases.GetDoctor;
using DoctorService.Infrastructure.Data;
using DoctorService.Infrastructure.Data.Repositories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using System.IdentityModel.Tokens.Jwt;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// ============================================================
// 1. BASE DE DATOS
// ============================================================
builder.Services.AddDbContext<DoctorDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// ============================================================
// 2. INYECCIÓN DE DEPENDENCIAS
// ============================================================
builder.Services.AddScoped<IDoctorRepository, DoctorRepository>();
builder.Services.AddScoped<CreateDoctorHanlder>();
builder.Services.AddScoped<GetDoctorHandler>();
builder.Services.AddScoped<DoctorService.Application.UseCases.Profile.DoctorProfileHandler>();

// ============================================================
// 3. JWT — Validación del token
// El Doctor Service NO genera tokens, solo los valida
// ============================================================
// RS256: tokens are signed by AuthService with its RSA private key. This service
// only holds the public key, so it can validate tokens but never issue them.
var jwtPublicKey = builder.Configuration["Jwt:PublicKey"];
if (string.IsNullOrWhiteSpace(jwtPublicKey))
    throw new InvalidOperationException("Missing configuration: Jwt:PublicKey (base64 RSA public key, see README)");
var jwtRsa = RSA.Create();
jwtRsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(jwtPublicKey), out _);
var jwtSigningKey = new RsaSecurityKey(jwtRsa);
JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();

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
// 4. CONTROLLERS Y SWAGGER
// ============================================================
builder.Services.AddControllers();
builder.Services.AddHealthChecks();
builder.Services.AddExceptionHandler<DoctorService.API.Middleware.ApiExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Doctor Service API",
        Version = "v1",
        Description = "Servicio de médicos del Sistema de Citas Médicas"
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
// 5. CORS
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
// 6. MIGRACIONES AUTOMÁTICAS
// ============================================================
// Development migrates on startup. Production runs an EF migration bundle once per
// deploy (see README) so several replicas never race to migrate the same database.
if (app.Environment.IsDevelopment() || app.Configuration.GetValue("Database:MigrateOnStartup", false))
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DoctorDbContext>();
    db.Database.Migrate();
}

// ============================================================
// 7. MIDDLEWARE PIPELINE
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