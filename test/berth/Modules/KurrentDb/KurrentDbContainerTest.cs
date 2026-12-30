// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.KurrentDb;

public sealed class KurrentDbContainerTest : IAsyncLifetime
{
	private readonly KurrentDbContainer _kurrentDbContainer = new KurrentDbBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync() => await _kurrentDbContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _kurrentDbContainer.DisposeAsync();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ReadStreamReturnsEvent()
	{
		// Given
		const string eventType = "some-event";

		const string streamName = "some-stream";

		KurrentDBClientSettings settings = KurrentDBClientSettings.Create(_kurrentDbContainer.GetConnectionString());

		KurrentDBClient client = new(settings);
		await using (client.ConfigureAwait(true))
		{
			EventData eventData = new(Uuid.NewUuid(), eventType, Array.Empty<byte>());

			// When
			_ = await client.AppendToStreamAsync(streamName, StreamState.NoStream, [eventData], cancellationToken: TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			KurrentDBClient.ReadStreamResult resolvedEvents = client.ReadStreamAsync(Direction.Forwards, streamName, StreamPosition.Start, cancellationToken: TestContext.Current.CancellationToken);

			ResolvedEvent resolvedEvent = await resolvedEvents.FirstAsync(cancellationToken: TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			Assert.Equal(eventType, resolvedEvent.Event.EventType);
			Assert.Equal(_kurrentDbContainer.GetConnectionString(), _kurrentDbContainer.GetConnectionString(ConnectionMode.Host));
		}
	}
}
