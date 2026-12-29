using Azure.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moedim.ACA.Sessions;
using Moedim.ACA.Sessions.Impl;
using Moedim.ACA.Sessions.Options;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Extension methods for registering ACA Sessions services for CodeInterpreter.
/// </summary>
public static class ACASessionsServiceCollectionExtensions
{
    /// <summary>
    /// Adds the ACA Sessions services to the specified IServiceCollection.
    /// </summary>
    /// <param name="services">The IServiceCollection to add the services to.</param>
    /// <returns>The updated IServiceCollection.</returns>
    public static IServiceCollection AddACASessions(
        this IServiceCollection services)
    {
        services.AddCodeInterpreter();
        services.AddShellInterpreter();
        services.AddSessionsHttpClient();
        services.AddAzureTokenProvider();
        services.AddSessionManager();
        return services;
    }

    /// <summary>
    /// Adds the ACA Sessions services and authenticates with the supplied credential.
    /// </summary>
    /// <param name="services">The IServiceCollection to add the services to.</param>
    /// <param name="credential">The credential used to acquire tokens.</param>
    /// <returns>The updated IServiceCollection.</returns>
    public static IServiceCollection AddACASessions(
        this IServiceCollection services,
        TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(credential);

        services.AddSingleton(credential);
        return services.AddACASessions();
    }

    /// <summary>
    /// Adds the SessionManager service to the specified IServiceCollection.
    /// </summary>
    /// <param name="services">The IServiceCollection to add the service to.</param>
    /// <returns>The updated IServiceCollection.</returns>
    public static IServiceCollection AddSessionManager(this IServiceCollection services)
    {
        services.TryAddScoped<ISessionManager, SessionManager>();
        return services;
    }

    /// <summary>
    /// Adds the CodeInterpreter service to the specified IServiceCollection.
    /// </summary>
    /// <param name="services"></param>
    /// <returns></returns>
    public static IServiceCollection AddCodeInterpreter(this IServiceCollection services)
    {
        services.TryAddScoped<ICodeInterpreter, CodeInterpreter>();
        return services;
    }

    /// <summary>
    /// Adds the ShellInterpreter service, which runs commands in shell session pools. It needs
    /// <see cref="AddSessionsHttpClient"/>; <c>AddACASessions</c> registers both.
    /// </summary>
    /// <param name="services">The IServiceCollection to add the service to.</param>
    /// <returns>The updated IServiceCollection.</returns>
    public static IServiceCollection AddShellInterpreter(this IServiceCollection services)
    {
        services.TryAddScoped<IShellInterpreter, ShellInterpreter>();
        return services;
    }

    /// <summary>
    /// Adds the client for custom container session pools, its options bound from <c>ACASessions:CustomContainer</c>
    /// and the Azure token provider. <c>AddACASessions</c> does not call this: these pools have their own endpoint.
    /// </summary>
    /// <param name="services">The IServiceCollection to add the services to.</param>
    /// <returns>The updated IServiceCollection.</returns>
    public static IServiceCollection AddACASessionsCustomContainer(this IServiceCollection services)
    {
        services.AddAzureTokenProvider();

        if (!services.Any(d => d.ServiceType == typeof(CustomContainerSessionClientMarker)))
        {
            services.AddSingleton<CustomContainerSessionClientMarker>();
            AddResilientTimeouts(services.AddHttpClient<ICustomContainerSessionClient, CustomContainerSessionClient>(
                client => client.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler((handler, _) => DisableRedirects(handler)));
        }

        services.AddOptions<CustomContainerSessionOptions>()
            .Configure<IConfiguration>((settings, configuration) =>
            {
                var section = configuration.GetSection("ACASessions:CustomContainer");

                // Assign properties explicitly to avoid Bind issues
                if (Uri.TryCreate(section["Endpoint"], UriKind.Absolute, out var endpoint))
                {
                    settings.Endpoint = endpoint;
                }

                if (section["ManagementApiVersion"] is string apiVersion && !string.IsNullOrEmpty(apiVersion))
                {
                    settings.ManagementApiVersion = apiVersion;
                }

                if (ReadScopes(section) is { Length: > 0 } scopes)
                {
                    settings.Scopes = scopes;
                }

                if (bool.TryParse(section["ValidateIdentifiers"], out var validateIdentifiers))
                {
                    settings.ValidateIdentifiers = validateIdentifiers;
                }
            });

        return services;
    }

    /// <summary>
    /// Adds the AzureTokenProvider service to the specified IServiceCollection.
    /// </summary>
    /// <param name="services">The IServiceCollection to add the service to.</param>
    /// <returns>The updated IServiceCollection.</returns>
    public static IServiceCollection AddAzureTokenProvider(this IServiceCollection services)
    {
        services.AddOptions<AzureTokenProviderOptions>()
            .Configure<IConfiguration>((settings, configuration) =>
            {
                var section = configuration.GetSection("ACASessions:AzureTokenProvider");

                // Assign properties explicitly to avoid Bind issues
                if (int.TryParse(section["RefreshBeforeMinutes"], out var refreshBeforeMinutes))
                {
                    settings.RefreshBeforeMinutes = refreshBeforeMinutes;
                }

                if (section["ManagedIdentityClientId"] is string clientId && !string.IsNullOrEmpty(clientId))
                {
                    settings.ManagedIdentityClientId = clientId;
                }
            });

        services.TryAddSingleton<IAzureTokenProvider>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<AzureTokenProviderOptions>>();
            var logger = sp.GetRequiredService<ILogger<AzureTokenProvider>>();
            return sp.GetService<TokenCredential>() is { } credential
                ? new AzureTokenProvider(options, logger, credential)
                : new AzureTokenProvider(options, logger);
        });

