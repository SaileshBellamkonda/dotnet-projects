// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.RabbitMq;

public sealed class RabbitMqContainerTest : IAsyncLifetime
{
	// # --8<-- [start:UseRabbitMqContainer]
	private readonly RabbitMqContainer _rabbitMqContainer = new RabbitMqBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _rabbitMqContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _rabbitMqContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task IsOpenReturnsTrue()
	{
		// Given
		var connectionFactory = new ConnectionFactory();
		connectionFactory.Uri = new Uri(_rabbitMqContainer.GetConnectionString());

		// When
		IConnection connection = await connectionFactory.CreateConnectionAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		await using var connectionDisposal = connection.ConfigureAwait(true);

		// Then
		Assert.True(connection.IsOpen);
		Assert.Equal(_rabbitMqContainer.GetConnectionString(), _rabbitMqContainer.GetConnectionString(ConnectionMode.Host));
	}
	// # --8<-- [end:UseRabbitMqContainer]
}
