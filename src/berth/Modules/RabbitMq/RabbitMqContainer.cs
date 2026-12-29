// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.RabbitMq;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="RabbitMqContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class RabbitMqContainer(RabbitMqConfiguration configuration) : DockerContainer(configuration)
{
	private readonly RabbitMqConfiguration _configuration = configuration;

	/// <summary>
	/// Gets the RabbitMq connection string.
	/// </summary>
	/// <returns>The RabbitMq connection string.</returns>
	public string GetConnectionString()
	{
		var endpoint = new UriBuilder("amqp", Hostname, GetMappedPublicPort(RabbitMqBuilder.RABBIT_MQ_PORT))
		{
			UserName = Uri.EscapeDataString(_configuration.Username),
			Password = Uri.EscapeDataString(_configuration.Password)
		};
		return endpoint.ToString();
	}
}
