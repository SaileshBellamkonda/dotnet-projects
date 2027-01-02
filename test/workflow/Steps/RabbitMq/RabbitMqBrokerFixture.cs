// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Berth.Containers;
using GoldBull.Berth.Modules.RabbitMq;

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>A RabbitMQ broker in a container; its tests skip where no Docker engine answers.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public sealed class RabbitMqBrokerFixture : IAsyncLifetime
{
	private const string IMAGE = "rabbitmq:4.4.2-alpine@sha256:8080b109cf21c965a4bc0015e93b1b64c07f435b1586a959990f7de742934b43";

	internal const string USER = "alice";

	private RabbitMqContainer? _container;
	private string? _skipReason;

	internal string Password { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync().ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		_container = new RabbitMqBuilder(IMAGE).WithUsername(USER).WithPassword(Password).Build();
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

	/// <summary>Runs <c>rabbitmqctl</c> in the broker.</summary>
	internal async Task ControlAsync(params string[] arguments)
	{
		ExecResult result = await _container!.ExecAsync(["rabbitmqctl", .. arguments], TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.True(result.ExitCode == 0, result.Stderr);
	}

	/// <summary>Gets the AMQP address of the broker, with its credentials, or skips the test.</summary>
	internal Uri RequireAddress()
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		return new Uri(_container!.GetConnectionString());
	}
}
