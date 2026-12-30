// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Amazon.Runtime;
using Amazon.SQS;
using Amazon.SQS.Model;

using IContainer = GoldBull.Berth.Containers.IContainer;

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>An ElasticMQ server, which speaks the SQS protocol, in a container; its tests skip where no Docker engine answers.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public sealed class ElasticMqFixture : IAsyncLifetime
{
	// ElasticMQ is under the Apache License 2.0
	private const string IMAGE = "softwaremill/elasticmq-native:1.7.1@sha256:e4580ab9ad1bd5cd37b4ba04911bc5ccc8cd2d9ab4de56ece65acee71c24e05c";
	private const int PORT = 9324;

	private IContainer? _container;
	private string? _skipReason;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync().ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		_container = new ContainerBuilder(IMAGE)
			.WithPortBinding(PORT, assignRandomHostPort: true)
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("ElasticMQ server .* started"))
			.Build();
		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(5));
		await _container.StartAsync(limit.Token).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>Gets the address of the server, or skips the test.</summary>
	internal string RequireServiceUrl()
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		return new UriBuilder(Uri.UriSchemeHttp, _container!.Hostname, _container.GetMappedPublicPort(PORT)).Uri.GetLeftPart(UriPartial.Authority);
	}

	/// <summary>Creates a queue, FIFO when its name ends in <c>.fifo</c>, and returns its URL.</summary>
	internal async Task<string> CreateQueueAsync(string queue, CancellationToken cancellationToken)
	{
		using AmazonSQSClient client = Client();
		CreateQueueRequest request = new() { QueueName = queue };
		if (queue.EndsWith(".fifo", StringComparison.Ordinal))
		{
			request.Attributes = new() { ["FifoQueue"] = "true" };
		}

		CreateQueueResponse response = await client.CreateQueueAsync(request, cancellationToken).ConfigureAwait(false);
		return response.QueueUrl;
	}

	/// <summary>Gets a client of the server, for what a test reads and writes itself.</summary>
	internal AmazonSQSClient Client()
		=> new(new BasicAWSCredentials("test", "test"), new AmazonSQSConfig { ServiceURL = RequireServiceUrl(), AuthenticationRegion = "elasticmq" });
}
