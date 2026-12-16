using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.FluentUI.AspNetCore.Components;
using NoteBookmark.AIServices;
using NoteBookmark.BlazorApp;
using NoteBookmark.BlazorApp.Authentication;
using NoteBookmark.BlazorApp.Components;
using NoteBookmark.SharedUI;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddAzureTableServiceClient("nb-tables");

// Add HTTP client for API calls
builder.Services.AddHttpClient<PostNoteClient>(client => 
            {
                client.BaseAddress = new Uri("https+http://api");
            });
builder.Services.AddTransient<IDataService>(sp => sp.GetRequiredService<PostNoteClient>());
// Feeds tab (web app only in v1)
builder.Services.AddHttpClient<IFeedService, FeedClient>(client =>
            {
                client.BaseAddress = new Uri("https+http://api");
                // OPML import checks every new feed before answering; a few hundred feeds can take a few minutes.
                client.Timeout = TimeSpan.FromMinutes(10);
            });
builder.Services.AddScoped<IUrlLauncher, JsUrlLauncher>();
builder.Services.AddHttpClient(nameof(NewsFeedService));
builder.Services.AddSingleton<INewsFeedService>(sp => new NewsFeedService(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(NewsFeedService)),
    sp.GetRequiredService<ILogger<NewsFeedService>>()));

// Register server-side AI settings provider (direct database access, unmasked)
builder.Services.AddScoped<AISettingsProvider>();

// Register AI services with settings provider that reads directly from database
builder.Services.AddTransient<SummaryService>(sp =>
{
    var logger = sp.GetRequiredService<ILogger<SummaryService>>();
    var settingsProvider = sp.GetRequiredService<AISettingsProvider>();
    
    // Settings provider that fetches directly from database (server-side, unmasked)
    Func<Task<(string ApiKey, string BaseUrl, string ModelName)>> provider = async () =>
    {
        var settings = await settingsProvider.GetAISettingsAsync();
        return (
            settings.ApiKey,
            settings.BaseUrl,
            settings.ModelName
        );
    };
    
    return new SummaryService(logger, provider);
});

builder.Services.AddHttpClient(nameof(ResearchService));

builder.Services.AddTransient<ResearchService>(sp =>
{
    var logger = sp.GetRequiredService<ILogger<ResearchService>>();
    var settingsProvider = sp.GetRequiredService<AISettingsProvider>();
    var httpClientFactory = sp.GetRequiredService<IHttpClientFactory>();
    var client = httpClientFactory.CreateClient(nameof(ResearchService));

    // Settings provider that fetches directly from database (server-side, unmasked)
    Func<Task<(string ApiKey, string BaseUrl, string ModelName)>> provider = async () =>
    {
        var settings = await settingsProvider.GetAISettingsAsync();
        return (
            settings.ApiKey,
            settings.BaseUrl,
            settings.ModelName
        );
    };

    return new ResearchService(client, logger, provider);
});


// Add authentication
builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
})
.AddCookie(CookieAuthenticationDefaults.AuthenticationScheme)
.AddOpenIdConnect(OpenIdConnectDefaults.AuthenticationScheme, options =>
{
    var authority = builder.Configuration["Keycloak:Authority"];
    options.Authority = authority;
    options.ClientId = builder.Configuration["Keycloak:ClientId"];
    options.ClientSecret = builder.Configuration["Keycloak:ClientSecret"];
    options.ResponseType = "code";
    options.SaveTokens = true;
    options.GetClaimsFromUserInfoEndpoint = true;

    // Allow overriding RequireHttpsMetadata via configuration for development/docker scenarios.
    // If not explicitly configured, relax the requirement when running in a container against HTTP Keycloak.
    var requireHttpsConfigured = builder.Configuration.GetValue<bool?>("Keycloak:RequireHttpsMetadata");
    var isRunningInContainer = string.Equals(
        System.Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"),
        "true",
        StringComparison.OrdinalIgnoreCase);

    if (requireHttpsConfigured.HasValue)
    {
        options.RequireHttpsMetadata = requireHttpsConfigured.Value;
    }
    else
    {
        var defaultRequireHttps = !builder.Environment.IsDevelopment();
        if (isRunningInContainer &&
            !string.IsNullOrEmpty(authority) &&
            authority.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            defaultRequireHttps = false;
        }

        options.RequireHttpsMetadata = defaultRequireHttps;
    }
    
    options.Scope.Clear();
    options.Scope.Add("openid");
    options.Scope.Add("profile");
    options.Scope.Add("email");
    
    options.TokenValidationParameters = new()
    {
        NameClaimType = "preferred_username",
        RoleClaimType = "roles"
    };
    
    // Configure logout to properly pass id_token_hint to Keycloak
    options.Events = new OpenIdConnectEvents
    {
        OnPushAuthorization = context =>
        {
            // Skip PAR when Keycloak rejects the pushed authorization request.
            // This lets the handler use the normal authorize request flow.
            context.SkipPush();
            return Task.CompletedTask;
        },
        OnRedirectToIdentityProviderForSignOut = async context =>
        {
            // Get the id_token from saved tokens
            var idToken = await context.HttpContext.GetTokenAsync("id_token");
            if (!string.IsNullOrEmpty(idToken))
            {
                context.ProtocolMessage.IdTokenHint = idToken;
            }
        },
        OnRemoteFailure = context =>
        {
            var logger = context.HttpContext.RequestServices
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("NoteBookmark.BlazorApp.Authentication");
            logger.LogError(context.Failure, "OpenID Connect remote authentication failure.");

            context.Response.Redirect(AuthenticationEndpointHandlers.BuildErrorRedirectUrl(AuthenticationErrorReasons.RemoteFailure));
            context.HandleResponse();
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddFluentUIComponents();

var app = builder.Build();
app.MapDefaultEndpoints();

var keycloakValidation = KeycloakConfigurationValidator.Validate(app.Configuration);
if (!keycloakValidation.IsValid)
{
    app.Logger.LogWarning("{Message}", keycloakValidation.ErrorMessage);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();
app.UseAntiforgery();

app.UseAuthentication();
app.UseAuthorization();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(NoteBookmark.SharedUI.PostNoteClient).Assembly);

// Authentication endpoints
app.MapGet("/authentication/login", (HttpContext context, IConfiguration configuration, ILoggerFactory loggerFactory, string? returnUrl) =>
    AuthenticationEndpointHandlers.HandleLoginAsync(
        context,
        configuration,
        loggerFactory.CreateLogger("NoteBookmark.BlazorApp.Authentication"),
        returnUrl));

app.MapGet("/authentication/logout", (HttpContext context, IConfiguration configuration, ILoggerFactory loggerFactory) =>
    AuthenticationEndpointHandlers.HandleLogoutAsync(
        context,
        configuration,
        loggerFactory.CreateLogger("NoteBookmark.BlazorApp.Authentication")));

app.Run();
