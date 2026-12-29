// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// # --8<-- [start:UseArtemisContainer]
using Apache.NMS;

namespace GoldBull.Berth.Modules.ActiveMq;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
public abstract class ArtemisContainerTest : IAsyncLifetime
{
	private readonly ArtemisContainer _artemisContainer;

	private readonly string _username;

	private readonly string _password;

	private ArtemisContainerTest(ArtemisContainer artemisContainer, string username, string password)
	{
		_artemisContainer = artemisContainer;
		_username = username;
		_password = password;
	}

	public async ValueTask InitializeAsync() => await _artemisContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}
	// # --8<-- [end:UseArtemisContainer]

	// # --8<-- [start:EstablishConnection]
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task EstablishesConnection()
	{
		// Given
		var connectionFactory = new ConnectionFactory(_artemisContainer.GetBrokerAddress())
		{
			UserName = _username,
			Password = _password
		};

		// When
		using IConnection connection = await connectionFactory.CreateConnectionAsync()
			.ConfigureAwait(true);

		await connection.StartAsync()
			.ConfigureAwait(true);

		Assert.True(connection.IsStarted);

		// Then
		using ISession session = await connection.CreateSessionAsync()
			.ConfigureAwait(true);

		using ITemporaryQueue queue = await session.CreateTemporaryQueueAsync()
			.ConfigureAwait(true);

		using IMessageProducer producer = await session.CreateProducerAsync(queue)
			.ConfigureAwait(true);

		using IMessageConsumer consumer = await session.CreateConsumerAsync(queue)
			.ConfigureAwait(true);

		ITextMessage producedMessage = await producer.CreateTextMessageAsync(Guid.NewGuid().ToString("D"))
			.ConfigureAwait(true);

		await producer.SendAsync(producedMessage)
			.ConfigureAwait(true);

		IMessage receivedMessage = await consumer.ReceiveAsync()
			.ConfigureAwait(true);

		Assert.Equal(producedMessage.Text, receivedMessage.Body<string>());
		Assert.Equal(_artemisContainer.GetBrokerAddress(), _artemisContainer.GetConnectionString());
	}
	// # --8<-- [end:EstablishConnection]

	protected virtual ValueTask DisposeAsyncCore() => _artemisContainer.DisposeAsync();

	// # --8<-- [start:UseArtemisContainerDefaultAuth]
	[UsedImplicitly]
	public sealed class DefaultCredentialsConfiguration : ArtemisContainerTest
	{
		public DefaultCredentialsConfiguration()
			: base(new ArtemisBuilder(TestSession.GetImageFromDockerfile()).Build(), ArtemisBuilder.DEFAULT_USERNAME, ArtemisBuilder.DEFAULT_PASSWORD)
		{
		}
	}
	// # --8<-- [end:UseArtemisContainerDefaultAuth]

	// # --8<-- [start:UseArtemisContainerCustomAuth]
	[UsedImplicitly]
	public sealed class CustomCredentialsConfiguration : ArtemisContainerTest
	{
		private static readonly string _customUsername = Guid.NewGuid().ToString("D");

		private static readonly string _customPassword = Guid.NewGuid().ToString("D");

		public CustomCredentialsConfiguration()
			: base(new ArtemisBuilder(TestSession.GetImageFromDockerfile()).WithUsername(_customUsername).WithPassword(_customPassword).Build(), _customUsername, _customPassword)
		{
		}
	}
	// # --8<-- [end:UseArtemisContainerCustomAuth]

	// # --8<-- [start:UseArtemisContainerNoAuth]
	[UsedImplicitly]
	public sealed class NoAuthCredentialsConfiguration : ArtemisContainerTest
	{
		public NoAuthCredentialsConfiguration()
			: base(new ArtemisBuilder(TestSession.GetImageFromDockerfile()).WithEnvironment("ANONYMOUS_LOGIN", bool.TrueString).Build(), string.Empty, string.Empty)
		{
		}
	}
	// # --8<-- [end:UseArtemisContainerNoAuth]
}
