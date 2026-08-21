using System.Text;
using System.Threading.RateLimiting;
using ShopSphere.Api.Authorization;
using ShopSphere.Api.Middleware;
using ShopSphere.Application.Abstractions;
using ShopSphere.Application.Services;
using ShopSphere.Infrastructure;
using ShopSphere.Infrastructure.Auth;
using ShopSphere.Infrastructure.Caching;
using ShopSphere.Infrastructure.Identity;
using ShopSphere.Infrastructure.Interceptors;
using ShopSphere.Infrastructure.Seed;
using ShopSphere.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpContextAccessor();
// TimeProvider.System is the real-clock default for every environment; tests override it (e.g.
// FakeTimeProvider) via WebApplicationFactory service replacement instead of touching this line.
builder.Services.AddSingleton(TimeProvider.System);
// Singleton (not Scoped): it only depends on the singleton IHttpContextAccessor, and being a
// singleton lets it be baked into the DbContext pool's shared options (see AddDbContextPool
// below) without hitting "cannot resolve scoped service from a pooled/root provider".
builder.Services.AddSingleton<AuditableSaveChangesInterceptor>();

// --- Database ---
// AddDbContextPool: unlike TaskFlow's ShopSphereDbContext (which needed a scoped,
// request-derived ICurrentTenantProvider and therefore could NOT be pooled — see TaskFlow's own
// Program.cs comment), ShopSphereDbContext here has no such per-request-shaped dependency, so
// pooling is safe and reduces DbContext allocation overhead across requests.
var connectionString = SqlConnectionStringFactory.Build(builder.Configuration);
builder.Services.AddDbContextPool<ShopSphereDbContext>((sp, options) =>
    options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure())
        // Query text (not parameter values) in logs/exceptions — off by default and never
        // enabled outside Development, since it can leak PII from bound parameter values.
        .EnableSensitiveDataLogging(builder.Environment.IsDevelopment())
        .AddInterceptors(sp.GetRequiredService<AuditableSaveChangesInterceptor>()));

// --- Identity (API-only: no cookie scheme, JWT is the sole authentication scheme) ---
builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireNonAlphanumeric = false;
        options.User.RequireUniqueEmail = true;

        // Brute-force protection: after 5 wrong passwords, the account is locked for 15 minutes —
        // enforced by SignInManager.CheckPasswordSignInAsync in AuthService, not by this config alone.
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<ShopSphereDbContext>()
    .AddSignInManager();

// --- JWT authentication ---
var jwtSecret = builder.Configuration["Jwt:Secret"]
    ?? throw new InvalidOperationException(
        "Jwt:Secret is not configured. Set it with 'dotnet user-secrets set \"Jwt:Secret\" \"<a long random string>\" --project src/ShopSphere.Api'.");
if (Encoding.UTF8.GetByteCount(jwtSecret) < 32)
{
    // HMAC-SHA256 wants a >=256-bit key; a short secret would be brute-forceable offline from a
    // single captured token. Fail fast at startup rather than silently signing with a weak key.
    throw new InvalidOperationException("Jwt:Secret must be at least 32 characters (256 bits) long.");
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            // Pin the accepted algorithm — without this, a token forged with e.g. "alg: none" or
            // a different algorithm the key material also happens to validate under could pass.
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(PolicyNames.AdminOnly, policy => policy.RequireRole(Roles.Admin))
    .AddPolicy(PolicyNames.OrderOwner, policy => policy.AddRequirements(new SameOwnerOrAdminRequirement()))
    // Secure by default: any endpoint without an explicit [Authorize]/[AllowAnonymous] requires a
    // valid token. A new controller added later can't accidentally ship wide open.
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddScoped<IAuthorizationHandler, OrderOwnerAuthorizationHandler>();

// --- Rate limiting ---
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Configurable so integration tests can raise this limit — otherwise a fast test run
    // legitimately trips the same brute-force protection it's meant to test.
    var authPermitLimit = builder.Configuration.GetValue("RateLimiting:Auth:PermitLimit", 5);
    options.AddFixedWindowLimiter("auth", limiter =>
    {
        limiter.PermitLimit = authPermitLimit;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 200,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

// --- Caching: catalog (categories + products) is read-heavy and rarely changes. ---
builder.Services.AddHybridCache();
builder.Services.AddSingleton<CatalogCache>();

// --- Application services (talk to ShopSphereDbContext directly — no repository layer) ---
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ICatalogService, CatalogService>();
builder.Services.AddScoped<ICartService, CartService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<ITokenService, JwtTokenService>();

// --- Error handling: every unhandled exception becomes RFC 9457 ProblemDetails, never a raw
// stack trace, in every environment (not just non-Development). ---
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

// --- CORS: only the Web app's own origin may call this API from a browser. ---
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
    options.AddPolicy("WebClient", policy => policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

// --- Health checks: /health/live (process is up) vs /health/ready (DB reachable). Docker's
// healthcheck (docker-compose.yml) probes /health/ready. ---
builder.Services.AddHealthChecks()
    .AddDbContextCheck<ShopSphereDbContext>(name: "database", tags: ["ready"]);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await DbInitializer.RunAsync(scope.ServiceProvider);
}

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

// HSTS tells the browser to only ever reach this host over HTTPS for the given duration, closing
// the window where a plain-HTTP first request could be intercepted before the redirect below
// even happens. Development-only excluded: enabling it there pins localhost to HTTPS in the
// browser's HSTS cache, breaking plain-HTTP local debugging in a way that outlives the app run.
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();

// Security headers on every response.
app.Use(async (context, next) =>
{
    context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    context.Response.Headers.Append("X-Frame-Options", "DENY");
    context.Response.Headers.Append("Referrer-Policy", "no-referrer");
    await next();
});

app.UseCors("WebClient");

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();

app.Run();

// Exposed so WebApplicationFactory<Program> can be used from integration tests.
public partial class Program;
