// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Capabilities;

public sealed partial class LeaseCapabilitiesTests
{
	#region Failures

	/// <summary>
	/// Verifies that a provider that throws is reported with fixed text, that nothing the provider wrote reaches the exception or its inner exception, and that the failure is unclassified.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenAProviderThrows_ReportsFixedText_WithoutWhatTheProviderWrote()
	{
		// Arrange
		_ = Provider<PlainFacility>(static (_, _) => throw new InvalidOperationException("password=hunter2 from the device"));
		await using LeaseCapabilities lease = NewLease();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Assert
		Assert.Equal("A capability provider failed while it was asked for a facility of the device lease.", failure.Message);
		Assert.Equal(NetTillerFailureKind.Unknown, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		Assert.DoesNotContain("hunter2", failure.ToString(), StringComparison.Ordinal);
		Assert.NotNull(failure.InnerException);
		Assert.Contains("InvalidOperationException", failure.InnerException.Message, StringComparison.Ordinal);
		Assert.Equal(["provider:InvalidOperationException"], _events.Events);
	}

	/// <summary>
	/// Verifies that a provider that fails with a classified failure passes the classification on, and still hides the text of that failure when it is not one of NetTiller's own types.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenAProviderThrowsAClassifiedFailure_KeepsTheClassification_AndTheFixedText()
	{
		// Arrange
		_ = Provider<PlainFacility>(static (_, _) => throw new DeviceBusyException("device 10.1.1.1 is busy"));
		await using LeaseCapabilities lease = NewLease();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Assert
		Assert.Equal(LeaseCapabilities.PROVIDER_FAILED_MESSAGE, failure.Message);
		Assert.Equal(NetTillerFailureKind.DeviceBusy, failure.FailureKind);
		Assert.True(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a provider that fails asynchronously, after an await, is reported the same way.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenAProviderThrowsAfterAnAwait_ReportsFixedText()
	{
		// Arrange
		_ = Provider<PlainFacility>(static async (_, _) =>
		{
			await Task.Yield();
			throw new IOException("secret text of the peer");
		});
		await using LeaseCapabilities lease = NewLease();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Assert
		Assert.Equal(LeaseCapabilities.PROVIDER_FAILED_MESSAGE, failure.Message);
		Assert.DoesNotContain("secret text", failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a container that cannot create a provider is a failure of the provider too.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenTheProvidersCannotBeListed_ReportsFixedText()
	{
		// Arrange
		_registry.ListingFails = new InvalidOperationException("Unable to resolve service for type 'Secret'");
		await using LeaseCapabilities lease = NewLease();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Assert
		Assert.Equal(LeaseCapabilities.PROVIDER_FAILED_MESSAGE, failure.Message);
		Assert.DoesNotContain("Secret", failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure is not kept: the next request asks the provider again.
	/// </summary>
	[Fact]
	public async Task GetAsync_AfterAFailure_AsksAgain()
	{
		// Arrange
		int attempt = 0;
		PlainFacility facility = new();
		DelegateProvider<PlainFacility> provider = Provider<PlainFacility>((_, _) => ++attempt == 1 ? throw new InvalidOperationException("first") : Answer(facility));
		await using LeaseCapabilities lease = NewLease();
		_ = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Act
		PlainFacility? second = await lease.GetAsync<PlainFacility>(Ct);

		// Assert
		Assert.Same(facility, second);
		Assert.Equal(2, provider.Calls);
	}

	/// <summary>
	/// Verifies that a first provider that fails stops the resolution: a later provider is not asked, because the failure is not an answer.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenTheFirstProviderThrows_TheNextIsNotAsked()
	{
		// Arrange
		_ = Provider<PlainFacility>(static (_, _) => throw new InvalidOperationException("no"));
		DelegateProvider<PlainFacility> next = Provider<PlainFacility>(static (_, _) => Answer(new PlainFacility()));
		await using LeaseCapabilities lease = NewLease();

		// Act
		_ = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Assert
		Assert.Equal(0, next.Calls);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller passes through unchanged, is not reported as a failure of the provider, and is not kept.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenTheCallerCancels_PassesTheCancellationThrough_AndAsksAgainLater()
	{
		// Arrange
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int attempt = 0;
		PlainFacility facility = new();
		_ = Provider<PlainFacility>(async (_, token) =>
		{
			if (++attempt == 1)
			{
				started.TrySetResult();
				await Task.Delay(Timeout.Infinite, token);
			}

			return facility;
		});
		await using LeaseCapabilities lease = NewLease();
		using CancellationTokenSource cancel = new();

		// Act
		Task<PlainFacility?> cancelled = lease.GetAsync<PlainFacility>(cancel.Token).AsTask();
		await started.Task.WaitAsync(_guard, Ct);
		await cancel.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await cancelled.WaitAsync(_guard, Ct));
		PlainFacility? later = await lease.GetAsync<PlainFacility>(Ct).AsTask().WaitAsync(_guard, Ct);

		// Assert
		Assert.Same(facility, later);
		Assert.Empty(_events.Events);
	}

	/// <summary>
	/// Verifies that a cancellation the provider raises on its own, not caused by the token of the request, is a failure of the provider.
	/// </summary>
	[Fact]
	public async Task GetAsync_WhenTheProviderCancelsItself_IsAFailureOfTheProvider()
	{
		// Arrange
		_ = Provider<PlainFacility>(static (_, _) => throw new OperationCanceledException("provider timeout"));
		await using LeaseCapabilities lease = NewLease();

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetAsync<PlainFacility>(Ct));

		// Assert
		Assert.Equal(LeaseCapabilities.PROVIDER_FAILED_MESSAGE, failure.Message);
	}

	/// <summary>
	/// Verifies that a token that is already cancelled stops the request before a provider is asked.
	/// </summary>
	[Fact]
	public async Task GetAsync_WithACancelledToken_DoesNotAskTheProviders()
	{
		// Arrange
		DelegateProvider<PlainFacility> provider = Provider<PlainFacility>(static (_, _) => Answer(new PlainFacility()));
		await using LeaseCapabilities lease = NewLease();
		using CancellationTokenSource cancel = new();
		await cancel.CancelAsync();

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await lease.GetAsync<PlainFacility>(cancel.Token));

		// Assert
		Assert.Equal(0, provider.Calls);
	}

	#endregion
}
