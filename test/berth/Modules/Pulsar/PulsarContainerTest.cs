// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

using DotPulsar.Abstractions;

namespace GoldBull.Berth.Modules.Pulsar;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
public abstract class PulsarContainerTest : IAsyncLifetime
{
	private static readonly IReadOnlyDictionary<string, string> _memorySettings = new Dictionary<string, string> { { "PULSAR_MEM", "-Xms256m -Xmx512m" } };

	private readonly PulsarContainer _pulsarContainer;

	private readonly bool _authenticationEnabled;

	private PulsarContainerTest(PulsarContainer pulsarContainer, bool authenticationEnabled)
	{
		_pulsarContainer = pulsarContainer;
		_authenticationEnabled = authenticationEnabled;
	}

	// # --8<-- [start:UsePulsarContainer]
	public async ValueTask InitializeAsync() => await _pulsarContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ConsumerReceivesSendMessage()
	{
		// Given
		const string helloPulsar = "Hello, Pulsar!";

		string topic = "persistent://public/default/" + Guid.NewGuid().ToString("D");

		string name = Guid.NewGuid().ToString("D");

		IPulsarClientBuilder clientBuilder = PulsarClient.Builder().ServiceUrl(new Uri(_pulsarContainer.GetBrokerAddress()));

		if (_authenticationEnabled)
		{
			string authToken = await _pulsarContainer.CreateAuthenticationTokenAsync(Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken);
			_ = clientBuilder.Authentication(new TokenAuthentication(authToken));
		}

		await using IPulsarClient client = clientBuilder.Build();

		await using IProducer<string> producer = client.NewProducer(Schema.String)
			.Topic(topic)
			.Create();

		await using IConsumer<string> consumer = client.NewConsumer(Schema.String)
			.Topic(topic)
			.SubscriptionName(name)
			.Create();

		// When
		_ = await consumer.OnStateChangeTo(ConsumerState.Active, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_ = await producer.OnStateChangeTo(ProducerState.Connected, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_ = await producer.Send(helloPulsar, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		IMessage<string> message = await consumer.Receive(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(helloPulsar, Encoding.Default.GetString(message.Data));
		Assert.Equal(_pulsarContainer.GetBrokerAddress(), _pulsarContainer.GetConnectionString());
	}
	// # --8<-- [end:UsePulsarContainer]

	protected virtual ValueTask DisposeAsyncCore() => _pulsarContainer.DisposeAsync();

	// # --8<-- [start:CreatePulsarContainer]
	[UsedImplicitly]
	public sealed class PulsarDefaultConfiguration : PulsarContainerTest
	{
		public PulsarDefaultConfiguration()
			: base(new PulsarBuilder(TestSession.GetImageFromDockerfile())
				.WithEnvironment(_memorySettings)
				.Build(), false)
		{
		}
	}
	// # --8<-- [end:CreatePulsarContainer]

	[UsedImplicitly]
	public sealed class PulsarAuthConfiguration : PulsarContainerTest
	{
		public PulsarAuthConfiguration()
			: base(new PulsarBuilder(TestSession.GetImageFromDockerfile())
				.WithAuthentication()
				.WithEnvironment(_memorySettings)
				.Build(), true)
		{
		}
	}

	[UsedImplicitly]
	public sealed class PulsarV4Configuration : PulsarContainerTest
	{
		public PulsarV4Configuration()
			: base(new PulsarBuilder(TestSession.GetImageFromDockerfile(stage: "v4_0_2"))
				.WithEnvironment(_memorySettings)
				.Build(), false)
		{
		}
	}

	[UsedImplicitly]
	public sealed class PulsarV4AuthConfiguration : PulsarContainerTest
	{
		public PulsarV4AuthConfiguration()
			: base(new PulsarBuilder(TestSession.GetImageFromDockerfile(stage: "v4_0_2"))
				.WithAuthentication()
				.WithEnvironment(_memorySettings)
				.Build(), true)
		{
		}
	}
}
