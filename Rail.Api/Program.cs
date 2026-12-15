using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.OpenApi;
using Rail.Api.Controllers;
using Rail.Api.Models;
using Rail.Api.Services;
using System.Security.Claims;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
// A stable discriminator keeps tokens valid when the application deployment path changes.
// Production hosts must retain the platform key ring (or mount a persistent shared one).
builder.Services.AddDataProtection().SetApplicationName("Rail.Api");

builder.Services.AddOpenApi(options =>
{
    options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_0;
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            Description = "Paste the Rail accessToken only. Swagger adds the Bearer prefix automatically."
        };
        return Task.CompletedTask;
    });
    options.AddOperationTransformer((operation, context, _) =>
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        var requiresAuthentication = metadata.OfType<IAuthorizeData>().Any() &&
                                     !metadata.OfType<IAllowAnonymous>().Any();
        // These anonymous routes also accept a token for account-specific behavior.
        var optionalAuthentication = context.Description.ActionDescriptor is ControllerActionDescriptor action &&
            (action.ControllerTypeInfo.AsType() == typeof(AuthenticationController) &&
             action.MethodInfo.Name == nameof(AuthenticationController.ExchangeGoogleLogin) ||
             action.ControllerTypeInfo.AsType() == typeof(AppController) &&
             action.MethodInfo.Name == nameof(AppController.GetNotices));
        if (requiresAuthentication || optionalAuthentication)
        {
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
            });
            if (optionalAuthentication) operation.Security.Add(new OpenApiSecurityRequirement());
        }
        return Task.CompletedTask;
    });
});
builder.Services.AddProblemDetails();
builder.Services.AddControllers();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("FeedbackSubmit", context => FeedbackLimit(context, 20));
    options.AddPolicy("FeedbackLookup", context => FeedbackLimit(context, 60));
});
builder.Services.AddCors(options => options.AddPolicy("RailWebPages", policy =>
{
    var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
        ?? ["https://appdir", "https://0.0.0.1", "https://appassets.androidplatform.net"];
    policy.WithOrigins(origins).WithMethods("GET", "HEAD", "POST", "PUT", "DELETE").AllowAnyHeader()
        .WithExposedHeaders("ETag", "Accept-Ranges", "Content-Range", "Last-Modified");
}));
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AppNotices.AdminPolicy, policy => policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme)
        .RequireAuthenticatedUser().RequireRole(AppNotices.AdminRole));
    options.AddPolicy(AppNotices.DashboardPolicy, policy => policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme)
        .RequireAuthenticatedUser().RequireRole(AppNotices.AdminRole, AppNotices.DashboardRole));
    options.AddPolicy(AppNotices.AccountPolicy, policy => policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme)
        .RequireAuthenticatedUser());
});
builder.Services.AddScoped<AppNotices>();
builder.Services.AddSingleton<FcmPushSender>();
builder.Services.AddHttpClient(nameof(FcmPushSender), client => client.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<JourneyPlanner>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<RailDataComparison>();
builder.Services.AddHttpClient<RailDataGitHub>(client =>
{
    client.DefaultRequestHeaders.UserAgent.ParseAdd("Pargar-Rail/1.0");
    client.Timeout = TimeSpan.FromSeconds(20);
});
builder.Services.AddHttpClient<HolidayCalendar>(client =>
{
    client.BaseAddress = new Uri("https://holidayapi.ir/");
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddScoped<TimeTableCacheBuilder>();
builder.Services.AddHttpClient<StreetRouting>((services, client) =>
{
    var baseUrl = services.GetRequiredService<IConfiguration>()["GraphHopper:BaseUrl"] ?? "http://127.0.0.1:8989/";
    client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddIdentityApiEndpoints<ApplicationUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = true;
    })
    .AddRoles<IdentityRole>()
    .AddSignInManager<PasswordSignInManager>()
    .AddEntityFrameworkStores<AppDbContext>();
builder.Services.AddScoped<IAuthenticationService, SessionAuthenticationService>();
builder.Services.AddScoped<AccountSessions>();
builder.Services.AddScoped<InstallationTickets>();
builder.Services.AddSingleton<GoogleLoginSessions>();
// Password login remains available when Google credentials have not been configured.
if (!string.IsNullOrWhiteSpace(builder.Configuration["Authentication:Google:ClientId"]) &&
    !string.IsNullOrWhiteSpace(builder.Configuration["Authentication:Google:ClientSecret"]))
{
    builder.Services.AddAuthentication().AddGoogle(options =>
        GoogleAuthentication.Configure(options, builder.Configuration));
}
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection("Email"));
if (builder.Environment.IsDevelopment())
{
    // An empty environment/configuration value must not hide the local SMTP secret.
    var localSecrets = new ConfigurationBuilder()
        .AddUserSecrets<ApplicationUser>(optional: true)
        .Build();
    builder.Services.PostConfigure<SmtpOptions>(options =>
    {
        if (string.IsNullOrWhiteSpace(options.Password))
            options.Password = localSecrets["Email:Password"];
    });
}
builder.Services.AddTransient<IdentityEmailSender>();
builder.Services.AddTransient<IEmailSender<ApplicationUser>>(services => services.GetRequiredService<IdentityEmailSender>());
builder.Services.Configure<BearerTokenOptions>(
    IdentityConstants.BearerScheme, options =>
    {
        options.BearerTokenExpiration = TimeSpan.FromMinutes(15);
        // Each successful refresh renews this window; normal app updates preserve it.
        options.RefreshTokenExpiration = TimeSpan.FromDays(180);
    });

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.AddInterceptors(new TimetableQueryInterceptor());
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sqlOptions =>
        {
            sqlOptions.EnableRetryOnFailure(
                maxRetryCount: 5,
                maxRetryDelay: TimeSpan.FromSeconds(30),
                errorNumbersToAdd: null);
            sqlOptions.CommandTimeout(60);
        }
    );

    if (!builder.Environment.IsDevelopment()) return;
    options.EnableSensitiveDataLogging();
    options.EnableDetailedErrors();
});


