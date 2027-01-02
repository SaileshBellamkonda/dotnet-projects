// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Berth.Modules.ServiceBus;

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>The Service Bus emulator and its SQL Server, in containers; its tests skip where no Docker engine answers.</summary>
/// <remarks>
/// The emulator is for development and test only. Its queues and topics are those of <c>emulator-config.json</c>, one for each test that
/// receives, so that no test takes the messages of another.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public sealed class ServiceBusEmulatorFixture : IAsyncLifetime
{
	private const string IMAGE = "mcr.microsoft.com/azure-messaging/servicebus-emulator:latest@sha256:5a96d893b245031740f7d46e0fe5ff282d24b78c4b7d761dd57590f3f010a9b3";

	private ServiceBusContainer? _container;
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

		_container = new ServiceBusBuilder(IMAGE)
			.WithAcceptLicenseAgreement(true)
			.WithConfig(Path.Combine(AppContext.BaseDirectory, "emulator-config.json"))
			.Build();
		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(10));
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

	/// <summary>Gets the connection string of the emulator, or skips the test.</summary>
	internal string RequireConnectionString()
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		return _container!.GetConnectionString();
	}
}
