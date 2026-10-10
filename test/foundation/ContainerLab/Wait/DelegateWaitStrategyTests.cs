// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Wait;

/// <summary>
/// Unit tests of <see cref="DelegateWaitStrategy"/>: no sockets, no Docker - only the pass-through behavior of the wrapped delegate.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DelegateWaitStrategyTests
{
	/// <summary>Verifies that the supplied delegate is invoked with the exact endpoint and cancellation token passed to <see cref="DelegateWaitStrategy.IsReadyAsync"/>.</summary>
	[Fact]
	public async Task IsReadyAsync_CallsThroughToTheSuppliedDelegate_WithTheSameEndpointAndToken()
	{
		// Arrange
		ContainerLabNodeEndpoint expectedEndpoint = new() { Host = "node1", Port = 2222 };
		CancellationToken expectedToken = TestContext.Current.CancellationToken;
		ContainerLabNodeEndpoint? observedEndpoint = null;
		CancellationToken observedToken = default;

		DelegateWaitStrategy strategy = new((endpoint, cancellationToken) =>
		{
			observedEndpoint = endpoint;
			observedToken = cancellationToken;
			return Task.FromResult(true);
		});

		// Act
		bool ready = await strategy.IsReadyAsync(expectedEndpoint, expectedToken);

		// Assert
		Assert.True(ready);
		Assert.Same(expectedEndpoint, observedEndpoint);
		Assert.Equal(expectedToken, observedToken);
	}

	/// <summary>Verifies that whatever boolean the delegate returns is returned unchanged.</summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task IsReadyAsync_ReturnsWhateverTheDelegateReturns(bool delegateResult)
	{
		// Arrange
		DelegateWaitStrategy strategy = new((_, _) => Task.FromResult(delegateResult));
		ContainerLabNodeEndpoint endpoint = new() { Host = "node1", Port = 2222 };

		// Act
		bool ready = await strategy.IsReadyAsync(endpoint, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(delegateResult, ready);
	}

	/// <summary>Verifies that an exception thrown by the delegate propagates unchanged, rather than being swallowed.</summary>
	[Fact]
	public async Task IsReadyAsync_PropagatesExceptionsThrownByTheDelegate()
	{
		// Arrange
		DelegateWaitStrategy strategy = new((_, _) => throw new InvalidOperationException("probe failed"));
		ContainerLabNodeEndpoint endpoint = new() { Host = "node1", Port = 2222 };

		// Act
		Task Act() => strategy.IsReadyAsync(endpoint, TestContext.Current.CancellationToken);

		// Assert
		await Assert.ThrowsAsync<InvalidOperationException>(Act);
	}

	/// <summary>Verifies that a <see langword="null"/> endpoint is rejected without invoking the delegate.</summary>
	[Fact]
	public async Task IsReadyAsync_ThrowsArgumentNullException_WhenEndpointIsNull()
	{
		// Arrange
		bool invoked = false;
		DelegateWaitStrategy strategy = new((_, _) =>
		{
			invoked = true;
			return Task.FromResult(true);
		});

		// Act
		Task Act() => strategy.IsReadyAsync(null!, TestContext.Current.CancellationToken);

		// Assert
		await Assert.ThrowsAsync<ArgumentNullException>(Act);
		Assert.False(invoked);
	}

	/// <summary>Verifies that a <see langword="null"/> probe delegate is rejected by the constructor.</summary>
	[Fact]
	public void Constructor_ThrowsArgumentNullException_WhenProbeIsNull()
	{
		// Act
		static DelegateWaitStrategy Act() => new(null!);

		// Assert
		Assert.Throws<ArgumentNullException>(Act);
	}
}
