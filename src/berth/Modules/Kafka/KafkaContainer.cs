// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Kafka;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="KafkaContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class KafkaContainer(KafkaConfiguration configuration) : DockerContainer(configuration)
{
	private readonly KafkaConfiguration _configuration = configuration;

	/// <summary>
	/// Gets a list of advertised listeners.
	/// </summary>
	public IEnumerable<string>? AdvertisedListeners => _configuration.AdvertisedListeners;

	/// <summary>
	/// Gets the broker address.
	/// </summary>
	/// <returns>The broker address.</returns>
	public string GetBootstrapAddress() => new UriBuilder("PLAINTEXT", Hostname, GetMappedPublicPort(KafkaBuilder.KAFKA_PORT)).ToString();
}