var app = builder.Build();

app.UseExceptionHandler();

// if (app.Environment.IsDevelopment())
// {
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "Rail API v1");
    });
// }

app.UseForwardedHeaders(new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedProto });
app.UseHttpsRedirection();
app.UseCors("RailWebPages");
// Development reads the shared assets in place. Ubuntu deployments can mount
// them elsewhere using Maps__DataPath, or serve them directly through Nginx.
var mapDataPath = Path.GetFullPath(builder.Configuration["Maps:DataPath"] ??
    (app.Environment.IsDevelopment()
        ? Path.Combine(app.Environment.ContentRootPath, "..", "Rail.Resource", "map-data")
        : Path.Combine(app.Environment.ContentRootPath, "map-data")));
// Only expose the archive from Data; the JAR and routing PBF are not map assets.
var archiveDataPath = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "Rail.Resource", "Data"));
if (app.Environment.IsDevelopment() && builder.Configuration["Maps:DataPath"] is null && Directory.Exists(archiveDataPath))
{
    app.UseWhen(context => context.Request.Path == "/api/maps/tehran-region.pmtiles", branch =>
        branch.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(archiveDataPath),
            RequestPath = "/api/maps",
            ContentTypeProvider = new FileExtensionContentTypeProvider
            {
                Mappings = { [".pmtiles"] = "application/octet-stream" }
            },
            OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "public,max-age=3600"
        }));
}
if (Directory.Exists(mapDataPath))
{
    var mapContentTypes = new FileExtensionContentTypeProvider();
    mapContentTypes.Mappings[".pmtiles"] = "application/octet-stream";
    mapContentTypes.Mappings[".pbf"] = "application/x-protobuf";
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(mapDataPath),
        RequestPath = "/api/maps",
        ContentTypeProvider = mapContentTypes,
        OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "public,max-age=3600"
    });
}
else app.Logger.LogWarning("Map assets directory does not exist: {MapDataPath}", mapDataPath);
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
app.Run();

static RateLimitPartition<string> FeedbackLimit(HttpContext context, int permitLimit) =>
    RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(10) });

public partial class Program;
