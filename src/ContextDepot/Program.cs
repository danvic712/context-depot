using System.ComponentModel;
using System.Reflection;
using System.Text.Json.Serialization;
using System.Text.Json;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.DataProtection;
using ContextDepot.Application.Telemetry.Dtos;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Application;
using ContextDepot.Infrastructure.Jobs;
using Hangfire;
using ContextDepot.Extensions;
using ContextDepot.Infrastructure.DataProtection;
using ContextDepot.Infrastructure.Embeddings;
using ContextDepot.Infrastructure;
using ContextDepot.MCP;
using ContextDepot.Middlewares;
using ContextDepot.Telemetry;
using ContextDepot;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.OpenApi;
using Serilog;

// A console fallback covers configuration failures before any persistent path is safe to use.
Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateLogger();
try
{
    if (args is ["--verify-skills"])
    {
        if (SkillCatalog.VerifyBundle()) return 0;
        Log.Error("Missing or invalid built-in Skill or Chinese translation");
        return 1;
    }

    var builder = WebApplication.CreateBuilder(args);
    var storage = StorageOptions.Apply(builder.Configuration, builder.Environment.ContentRootPath,
        builder.Environment.IsProduction(), builder.Environment.WebRootPath);
    storage.Prepare(builder.Configuration);

    var bootstrapLogger = new LoggerConfiguration()
        .ReadFrom.Configuration(builder.Configuration)
        .CreateBootstrapLogger();
    Log.CloseAndFlush();
    Log.Logger = bootstrapLogger;
    Log.Information("Starting ContextDepot");

    builder.Services.AddDataProtection()
        .SetApplicationName("ContextDepot")
        .PersistKeysToFileSystem(new DirectoryInfo(storage.KeyRingPath));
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
            (action.ControllerTypeInfo.AsType() == typeof(ContextDepot.Controllers.KnowledgeMoveController) ||
             action.MethodInfo.Name == nameof(ContextDepot.Controllers.WorkspacesController.SaveProjectAsync) ||
             (action.ControllerTypeInfo.AsType() == typeof(ContextDepot.Controllers.CaptureActivityController) &&
              context.Description.HttpMethod == HttpMethods.Post)))
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = "X-ContextDepot-Management", In = ParameterLocation.Header, Required = true,
                Description = "Set to web for trusted same-origin management requests.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            });
        }
        if (context.Description.RelativePath == "api/settings/agent-sessions/outcomes" && operation.Responses is { } responses)
        {
            foreach (var (status, response) in responses)
            {
                if (response.Content is null) continue;
                foreach (var media in response.Content.Values.OfType<OpenApiMediaType>())
                    media.Example = status switch
                    {
                        "200" => JsonSerializer.SerializeToNode(new CaptureOutcomeSnapshot(
                            DateTimeOffset.UnixEpoch.AddDays(1), true, DateTimeOffset.UnixEpoch,
                            new(5, 1, 1, 1, 1, 1), new(4, 1, 1, 1, 1, new(1, 0, 0, 0), new(1, 0, 0, 0, 0)), new(0, 0, 1)), JsonSerializerOptions.Web),
                        "403" => JsonSerializer.SerializeToNode(GlobalExceptionHandler.CreateProblem(
                            ApplicationErrorCodes.SettingsForbidden, 403, "example-trace-id", "en-US"), JsonSerializerOptions.Web),
                        "503" => JsonSerializer.SerializeToNode(GlobalExceptionHandler.CreateProblem(
                            ApplicationErrorCodes.DatabaseUnavailable, 503, "example-trace-id", "en-US"), JsonSerializerOptions.Web),
                        _ => media.Example
                    };
            }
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

    builder.Services.AddContextDepotMcp(storage.SkillsRoot,
        builder.Configuration.GetSection("ContextDepot:Skills:PublishedNames").Get<string[]>() ?? []);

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
