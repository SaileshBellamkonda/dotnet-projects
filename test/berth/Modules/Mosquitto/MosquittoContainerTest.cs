// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Mosquitto;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
public abstract class MosquittoContainerTest : ContainerTest<MosquittoBuilder, MosquittoContainer>
{
	private static readonly string _certificate = File.ReadAllText(Certificates.Instance.GetFilePath("server", "server.crt"));

	private static readonly string _certificateKey = File.ReadAllText(Certificates.Instance.GetFilePath("server", "server.key"));

	private readonly MqttClientFactory _clientFactory = new();

	private MosquittoContainerTest(ITestOutputHelper testOutputHelper)
		: base(testOutputHelper)
	{
	}

	protected abstract MqttClientOptions GetClientOptions();

	protected override MosquittoBuilder Configure()
		=> new(TestSession.GetImageFromDockerfile());

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task EstablishesConnection()
	{
		// Given
		using IMqttClient client = _clientFactory.CreateMqttClient();

		// When
		MqttClientConnectResult result = await client.ConnectAsync(GetClientOptions(), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(MqttClientConnectResultCode.Success, result.ResultCode);
		Assert.Equal(Container.GetConnectionString(), Container.GetConnectionString(ConnectionMode.Host));
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task SubTopicReturnsPubMessage()
	{
		// Given
		const string helloMosquitto = "Hello, Mosquitto!";

		const string topicId = "hello-topic";

		var messageReceived = new TaskCompletionSource<string>();

		using IMqttClient client = _clientFactory.CreateMqttClient();

		// When
		_ = await client.ConnectAsync(GetClientOptions(), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		client.ApplicationMessageReceivedAsync += e =>
		{
			messageReceived.SetResult(e.ApplicationMessage.ConvertPayloadToString());
			return Task.CompletedTask;
		};

		_ = await client.SubscribeAsync(topicId, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_ = await client.PublishStringAsync(topicId, helloMosquitto, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Task completedTask = await Task.WhenAny(messageReceived.Task, Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Equal(messageReceived.Task, completedTask);

		string message = await messageReceived.Task
			.ConfigureAwait(true);

		Assert.Equal(helloMosquitto, message);
	}

	[UsedImplicitly]
	public sealed class TcpUnencryptedUnauthenticatedConfiguration(ITestOutputHelper testOutputHelper)
		: MosquittoContainerTest(testOutputHelper)
	{
		protected override MqttClientOptions GetClientOptions() => new MqttClientOptionsBuilder()
				.WithTcpServer(Container.Hostname, Container.MqttPort)
				.Build();
	}

	[UsedImplicitly]
	public sealed class TcpEncryptedUnauthenticatedConfiguration(ITestOutputHelper testOutputHelper)
		: MosquittoContainerTest(testOutputHelper)
	{
		protected override MosquittoBuilder Configure()
			=> base.Configure().WithCertificate(_certificate, _certificateKey);

		protected override MqttClientOptions GetClientOptions() => new MqttClientOptionsBuilder()
				.WithTcpServer(Container.Hostname, Container.MqttTlsPort)
				.WithTlsOptions(options => options.WithCertificateValidationHandler(e =>
					"CN=Test CA".Equals(e.Certificate.Issuer, StringComparison.Ordinal)))
				.Build();
	}

	[UsedImplicitly]
	public sealed class WebSocketUnencryptedUnauthenticatedConfiguration(ITestOutputHelper testOutputHelper)
		: MosquittoContainerTest(testOutputHelper)
	{
		protected override MqttClientOptions GetClientOptions() => new MqttClientOptionsBuilder()
				.WithWebSocketServer(options => options.WithUri(Container.GetWsConnectionString()))
				.Build();
	}

	[UsedImplicitly]
	public sealed class WebSocketEncryptedUnauthenticatedConfiguration(ITestOutputHelper testOutputHelper)
		: MosquittoContainerTest(testOutputHelper)
	{
		protected override MosquittoBuilder Configure()
			=> base.Configure().WithCertificate(_certificate, _certificateKey);

		protected override MqttClientOptions GetClientOptions() => new MqttClientOptionsBuilder()
				.WithWebSocketServer(options => options.WithUri(Container.GetWssConnectionString()))
				.WithTlsOptions(options => options.WithCertificateValidationHandler(e =>
					"CN=Test CA".Equals(e.Certificate.Issuer, StringComparison.Ordinal)))
				.Build();
	}
}
