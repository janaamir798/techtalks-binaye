using System.Text;
using System.Threading.RateLimiting;
using System.Text.Json.Serialization;
using Binaye.Api.Common;
using Binaye.Api.Data;
using Binaye.Api.Domain;
using Binaye.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ---------- Services ----------

// Who is calling (read from the JWT) – used by the DbContext's building filter and by services.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

// Database: SQL Server through EF Core. The connection string comes from configuration
// (appsettings.Development.json for LocalDB, or the ConnectionStrings__DefaultConnection env variable).
builder.Services.AddDbContext<BinayeDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// ASP.NET Core Identity: password hashing (PBKDF2), password rules and account lockout (TDD §4.2, §6.3).
// "IdentityCore" = only the user-management parts; we issue our own JWTs instead of cookies.
builder.Services.AddIdentityCore<AppUser>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = false;      // "a letter" is checked by LetterPasswordValidator
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.User.RequireUniqueEmail = true;
        options.Lockout.MaxFailedAccessAttempts = 5;    // 5 failed logins...
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5); // ...lock the account for 5 minutes
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddEntityFrameworkStores<BinayeDbContext>()
    .AddPasswordValidator<LetterPasswordValidator>();

// ---------- JWT authentication (TDD §6.3) ----------
// Settings are bound lazily from the "Jwt" section and validated when the app starts,
// so a missing signing key fails fast with a clear message.
builder.Services.AddOptions<JwtSettings>()
    .Bind(builder.Configuration.GetSection("Jwt"))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtSettings>>((options, jwtOptions) =>
    {
        var jwt = jwtOptions.Value;
        // Keep claim names exactly as we wrote them ("sub", "role", ...) instead of
        // translating them to long Microsoft URIs.
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateLifetime = true,                 // expired tokens are rejected
            ClockSkew = TimeSpan.FromMinutes(1),
            ValidateIssuerSigningKey = true,         // tokens signed with another key are rejected
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            NameClaimType = ClaimNames.UserId,
            RoleClaimType = ClaimNames.Role          // makes [Authorize(Roles = "Treasurer")] work
        };
        // By default 401/403 have an empty body; return our standard error shape instead.
        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                ErrorHandlingMiddleware.LogRefused(context.HttpContext.RequestServices
                    .GetRequiredService<ILogger<ErrorHandlingMiddleware>>(), context.HttpContext);
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(
                    ApiResponse.Fail("UNAUTHENTICATED", "Please log in to continue."));
            },
            OnForbidden = context =>
            {
                ErrorHandlingMiddleware.LogRefused(context.HttpContext.RequestServices
                    .GetRequiredService<ILogger<ErrorHandlingMiddleware>>(), context.HttpContext);
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return context.Response.WriteAsJsonAsync(
                    ApiResponse.Fail("FORBIDDEN", "You don't have access to this page."));
            }
        };
    });
builder.Services.AddAuthorization();

// Rate limit on /api/auth/* (TDD §6.3): each IP address gets 10 requests per minute. The account
// lockout protects ONE account; this also slows down someone trying many accounts or tokens.
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy(RateLimits.Auth, context =>
    {
        // Read per request, so the tests can use their own limit.
        int limit = context.RequestServices.GetRequiredService<IConfiguration>()
            .GetValue("RateLimit:AuthRequestsPerMinute", 10);
        // On Azure the real visitor address comes from the proxy's forwarded headers.
        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(address, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limit,
            Window = TimeSpan.FromMinutes(1)
        });
    });
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsJsonAsync(
            ApiResponse.Fail("TOO_MANY_REQUESTS", "Too many attempts. Please wait a minute and try again."), cancellationToken);
    };
});

