// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.EventHubs;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="EventHubsContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class EventHubsContainer(EventHubsConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the Event Hubs connection string.
	/// </summary>
	/// <returns>The Event Hubs connection string.</returns>
	public string GetConnectionString()
	{
		var properties = new Dictionary<string, string>
		{
			{ "Endpoint", new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(EventHubsBuilder.EVENT_HUBS_PORT)).ToString() },
			{ "DefaultEndpointsProtocol", Uri.UriSchemeHttp },
			{ "SharedAccessKeyName", "RootManageSharedAccessKey" },
			{ "SharedAccessKey", "SAS_KEY_VALUE" },
			{ "UseDevelopmentEmulator", "true" }
		};
		return string.Join(";", properties.Select(property => string.Join("=", property.Key, property.Value)));
	}
}
