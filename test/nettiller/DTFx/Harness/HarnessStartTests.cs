// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.DTFx.Harness;

/// <summary>
/// Tests of the start of <see cref="NetTillerOrchestrationHarness"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HarnessStartTests
{
	/// <summary>
	/// Verifies that a hosted service that fails to start reaches the caller with its failure and leaves no provider behind: a service of the provider is disposed with it.
	/// </summary>
	[Fact]
	public async Task StartAsync_WhenAHostedServiceFailsToStart_DisposesTheProvider()
	{
		// Arrange
		using DisposalProbe probe = new();
		HarnessOptions options = new()
		{
			ConfigureServices = services => services
				.AddSingleton(_ => probe)
				.AddSingleton<IHostedService>(provider => new FailingService(provider.GetRequiredService<DisposalProbe>())),
		};

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(() => NetTillerOrchestrationHarness.StartAsync(options, TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(FailingService.MESSAGE, failure.Message);
		Assert.True(probe.Disposed);
	}

	private sealed class DisposalProbe : IDisposable
	{
		public bool Disposed { get; private set; }

		public void Dispose() => Disposed = true;
	}

	// It takes the probe so that the provider has created it, and so owns its disposal, before the start fails.
	private sealed class FailingService(DisposalProbe probe) : IHostedService
	{
		public const string MESSAGE = "The service cannot start.";

		public Task StartAsync(CancellationToken cancellationToken) => probe.Disposed ? Task.CompletedTask : throw new InvalidOperationException(MESSAGE);

		public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
	}
}
