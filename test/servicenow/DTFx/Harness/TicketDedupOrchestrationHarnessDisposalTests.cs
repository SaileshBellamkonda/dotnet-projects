// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.ServiceNow.DTFx.Harness;

/// <summary>
/// Verifies that <see cref="TicketDedupOrchestrationHarness"/> stops the hosted services it started and disposes the service provider it built, also when the start fails.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupOrchestrationHarnessDisposalTests
{
	#region Disposal

	/// <summary>
	/// Verifies that a hosted service which fails to start leaves nothing behind: the services already started are stopped, the provider is disposed, and the failure is the one thrown.
	/// </summary>
	[Fact]
	public async Task StartAsync_WithAHostedServiceThatFailsToStart_StopsTheStartedOnesAndDisposesTheProvider()
	{
		// Arrange
		List<string> calls = [];
		HarnessOptions options = new()
		{
			ConfigureServices = services =>
			{
				_ = services.AddSingleton<IHostedService>(_ => new RecordingHostedService("first", calls));
				_ = services.AddSingleton<IHostedService>(_ => new RecordingHostedService("failing", calls, failsToStart: true));
			},
		};

		// Act
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => TicketDedupOrchestrationHarness.StartAsync(options));

		// Assert
		Assert.Equal("failing does not start.", exception.Message);
		Assert.Equal(["first started", "first stopped"], calls.Where(static call => !call.EndsWith("disposed", StringComparison.Ordinal)));
		Assert.Contains("first disposed", calls);
		Assert.Contains("failing disposed", calls);
	}

	/// <summary>
	/// Verifies that disposing the harness stops each hosted service, in the reverse of the start order, before the provider disposes it.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_StopsTheHostedServicesBeforeTheProviderDisposesThem()
	{
		// Arrange
		List<string> calls = [];
		HarnessOptions options = new()
		{
			ConfigureServices = services =>
			{
				_ = services.AddSingleton<IHostedService>(_ => new RecordingHostedService("first", calls));
				_ = services.AddSingleton<IHostedService>(_ => new RecordingHostedService("second", calls));
			},
		};
		TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync(options);

		// Act
		await harness.DisposeAsync();

		// Assert
		Assert.Equal(["first started", "second started", "second stopped", "first stopped"], calls.Take(4));
		Assert.Equal(["first disposed", "second disposed"], calls.Skip(4).Order(StringComparer.Ordinal));
	}

	#endregion

	private sealed class RecordingHostedService(string name, List<string> calls, bool failsToStart = false) : IHostedService, IDisposable
	{
		public Task StartAsync(CancellationToken cancellationToken)
		{
			if (failsToStart)
			{
				throw new InvalidOperationException($"{name} does not start.");
			}

			calls.Add($"{name} started");
			return Task.CompletedTask;
		}

		public Task StopAsync(CancellationToken cancellationToken)
		{
			calls.Add($"{name} stopped");
			return Task.CompletedTask;
		}

		public void Dispose() => calls.Add($"{name} disposed");
	}
}