// Application services (one instance per HTTP request).
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ApartmentService>();
builder.Services.AddScoped<InvitationService>();
builder.Services.AddScoped<ExpenseService>();
builder.Services.AddSingleton<ReceiptStorage>();
builder.Services.AddScoped<PeriodLock>();
builder.Services.AddScoped<DuesService>();
builder.Services.AddScoped<LedgerService>();
builder.Services.AddScoped<StatementService>();
builder.Services.AddScoped<DemoSeeder>();

builder.Services.AddControllers()
    // Enums travel as text in JSON ("Owner", "Charge") instead of numbers, in both directions.
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .ConfigureApiBehaviorOptions(options =>
    {
        // [ApiController] validates request bodies automatically (data annotations such as
        // [Required], [Range]). Here we only change the error shape so validation errors use
        // our standard { success:false, error:{...} } format, with the field errors in "details".
        options.InvalidModelStateResponseFactory = context =>
        {
            var fieldErrors = context.ModelState
                .Where(entry => entry.Value!.Errors.Count > 0)
                .ToDictionary(
                    entry => entry.Key,
                    entry => entry.Value!.Errors.Select(e => e.ErrorMessage).ToArray());

            return new BadRequestObjectResult(
                ApiResponse.Fail("VALIDATION_ERROR", "Some fields are invalid.", fieldErrors));
        };
    });

// Swagger UI with an "Authorize" button so a JWT can be pasted once and sent with every request.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Binaye API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste the token returned by POST /api/auth/login (without the word 'Bearer')."
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

// CORS: only the React app's origin may call the API from a browser (TDD §6.3).
const string FrontendCorsPolicy = "frontend";
var allowedOrigin = builder.Configuration["Cors:AllowedOrigin"] ?? "http://localhost:5173";
builder.Services.AddCors(options =>
    options.AddPolicy(FrontendCorsPolicy, policy =>
        policy.WithOrigins(allowedOrigin).AllowAnyHeader().AllowAnyMethod()));

// ---------- HTTP pipeline (order matters: each step wraps the ones below it) ----------

var app = builder.Build();

// "dotnet run --project Binaye.Api -- seed" prepares the database with demo data and stops,
// instead of starting the website.
if (args.Contains("seed"))
{
    using var scope = app.Services.CreateScope();
    bool created = await scope.ServiceProvider.GetRequiredService<DemoSeeder>().RunAsync();
    Console.WriteLine(created ? "Demo building created." : "The demo building already exists. Nothing was changed.");
    return;
}

app.UseMiddleware<ErrorHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    // HTTPS + HSTS in hosted environments (TDD §6.3). Local development uses plain http.
    app.UseHsts();
    app.UseHttpsRedirection();
}

// On the live site the built React app is copied into wwwroot, so the API serves it too (TDD §10.2).
// index.html must always be re-checked by the browser: it points to the newest version of the app.
var staticFiles = new StaticFileOptions
{
    OnPrepareResponse = file =>
    {
        if (file.File.Name == "index.html") file.Context.Response.Headers.CacheControl = "no-cache";
    }
};
app.UseDefaultFiles();
app.UseStaticFiles(staticFiles);

app.UseCors(FrontendCorsPolicy);
app.UseRateLimiter();    // after CORS, so the browser can read the 429 message
app.UseAuthentication(); // reads and validates the "Authorization: Bearer <token>" header
app.UseAuthorization();  // then applies [Authorize] / role rules

app.MapControllers();

// Unknown /api/... routes also return the standard error shape instead of an empty 404.
app.MapFallback("/api/{**path}", context =>
{
    context.Response.StatusCode = StatusCodes.Status404NotFound;
    return context.Response.WriteAsJsonAsync(
        ApiResponse.Fail("NOT_FOUND", "The requested resource was not found."));
});

// Every other address (/expenses, /accept-invitation, ...) is a page of the React app:
// send index.html and let React Router show the right page.
app.MapFallbackToFile("index.html", staticFiles);

app.Run();

// Makes the auto-generated Program class visible to the test project (WebApplicationFactory<Program>).
public partial class Program { }
