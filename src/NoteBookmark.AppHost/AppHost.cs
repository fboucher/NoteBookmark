using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

const string devKeycloakRealm = "notebookmark";
const string devKeycloakClientId = "notebookmark";
const string devKeycloakClientSecret = "dev-notebookmark-secret";

static string? GetConfiguredValue(IConfiguration configuration, string key)
{
    var value = configuration[key]?.Trim();
    if (string.IsNullOrWhiteSpace(value) ||
        string.Equals(value, "KEY_HERE", StringComparison.OrdinalIgnoreCase))
    {
        return null;
    }

    return value;
}

static EndpointReference GetKeycloakEndpoint(IResourceBuilder<KeycloakResource> keycloak)
{
    var https = keycloak.GetEndpoint("https");
    return https.Exists ? https : keycloak.GetEndpoint("http");
}

var builder = DistributedApplication.CreateBuilder(args);

var parserUrl = builder.Configuration["Parser:BaseUrl"] 
    ?? Environment.GetEnvironmentVariable("PARSER_BASE_URL") 
    ?? "https://azpostlight-parser.azurewebsites.net/api/parser";
var parserKey = builder.Configuration["Parser:ApiKey"] 
    ?? Environment.GetEnvironmentVariable("PARSER_API_KEY");

// AI provider settings (see docs/ai-provider-setup.md). REKA_API_KEY is kept for backward compatibility.
var aiApiKey = builder.Configuration["AppSettings:AiApiKey"]
    ?? builder.Configuration["AppSettings:REKA_API_KEY"]
    ?? Environment.GetEnvironmentVariable("REKA_API_KEY")
    ?? throw new InvalidOperationException("AI API key is not set. Set AppSettings:AiApiKey (or REKA_API_KEY).");
var aiBaseUrl = builder.Configuration["AppSettings:AiBaseUrl"] ?? string.Empty;
var aiModelName = builder.Configuration["AppSettings:AiModelName"] ?? string.Empty;

var configuredKeycloakAuthority = GetConfiguredValue(builder.Configuration, "Keycloak:Authority");
var configuredKeycloakClientId = GetConfiguredValue(builder.Configuration, "Keycloak:ClientId");
var configuredKeycloakClientSecret = GetConfiguredValue(builder.Configuration, "Keycloak:ClientSecret");

// Load docker-compose environment
var compose = builder.AddDockerComposeEnvironment("docker-env");

// Add Keycloak authentication server
var keycloak = builder.AddKeycloak("keycloak", 8080)
    .WithDataVolume(); // Persist Keycloak data across container restarts

