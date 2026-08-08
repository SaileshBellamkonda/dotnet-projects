// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// An <see cref="IDestinationConfiguration"/> implementation that supplies a fixed, pre-loaded set of RFC destination parameters.
/// </summary>
/// <remarks>
/// This implementation is read-only and does not raise <see cref="ConfigurationChanged"/> events.
/// It is intended for scenarios where destination parameters are known at startup and do not change at runtime.
/// </remarks>
internal sealed class StaticRfcDestinationConfiguration : IDestinationConfiguration
{
	private readonly FrozenDictionary<string, RfcConfigParameters> _destinationsConfig;

	/// <summary>
	/// Initializes a new instance of <see cref="StaticRfcDestinationConfiguration"/> with the supplied destination configuration.
	/// </summary>
	/// <param name="destinationsConfig">
	/// A read-only dictionary mapping each destination name to its RFC connection parameters.
	/// Each inner dictionary contains SAP NCo parameter key-value pairs (e.g., <c>ASHOST</c>, <c>SYSNR</c>, <c>CLIENT</c>).
	/// </param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="destinationsConfig"/> is <see langword="null"/>.</exception>
	public StaticRfcDestinationConfiguration(in IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> destinationsConfig)
	{
		ArgumentNullException.ThrowIfNull(destinationsConfig);

		_destinationsConfig = destinationsConfig.ToFrozenDictionary(
			destination => destination.Key,
			destination => destination.Value.ToRfcConfigParameters());
	}

	/// <summary>
	/// Raised when the destination configuration changes.
	/// </summary>
	/// <remarks>
	/// This event is never raised because this implementation does not support dynamic configuration changes.
	/// See <see cref="ChangeEventsSupported"/>.
	/// </remarks>
	public event RfcDestinationManager.ConfigurationChangeHandler ConfigurationChanged
	{
		add { }
		remove { }
	}

	/// <summary>
	/// Returns a value indicating whether this configuration implementation supports change events.
	/// </summary>
	/// <returns><see langword="false"/>; this implementation does not raise <see cref="ConfigurationChanged"/> events.</returns>
	public bool ChangeEventsSupported() => false;

	/// <summary>
	/// Returns the RFC connection parameters for the specified destination name.
	/// </summary>
	/// <param name="destinationName">The name of the RFC destination to retrieve parameters for.</param>
	/// <returns>
	/// The <see cref="RfcConfigParameters"/> for the destination if found;
	/// <see langword="null"/> if no destination with the given name was registered.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="destinationName"/> is <see langword="null"/> or whitespace.</exception>
	public RfcConfigParameters? GetParameters(string destinationName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(destinationName);

		return _destinationsConfig.TryGetValue(destinationName, out RfcConfigParameters? config) ? config : null;
	}
}
