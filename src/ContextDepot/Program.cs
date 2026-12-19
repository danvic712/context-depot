using System.ComponentModel;
using System.Reflection;
using System.Text.Json.Serialization;
using System.Text.Json;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.DataProtection;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Telemetry.Dtos;
using ContextDepot.Application;
using ContextDepot.Infrastructure.Jobs;
using Hangfire;
using ContextDepot.Extensions;
using ContextDepot.Infrastructure.DataProtection;
using ContextDepot.Infrastructure.Embeddings;
using ContextDepot.Infrastructure;
using ContextDepot.MCP.Tools;
using ContextDepot.MCP;
using ContextDepot.Middlewares;
using ContextDepot.Telemetry;
using ContextDepot;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.OpenApi;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol;
using Serilog;

// Load the same configuration before the host is built so bootstrap failures
// use the configured console and file sinks. UseSerilog replaces it with the
// complete host-backed configuration once the host is available.
var bootstrapConfiguration = BuildBootstrapConfiguration(args);
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(bootstrapConfiguration)
    .CreateBootstrapLogger();

try
{
    Log.Information("Starting ContextDepot");

    var builder = WebApplication.CreateBuilder(args);

    var keyRingPath = builder.Configuration["DataProtection:KeyRingPath"];
    if (string.IsNullOrWhiteSpace(keyRingPath))
    {
        if (builder.Environment.IsProduction())
        {
            throw new InvalidOperationException(
                ApplicationErrorCodes.DataProtectionKeyRingInvalid);
        }

        var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localApplicationData))
        {
            throw new InvalidOperationException(
                ApplicationErrorCodes.DataProtectionKeyRingInvalid);
        }

        keyRingPath = Path.Combine(
            localApplicationData,
            "ContextDepot",
            "DataProtectionKeys");
    }

    if (builder.Environment.IsProduction() && !Path.IsPathRooted(keyRingPath))
    {
        throw new InvalidOperationException(
            ApplicationErrorCodes.DataProtectionKeyRingInvalid);
    }

    var fullKeyRingPath = Path.GetFullPath(keyRingPath, builder.Environment.ContentRootPath);
    Directory.CreateDirectory(fullKeyRingPath);
    builder.Services.AddDataProtection()
        .SetApplicationName("ContextDepot")
        .PersistKeysToFileSystem(new DirectoryInfo(fullKeyRingPath));
    builder.Services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();

    builder.Host.UseSerilog((context, logger) => logger
        .ReadFrom.Configuration(context.Configuration));
    builder.Services.AddOpenApi(options => options.AddSchemaTransformer((schema, context, _) =>
    {
        // Application DTOs do not generate an XML file. Project their explicit property descriptions.
        if (context.JsonPropertyInfo?.AttributeProvider?.GetCustomAttributes(typeof(DescriptionAttribute), inherit: true)
                .FirstOrDefault() is DescriptionAttribute description)
            schema.Description ??= description.Description;
        if (context.JsonPropertyInfo?.AttributeProvider is PropertyInfo
            { DeclaringType: { } type, Name: nameof(SaveTelemetrySettingsRequest.Credential) } && type == typeof(SaveTelemetrySettingsRequest))
            schema.WriteOnly = true;
        return Task.CompletedTask;
    }).AddOperationTransformer((operation, context, _) =>
    {
        if (context.Description.ActionDescriptor is Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor action &&
            action.ControllerTypeInfo.AsType() == typeof(ContextDepot.Controllers.KnowledgeMoveController))
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "X-ContextDepot-Management", In = ParameterLocation.Header, Required = true,
                Description = "Set to web for trusted same-origin management requests.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            });
        }
        // MVC flattens query DTOs; these properties do not go through the JSON schema transform.
        foreach (var parameter in context.Description.ParameterDescriptions)
        {
            if (parameter.Source != BindingSource.Query || parameter.ModelMetadata is not
                { ContainerType: { } container, PropertyName: { } property } ||
                container.GetProperty(property)?.GetCustomAttribute<DescriptionAttribute>() is not { } description)
                continue;

            var documented = operation.Parameters?.FirstOrDefault(item => item.In == ParameterLocation.Query &&
                string.Equals(item.Name, parameter.Name, StringComparison.Ordinal));
            if (documented is not null) documented.Description ??= description.Description;
        }
        return Task.CompletedTask;
    }));
    builder.Services.AddControllers()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        });
    builder.Services.AddContextDepotErrorHandling();
    builder.Services.AddHealthChecks();
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddSingleton<MCPToolExecutor>();
    builder.Services.AddSingleton<MCPActivityFilter>();
    builder.Services.AddScoped<IActivityToolCatalog, MCPRegisteredToolCatalog>();
    builder.Services.ConfigureHttpJsonOptions(options =>
    {
        options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    });
    builder.Services.AddContextDepotApplication(builder.Configuration);
    builder.Services.AddContextDepotEmbeddingProvider();
    builder.Services.AddContextDepotInfrastructure(builder.Configuration);
    builder.Services.AddContextDepotTelemetry();
    builder.Services.AddContextDepotBackgroundJobs();
    builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(30));
    builder.Services.AddHangfireServer(options =>
    {
        options.Queues = ["default"];
        options.WorkerCount = 4;
        options.ShutdownTimeout = TimeSpan.FromSeconds(30);
    });

    var mcpJsonOptions = new JsonSerializerOptions(McpJsonUtilities.DefaultOptions)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };
    builder.Services
        .AddMcpServer(options => options.ServerInstructions = ContextDepotMCPInstructions.Text)
        .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
        .WithTools<ContextTools>(mcpJsonOptions)
        .WithTools<SessionTools>(mcpJsonOptions)
        .WithTools<DocumentTools>(mcpJsonOptions)
        .WithTools<WorkspaceTools>(mcpJsonOptions)
        .WithRequestFilters(filters => filters.AddCallToolFilter(next => (context, cancellationToken) =>
            (context.Services ?? context.Server.Services)?.GetService<MCPActivityFilter>() is { } filter
                ? filter.InvokeAsync(context, next, cancellationToken)
                : next(context, cancellationToken)));

    var app = builder.Build();

    await app.Services
        .GetRequiredService<ContextDepotStartupInitializer>()
        .InitializeAsync(CancellationToken.None);
    app.Services.GetRequiredService<BackgroundJobRegistrar>().Register();

    app.UseMiddleware<TelemetryRequestMiddleware>();
    app.UseExceptionHandler();
    app.UseRouting();
    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
        app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "ContextDepot API v1"));
    }
    app.UseMiddleware<AccessKeyAuthenticationMiddleware>();
    app.UseMiddleware<InstallationSetupMiddleware>();
    app.UseMiddleware<WebWorkspaceAccessMiddleware>();
    app.UseDefaultFiles();
    app.UseStaticFiles();
    app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));
    app.MapHealthChecks("/readyz", new HealthCheckOptions
    {
        ResponseWriter = ReadinessResponseWriter.WriteAsync
    });
    app.MapMcp("/mcp");
    app.MapControllers();
    app.MapContextDepot();

    await app.RunAsync();
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    // HostAbortedException is raised by design-time tools such as `dotnet ef`;
    // it is expected control flow and should not be logged as fatal.
    Log.Fatal(exception, "ContextDepot host terminated unexpectedly");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

return 0;

static IConfiguration BuildBootstrapConfiguration(string[] args)
{
    var environmentName = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
                          ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
    if (string.IsNullOrWhiteSpace(environmentName))
    {
        environmentName = "Production";
    }

    var configuration = new ConfigurationBuilder()
        .SetBasePath(Directory.GetCurrentDirectory())
        .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
        .AddJsonFile($"appsettings.{environmentName}.json", optional: true, reloadOnChange: false)
        .AddEnvironmentVariables()
        .AddCommandLine(args)
        .Build();

    return configuration;
}
