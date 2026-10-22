// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Http.Resilience;

namespace GoldBull.ServiceNow.Api.Client.TestFixtures;

/// <summary>
/// Builds the service providers the retry tests run against: a named <see cref="HttpClient"/> over a scripted primary handler.
/// </summary>
internal static class RetryTestHost
{
	/// <summary>
	/// The base address configured on every test HTTP client; no request ever leaves the process.
	/// </summary>
	internal const string BASE_ADDRESS = "https://servicenow.example.test";

	/// <summary>
	/// Sets the base retry delay to zero so tests never wait. Everything else stays at the production defaults.
	/// </summary>
	/// <param name="options">The options to tune.</param>
	internal static void NoDelay(HttpRetryStrategyOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		options.Delay = TimeSpan.Zero;
	}

	/// <summary>
	/// Registers the HTTP client <paramref name="httpClientName"/> with a base address and <paramref name="handler"/> as its primary handler.
	/// </summary>
	/// <param name="services">The service collection to register on.</param>
	/// <param name="httpClientName">The HTTP client name.</param>
	/// <param name="handler">The scripted primary handler.</param>
	internal static void AddScriptedClient(IServiceCollection services, string httpClientName, ScriptedHttpMessageHandler handler)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(handler);

		services.AddHttpClient(httpClientName, client => client.BaseAddress = new Uri(BASE_ADDRESS))
			.ConfigurePrimaryHttpMessageHandler(() => handler);
	}

	/// <summary>
	/// Builds a provider with one scripted HTTP client, the registrations in <paramref name="register"/>, and the named retry options tuned by <paramref name="tune"/>.
	/// </summary>
	/// <param name="httpClientName">The HTTP client name, also the name of its <see cref="HttpRetryStrategyOptions"/>.</param>
	/// <param name="handler">The scripted primary handler.</param>
	/// <param name="register">Adds the ServiceNow client registrations under test.</param>
	/// <param name="tune">Tunes the named retry options, or <see langword="null"/> for <see cref="NoDelay"/>.</param>
	/// <param name="timeProvider">The time provider the retry strategy should wait on, or <see langword="null"/> for the system clock.</param>
	/// <returns>The built provider; the caller disposes it.</returns>
	internal static ServiceProvider Build(
		string httpClientName,
		ScriptedHttpMessageHandler handler,
		Action<IServiceCollection> register,
		Action<HttpRetryStrategyOptions>? tune = null,
		TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(register);

		ServiceCollection services = new();
		if (timeProvider is not null)
		{
			services.AddSingleton(timeProvider);
		}

		AddScriptedClient(services, httpClientName, handler);
		register(services);
		services.Configure(httpClientName, tune ?? NoDelay);
		return services.BuildServiceProvider();
	}
}