        return services;
    }

    /// <summary>
    /// Adds the SessionsHttpClient service to the specified IServiceCollection.
    /// </summary>
    /// <param name="services">The IServiceCollection to add the service to.</param>
    /// <returns>The updated IServiceCollection.</returns>
    public static IServiceCollection AddSessionsHttpClient(this IServiceCollection services)
    {
        // A second resilience handler would multiply the retries, so the client is configured once.
        if (!services.Any(d => d.ServiceType == typeof(SessionsHttpClientMarker)))
        {
            services.AddSingleton<SessionsHttpClientMarker>();

            AddResilientTimeouts(services.AddHttpClient<ISessionsHttpClient, SessionsHttpClient>(
                client => client.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler((handler, _) => DisableRedirects(handler)));
        }

        services.AddOptions<SessionsHttpClientOptions>()
            .Configure<IConfiguration>((settings, configuration) =>
            {
                var section = configuration.GetSection("ACASessions:SessionsHttpClient");

                // Assign properties explicitly to avoid Bind issues
                if (Uri.TryCreate(section["Endpoint"], UriKind.Absolute, out var baseUrl))
                {
                    settings.Endpoint = baseUrl;
                }

                if (section["ApiVersion"] is string apiVersion && !string.IsNullOrEmpty(apiVersion))
                {
                    settings.ApiVersion = apiVersion;
                }

                if (ReadScopes(section) is { Length: > 0 } scopes)
                {
                    settings.Scopes = scopes;
                }

                if (bool.TryParse(section["ValidateIdentifiers"], out var validateIdentifiers))
                {
                    settings.ValidateIdentifiers = validateIdentifiers;
                }

                if (TimeSpan.TryParse(section["MaxExecutionTimeout"], System.Globalization.CultureInfo.InvariantCulture, out var maxExecutionTimeout))
                {
                    settings.MaxExecutionTimeout = maxExecutionTimeout;
                }
            });

        return services;
    }

    // Redirects are not followed: a followed 307 replays the body and caller headers to whatever host it names,
    // and drops the token and identifier even on the same host. The 3xx response goes back to the caller.
    // The resilience pipeline owns the timeouts: an execution may run longer than the standard handler
    // defaults, so execution requests stamp their own timeout (see ExecutionTimeouts).
    private static void AddResilientTimeouts(IHttpClientBuilder builder)
        => builder.AddStandardResilienceHandler(options =>
        {
            options.Retry.DisableForUnsafeHttpMethods();
            options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(240);
            options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(300);

            // An execution request carries its own timeout T: attempt T + 30 s, total max(attempt + 60 s, 300 s).
            // Other requests keep the static values. The cap is enforced before sending, so no cap is applied here.
            options.AttemptTimeout.TimeoutGenerator = args => new ValueTask<TimeSpan>(
                ExecutionTimeouts.Attempt(args.Context) ?? options.AttemptTimeout.Timeout);
            options.TotalRequestTimeout.TimeoutGenerator = args => new ValueTask<TimeSpan>(
                ExecutionTimeouts.Total(args.Context) ?? options.TotalRequestTimeout.Timeout);
            options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(480);
        });

    // Adjusts the handler in place, so a primary handler supplied by the application is kept, not replaced.
    private static void DisableRedirects(HttpMessageHandler handler)
    {
        switch (handler)
        {
            case SocketsHttpHandler sockets:
                sockets.AllowAutoRedirect = false;
                break;
            case HttpClientHandler client:
                client.AllowAutoRedirect = false;
                break;
        }
    }

    private static string[] ReadScopes(IConfigurationSection section)
        => section.GetSection("Scopes").GetChildren()
            .Select(child => child.Value)
            .OfType<string>()
            .Where(scope => !string.IsNullOrWhiteSpace(scope))
            .ToArray();

    private sealed class SessionsHttpClientMarker
    {
    }

    private sealed class CustomContainerSessionClientMarker
    {
    }
}
