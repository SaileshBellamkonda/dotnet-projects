// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Wait;

/// <summary>
/// Unit tests of <see cref="ContainerLabWaitStrategyExtensions.WaitUntilReadyAsync"/>: the polling/timeout composition helper, exercised with
/// <see cref="DelegateWaitStrategy"/> standing in for an arbitrary strategy - no sockets, no Docker.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabWaitStrategyExtensionsTests
{
	private static readonly ContainerLabNodeEndpoint _endpoint = new() { Host = "127.0.0.1", Port = 2222 };

	/// <summary>Verifies that polling stops and returns <see langword="true"/> as soon as the strategy reports ready.</summary>
	[Fact]
	public async Task WaitUntilReadyAsync_ReturnsTrue_AsSoonAsTheStrategyReportsReady()
	{
		// Arrange
		int attempts = 0;
		DelegateWaitStrategy strategy = new((_, _) =>
		{
			attempts++;
			return Task.FromResult(attempts >= 3);
		});

		// Act
		bool ready = await strategy.WaitUntilReadyAsync(
			_endpoint,
			timeout: TimeSpan.FromSeconds(5),
			pollInterval: TimeSpan.FromMilliseconds(10),
			cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(ready);
		Assert.Equal(3, attempts);
	}

	/// <summary>Verifies that polling gives up and returns <see langword="false"/> once the timeout elapses, without throwing.</summary>
	[Fact]
	public async Task WaitUntilReadyAsync_ReturnsFalse_WhenTimeoutElapsesBeforeTheStrategyReportsReady()
	{
		// Arrange
		DelegateWaitStrategy strategy = new((_, _) => Task.FromResult(false));

		// Act
		bool ready = await strategy.WaitUntilReadyAsync(
			_endpoint,
			timeout: TimeSpan.FromMilliseconds(150),
			pollInterval: TimeSpan.FromMilliseconds(20),
			cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.False(ready);
	}

	/// <summary>Verifies that canceling the caller-supplied token propagates as a cancellation exception, distinct from the timeout simply elapsing.</summary>
	[Fact]
	public async Task WaitUntilReadyAsync_Propagates_WhenTheCallerTokenIsCanceled()
	{
		// Arrange
		DelegateWaitStrategy strategy = new((_, _) => Task.FromResult(false));
		using CancellationTokenSource callerCts = new();
		await callerCts.CancelAsync();

		// Act
		Task<bool> Act() => strategy.WaitUntilReadyAsync(
			_endpoint,
			timeout: TimeSpan.FromSeconds(5),
			pollInterval: TimeSpan.FromMilliseconds(10),
			cancellationToken: callerCts.Token);

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(Act);
	}

	/// <summary>Verifies that a <see langword="null"/> strategy is rejected.</summary>
	[Fact]
	public async Task WaitUntilReadyAsync_ThrowsArgumentNullException_WhenStrategyIsNull()
	{
		// Arrange
		IContainerLabWaitStrategy? strategy = null;

		// Act
		Task<bool> Act() => strategy!.WaitUntilReadyAsync(
			_endpoint,
			timeout: TimeSpan.FromSeconds(1),
			pollInterval: TimeSpan.FromMilliseconds(10),
			cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		await Assert.ThrowsAsync<ArgumentNullException>(Act);
	}

	/// <summary>Verifies that a <see langword="null"/> endpoint is rejected.</summary>
	[Fact]
	public async Task WaitUntilReadyAsync_ThrowsArgumentNullException_WhenEndpointIsNull()
	{
		// Arrange
		DelegateWaitStrategy strategy = new((_, _) => Task.FromResult(true));

		// Act
		Task<bool> Act() => strategy.WaitUntilReadyAsync(
			null!,
			timeout: TimeSpan.FromSeconds(1),
			pollInterval: TimeSpan.FromMilliseconds(10),
			cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		await Assert.ThrowsAsync<ArgumentNullException>(Act);
	}

	/// <summary>Verifies that a negative timeout is rejected.</summary>
	[Fact]
	public async Task WaitUntilReadyAsync_ThrowsArgumentOutOfRangeException_WhenTimeoutIsNegative()
	{
		// Arrange
		DelegateWaitStrategy strategy = new((_, _) => Task.FromResult(true));

		// Act
		Task<bool> Act() => strategy.WaitUntilReadyAsync(
			_endpoint,
			timeout: TimeSpan.FromSeconds(-1),
			pollInterval: TimeSpan.FromMilliseconds(10),
			cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(Act);
	}

	/// <summary>Verifies that a negative poll interval is rejected.</summary>
	[Fact]
	public async Task WaitUntilReadyAsync_ThrowsArgumentOutOfRangeException_WhenPollIntervalIsNegative()
	{
		// Arrange
		DelegateWaitStrategy strategy = new((_, _) => Task.FromResult(true));

		// Act
		Task<bool> Act() => strategy.WaitUntilReadyAsync(
			_endpoint,
			timeout: TimeSpan.FromSeconds(1),
			pollInterval: TimeSpan.FromMilliseconds(-10),
			cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(Act);
	}
}
