// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace GoldBull.LogMgmt.Api;

/// <summary>Registers the services of the log API.</summary>
public static class LogMgmtApiServiceCollectionExtensions
{
	/// <summary>Adds the services of the log API.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="options">The settings.</param>
	/// <param name="environment">The host environment.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown when a setting cannot work: a policy that does not exist, a policy without a single scope, a time range that
	/// is not positive, or authorization disabled outside Development.
	/// </exception>
	/// <remarks>
	/// The host registers its authentication, an <see cref="ILogQueryAuthorizer"/>, an <see cref="ILogQueryRepository"/>
	/// and an <see cref="ILogQueryAuditStore"/>, and calls <c>MapLogMgmtApi</c>, which refuses to map without them.
	/// </remarks>
	public static IServiceCollection AddLogMgmtApi(this IServiceCollection services, LogMgmtApiOptions options, IHostEnvironment environment)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(environment);

		if (options.DisableAuthorization && !environment.IsDevelopment())
		{
			throw new InvalidOperationException(
				$"{nameof(LogMgmtApiOptions.DisableAuthorization)} is for development only, but the host environment is '{environment.EnvironmentName}'.");
		}

		if (options.MaximumRange <= TimeSpan.Zero)
		{
			throw new InvalidOperationException($"{nameof(LogMgmtApiOptions.MaximumRange)} must be more than zero.");
		}

		LogApiPolicies.Add(services, options);

		// Made here, so that a pattern that cannot work stops the start.
		LogRedactor redactor = new(options.Redaction);
		services.TryAddSingleton<ILogRedactor>(redactor);
		_ = services.AddSingleton(options);

		if (options.Exports.Destinations.Count > 0)
		{
			AddExport(services, options.Exports);
		}

		return services;
	}

	private static void AddExport(IServiceCollection services, LogExportOptions options)
	{
		foreach ((string name, LogExportDestination destination) in options.Destinations)
		{
			if (string.IsNullOrWhiteSpace(name) || name.Length > 255)
			{
				throw new InvalidOperationException("The name of an export destination must have 1 to 255 characters.");
			}

			Uri? url = destination.Url;
			if (url is not { IsAbsoluteUri: true } || (url.Scheme != Uri.UriSchemeHttps && !(destination.AllowInsecureHttp && url.Scheme == Uri.UriSchemeHttp)))
			{
				throw new InvalidOperationException(
					$"The export destination '{name}' needs an absolute https address, or {nameof(LogExportDestination.AllowInsecureHttp)} for http.");
			}
		}

		if (options.GracePeriod < TimeSpan.Zero || options.MaximumBatches < 1 || options.TimeLimit <= TimeSpan.Zero || options.RequestTimeout <= TimeSpan.Zero)
		{
			throw new InvalidOperationException($"A bound of {nameof(LogMgmtApiOptions.Exports)} is outside its range.");
		}

		// A redirect would send entries and headers to an address that the host did not configure.
		_ = services.AddHttpClient(OtlpLogExporter.HTTP_CLIENT)
			.ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
			.RemoveAllLoggers();
		services.TryAddSingleton<ILogExporter>(sp => new OtlpLogExporter(
			sp.GetRequiredService<IHttpClientFactory>(), options, sp.GetService<TimeProvider>() ?? TimeProvider.System));
		services.TryAddSingleton<LogExportGate>();
	}
}
