// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Nats;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="NatsContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class NatsContainer(NatsConfiguration configuration) : DockerContainer(configuration)
{
	private readonly NatsConfiguration _configuration = configuration;

	/// <summary>
	/// Gets the Nats connection string.
	/// </summary>
	/// <remarks>
	/// If both username and password are set in the builder configuration, they will be included in the connection string.
	/// </remarks>
	/// <returns>A Nats connection string in the format: <c>nats://hostname:port</c>.</returns>
	public string GetConnectionString()
	{
		var endpoint = new UriBuilder("nats", Hostname, GetMappedPublicPort(NatsBuilder.NATS_CLIENT_PORT))
		{
			UserName = Uri.EscapeDataString(_configuration.Username),
			Password = Uri.EscapeDataString(_configuration.Password)
		};
		return endpoint.ToString();
	}

	/// <summary>
	/// Gets the Nats monitoring endpoint.
	/// </summary>
	/// <returns>An HTTP address in the format: <c>http://hostname:port</c>.</returns>
	public string GetManagementEndpoint() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(NatsBuilder.NATS_HTTP_MANAGEMENT_PORT)).ToString();
}
