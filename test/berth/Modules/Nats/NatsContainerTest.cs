// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Nats;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
public abstract class NatsContainerTest : IAsyncLifetime
{
	private readonly NatsContainer _natsContainer;

	private NatsContainerTest(NatsContainer natsContainer)
	{
		_natsContainer = natsContainer;
	}

	public async ValueTask InitializeAsync()
	{
		await _natsContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task HealthcheckReturnsHttpStatusCodeOk()
	{
		// Given
		using var httpClient = new HttpClient();
		httpClient.BaseAddress = new Uri(_natsContainer.GetManagementEndpoint());

		// When
		using var httpResponse = await httpClient.GetAsync(new Uri("/healthz", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		var jsonStatusString = await httpResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
		Assert.Equal("{\"status\":\"ok\"}", jsonStatusString);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetStringReturnsPublishString()
	{
		// Given
		var subject = Guid.NewGuid().ToString("D");

		var message = Guid.NewGuid().ToString("D");

		NatsClient client = new(_natsContainer.GetConnectionString());

		await using ConfiguredAsyncDisposable clientDisposal = client.ConfigureAwait(true);

		// The subscription exists on the server before the publish, which uses the same connection.
		INatsSub<string> subscription = await client.Connection.SubscribeCoreAsync<string>(subject, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		await using ConfiguredAsyncDisposable subscriptionDisposal = subscription.ConfigureAwait(true);

		// When
		await client.PublishAsync(subject, message, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		string? actualMessage = (await subscription.Msgs.ReadAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true)).Data;

		// Then
		Assert.Equal(message, actualMessage);
		Assert.Equal(_natsContainer.GetConnectionString(), _natsContainer.GetConnectionString(ConnectionMode.Host));
	}

	protected virtual ValueTask DisposeAsyncCore()
	{
		return _natsContainer.DisposeAsync();
	}

	[UsedImplicitly]
	public sealed class NatsDefaultConfiguration : NatsContainerTest
	{
		public NatsDefaultConfiguration()
			: base(new NatsBuilder(TestSession.GetImageFromDockerfile()).Build())
		{
		}
	}

	[UsedImplicitly]
	public sealed class NatsAuthConfiguration : NatsContainerTest
	{
		public NatsAuthConfiguration()
			: base(new NatsBuilder(TestSession.GetImageFromDockerfile()).WithUsername("%username!").WithPassword("?password&").Build())
		{
		}

		[Fact]
		[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
		public void ThrowsExceptionIfUsernameIsMissing()
		{
			Assert.Throws<ArgumentException>(() => new NatsBuilder(TestSession.GetImageFromDockerfile()).WithPassword("password").Build());
		}

		[Fact]
		[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
		public void ThrowsExceptionIfPasswordIsMissing()
		{
			Assert.Throws<ArgumentException>(() => new NatsBuilder(TestSession.GetImageFromDockerfile()).WithUsername("username").Build());
		}
	}
}
