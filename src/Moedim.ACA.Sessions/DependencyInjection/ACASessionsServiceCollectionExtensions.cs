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

            // The resilience pipeline owns the timeouts: an execution may run for up to 220 seconds,
            // which is longer than both the HttpClient and the standard handler defaults.
            services.AddHttpClient<ISessionsHttpClient, SessionsHttpClient>(client => client.Timeout = Timeout.InfiniteTimeSpan)
                .AddStandardResilienceHandler(options =>
                {
                    options.Retry.DisableForUnsafeHttpMethods();
                    options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(240);
                    options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(300);
                    options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(480);
                });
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

                var scopes = section.GetSection("Scopes").GetChildren()
                    .Select(child => child.Value)
                    .OfType<string>()
                    .Where(scope => !string.IsNullOrWhiteSpace(scope))
                    .ToArray();
                if (scopes.Length > 0)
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

    private sealed class SessionsHttpClientMarker
    {
    }
}
