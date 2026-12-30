// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Berth.Modules.Kafka;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>An Apache Kafka broker in a container; its tests skip where no Docker engine answers.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public sealed class KafkaBrokerFixture : IAsyncLifetime
{
	private const string IMAGE = "apache/kafka:4.1.1@sha256:0bc1bb2478f45b6cea78864df86acdc11e8df2c5172477819a4d12942cbe5d40";

	private KafkaContainer? _container;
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

		_container = new KafkaBuilder(IMAGE).Build();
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

	/// <summary>Gets the broker as <c>host:port</c>, or skips the test.</summary>
	internal string RequireBootstrapServers()
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		return new Uri(_container!.GetBootstrapAddress()).Authority;
	}
}
