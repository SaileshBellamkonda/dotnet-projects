// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.ActiveMq;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="ArtemisContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class ArtemisContainer(ActiveMqConfiguration configuration) : DockerContainer(configuration)
{
	private readonly ActiveMqConfiguration _configuration = configuration;

	/// <summary>
	/// Gets the ActiveMq broker address.
	/// </summary>
	/// <returns>The ActiveMq broker address.</returns>
	public string GetBrokerAddress()
	{
		var endpoint = new UriBuilder("tcp", Hostname, GetMappedPublicPort(ArtemisBuilder.ARTEMIS_MAIN_PORT))
		{
			UserName = Uri.EscapeDataString(_configuration.Username),
			Password = Uri.EscapeDataString(_configuration.Password)
		};
		return endpoint.ToString();
	}
}