if (builder.Environment.IsDevelopment())
{
    var realmsPath = Path.Combine(builder.AppHostDirectory, "Realms");
    keycloak = keycloak
        .WithRealmImport(realmsPath)
        .WithHttpHealthCheck(
            () => GetKeycloakEndpoint(keycloak),
            path: $"/realms/{devKeycloakRealm}/.well-known/openid-configuration");

    var noteStorage = builder.AddAzureStorage("nb-storage");

    noteStorage.RunAsEmulator();

    var tables = noteStorage.AddTables("nb-tables");
    var blobs = noteStorage.AddBlobs("nb-blobs");

    var apiBuilder = builder.AddDotnetProject("api", "../NoteBookmark.Api/NoteBookmark.Api.csproj")
                        .WithReference(tables)
                        .WithReference(blobs)
                        .WaitFor(tables)
                        .WaitFor(blobs)
                        .WithEnvironment("Parser__BaseUrl", parserUrl);

    if (!string.IsNullOrEmpty(parserKey))
    {
        apiBuilder = apiBuilder.WithEnvironment("Parser__ApiKey", parserKey);
    }

    var api = apiBuilder.PublishAsDockerComposeService((resource, service) =>
                        {
                            service.ContainerName = "notebookmark-api";
                        });

    var blazorAppBuilder = builder.AddDotnetProject("blazor-app", "../NoteBookmark.BlazorApp/NoteBookmark.BlazorApp.csproj")
        .WithReference(api)
        .WithReference(tables)  // Server-side access to Azure Tables for unmasked settings
        .WithReference(keycloak)  // Reference Keycloak for authentication
        .WaitFor(api)
        .WaitFor(keycloak)
        //.WaitFor(compose)  // Wait for docker-compose services to be ready
        .WithExternalHttpEndpoints()
        .WithEnvironment("AppSettings__AiApiKey", aiApiKey)
        .WithEnvironment("AppSettings__AiBaseUrl", aiBaseUrl)
        .WithEnvironment("AppSettings__AiModelName", aiModelName)
        .WithEnvironment("Keycloak__ClientId", configuredKeycloakClientId ?? devKeycloakClientId)
        .WithEnvironment("Keycloak__ClientSecret", configuredKeycloakClientSecret ?? devKeycloakClientSecret);

    if (configuredKeycloakAuthority is not null)
    {
        blazorAppBuilder = blazorAppBuilder.WithEnvironment("Keycloak__Authority", configuredKeycloakAuthority);
    }
    else
    {
        blazorAppBuilder = blazorAppBuilder.WithEnvironment(context =>
        {
            var endpoint = GetKeycloakEndpoint(keycloak);
            context.EnvironmentVariables["Keycloak__Authority"] =
                ReferenceExpression.Create($"{endpoint}/realms/{devKeycloakRealm}");
        });
    }

    blazorAppBuilder.PublishAsDockerComposeService((resource, service) =>
    {
        service.ContainerName = "notebookmark-blazor";
    });
}
else
{
    // Production mode - no Aspire resources, expects docker-compose or Azure deployment
    var noteStorage = builder.AddAzureStorage("nb-storage");

    var tables = noteStorage.AddTables("nb-tables");
    var blobs = noteStorage.AddBlobs("nb-blobs");

    var apiBuilder = builder.AddDotnetProject("api", "../NoteBookmark.Api/NoteBookmark.Api.csproj")
                        .WithReference(tables)
                        .WithReference(blobs)
                        .WaitFor(tables)
                        .WaitFor(blobs)
                        .WithEnvironment("Parser__BaseUrl", parserUrl);

    if (!string.IsNullOrEmpty(parserKey))
    {
        apiBuilder = apiBuilder.WithEnvironment("Parser__ApiKey", parserKey);
    }

    var api = apiBuilder.PublishAsDockerComposeService((resource, service) =>
                        {
                            service.ContainerName = "notebookmark-api";
                        });

    var blazorAppBuilder = builder.AddDotnetProject("blazor-app", "../NoteBookmark.BlazorApp/NoteBookmark.BlazorApp.csproj")
        .WithReference(api)
        .WithReference(tables)  // Server-side access to Azure Tables for unmasked settings
        .WaitFor(api)
        .WithExternalHttpEndpoints()
        .WithEnvironment("AppSettings__AiApiKey", aiApiKey)
        .WithEnvironment("AppSettings__AiBaseUrl", aiBaseUrl)
        .WithEnvironment("AppSettings__AiModelName", aiModelName);

    if (configuredKeycloakAuthority is not null)
    {
        blazorAppBuilder = blazorAppBuilder.WithEnvironment("Keycloak__Authority", configuredKeycloakAuthority);
    }

    if (configuredKeycloakClientId is not null)
    {
        blazorAppBuilder = blazorAppBuilder.WithEnvironment("Keycloak__ClientId", configuredKeycloakClientId);
    }

    if (configuredKeycloakClientSecret is not null)
    {
        blazorAppBuilder = blazorAppBuilder.WithEnvironment("Keycloak__ClientSecret", configuredKeycloakClientSecret);
    }

    blazorAppBuilder.PublishAsDockerComposeService((resource, service) =>
    {
        service.ContainerName = "notebookmark-blazor";
    });
}

builder.Build().Run();
