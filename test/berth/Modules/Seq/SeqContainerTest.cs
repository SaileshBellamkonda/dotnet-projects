// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

using Seq.Api.Model.Events;

namespace GoldBull.Berth.Modules.Seq;

public sealed class SeqContainerTest : IAsyncLifetime
{
	private readonly SeqContainer _seqContainer = new SeqBuilder(TestSession.GetImageFromDockerfile()).WithAcceptLicenseAgreement(true).Build();

	public async ValueTask InitializeAsync() => await _seqContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _seqContainer.DisposeAsync();

	// Explicit: starting the image means accepting the Seq End User Licence Agreement (ACCEPT_EULA=Y), which this
	// repository does not do. Run it only if you accept that agreement yourself.
	[Fact(Explicit = true)]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	[SuppressMessage("Performance", "CA1848:Use the LoggerMessage delegates", Justification = "The copied test logs one message through the plain logger, as an application would.")]
	public async Task LogsMessageToSeq()
	{
		// Given
		const string helloWorld = "Hello, World!";

		string endpoint = _seqContainer.GetEndpoint();

		LoggerFactory loggerFactory = new();
		loggerFactory.AddSeq(endpoint);

		ILogger logger = loggerFactory.CreateLogger(nameof(SeqContainerTest));
		logger.LogInformation(helloWorld);

		// Ensure pending messages are sent before querying.
		loggerFactory.Dispose();

		using SeqConnection connection = new(endpoint);

		// When
		List<EventEntity> events = await connection.Events.ListAsync(cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		EventEntity item = Assert.Single(events);
		Assert.Equal(helloWorld, item.MessageTemplateTokens[^1].Text);
		Assert.Equal(_seqContainer.GetEndpoint(), _seqContainer.GetConnectionString());
	}
}
