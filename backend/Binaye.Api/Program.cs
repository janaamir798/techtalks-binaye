using Binaye.Api.Common;
using Binaye.Api.Data;
using Binaye.Api.Domain;
using Binaye.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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

// Application services (one instance per HTTP request).
builder.Services.AddScoped<AuthService>();

builder.Services.AddControllers()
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

app.UseCors(FrontendCorsPolicy);
app.UseAuthorization();

app.MapControllers();

// Unknown /api/... routes also return the standard error shape instead of an empty 404.
app.MapFallback("/api/{**path}", context =>
{
    context.Response.StatusCode = StatusCodes.Status404NotFound;
    return context.Response.WriteAsJsonAsync(
        ApiResponse.Fail("NOT_FOUND", "The requested resource was not found."));
});

app.Run();

// Makes the auto-generated Program class visible to the test project (WebApplicationFactory<Program>).
public partial class Program { }
