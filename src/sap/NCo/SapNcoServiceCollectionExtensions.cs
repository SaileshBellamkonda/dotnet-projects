// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.NCo.Diagnostics;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Sap.NCo;

/// <summary>
/// Provides extension methods for <see cref="IServiceCollection"/> to register SAP NCo RFC destinations.
/// </summary>
/// <remarks>
/// These extensions configure the <see cref="RfcDestinationManager"/> with static destination parameters
/// and register each destination as a keyed transient service, allowing resolution by destination name.
/// </remarks>
public static class SapNcoServiceCollectionExtensions
{
	private static readonly Lock _registrationLock = new();

	// What the first call registered with NCo, whose destination configuration is one per process.
	private static Dictionary<string, Dictionary<string, string>>? _registeredConfig;

	/// <summary>
	/// Registers SAP RFC destinations with the dependency injection container using a static configuration dictionary.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="sapConfig">
	/// A read-only dictionary mapping destination names to their RFC connection parameters.
	/// Each inner dictionary maps SAP NCo parameter keys (e.g., <c>ASHOST</c>, <c>SYSNR</c>, <c>CLIENT</c>)
	/// to their corresponding values.
	/// </param>
	/// <returns>The <paramref name="services"/> instance so that calls can be chained.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="sapConfig"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown when an earlier call registered a different configuration, or when a destination configuration that this method did not register is already registered.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The NCo destination configuration is process-wide, so the first call registers it. A later call with an equal configuration (the same destination names with the same
	/// parameters, compared ordinally as given) only adds the keyed services to <paramref name="services"/>.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddSapRfcDestinations(this IServiceCollection services, in IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> sapConfig)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(sapConfig);

		RegisterConfigurationOnce(sapConfig);
		foreach (string destinationName in sapConfig.Keys)
		{
			services.TryAddKeyedTransient(destinationName, (_, serviceKey) => RfcDestinationManager.GetDestination((string)serviceKey!));
			SapNcoTelemetry.Watch(destinationName);
		}
		return services;
	}

	/// <summary>
	/// Registers SAP RFC destinations from configuration, after checking them.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="destinations">The section whose children are named after the destinations and hold their NCo parameters, such as <c>ASHOST</c>.</param>
	/// <returns>The <paramref name="services"/> instance so that calls can be chained.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="destinations"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown when the section has no destination; when a key is not an NCo parameter; when a destination does not say where to connect in exactly one of the direct, load-balanced
	/// and WebSocket ways; or for the reasons of the dictionary overload.
	/// </exception>
	/// <remarks>
	/// <para>
	/// Keys are found without regard to case, and an empty value leaves its parameter unset. The configuration is read once: a later change has no effect.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddSapRfcDestinations(this IServiceCollection services, IConfiguration destinations)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(destinations);

		return services.AddSapRfcDestinations(RfcDestinationSettings.Read(destinations));
	}

	private static void RegisterConfigurationOnce(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> sapConfig)
	{
		// A copy, so that a caller that changes its dictionary later does not change what was registered. A null value means the same as an absent parameter.
		Dictionary<string, Dictionary<string, string>> requested = sapConfig.ToDictionary(
			static destination => destination.Key,
			static destination => destination.Value.Where(static parameter => parameter.Value is not null).ToDictionary(StringComparer.Ordinal),
			StringComparer.Ordinal);

		lock (_registrationLock)
		{
			if (_registeredConfig is null)
			{
				if (RfcDestinationManager.IsDestinationConfigurationRegistered())
				{
					throw new InvalidOperationException(
						$"An SAP destination configuration that {nameof(AddSapRfcDestinations)} did not register is already registered; the destinations {DescribeDestinations(requested)} cannot be added.");
				}

				RfcDestinationManager.RegisterDestinationConfiguration(new StaticRfcDestinationConfiguration(sapConfig));
				_registeredConfig = requested;
			}
			else if (!IsSameConfiguration(_registeredConfig, requested))
			{
				// Destination names only: the parameters hold passwords.
				throw new InvalidOperationException(
					$"SAP destinations are already registered as {DescribeDestinations(_registeredConfig)}; the requested configuration of {DescribeDestinations(requested)} differs. The registration is process-wide, so pass the same configuration to every call.");
			}
		}
	}

	private static bool IsSameConfiguration(Dictionary<string, Dictionary<string, string>> registered, Dictionary<string, Dictionary<string, string>> requested) =>
		registered.Count == requested.Count
		&& registered.All(destination => requested.TryGetValue(destination.Key, out Dictionary<string, string>? parameters)
			&& parameters.Count == destination.Value.Count
			&& destination.Value.All(parameter => parameters.TryGetValue(parameter.Key, out string? value) && string.Equals(parameter.Value, value, StringComparison.Ordinal)));

	private static string DescribeDestinations(Dictionary<string, Dictionary<string, string>> config) =>
		string.Join(", ", config.Keys.Order(StringComparer.Ordinal).Select(static name => $"'{name}'"));
}
