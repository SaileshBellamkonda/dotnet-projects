// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Clients;

[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The test calls the synchronous member on purpose.")]
[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests hold the type that the code under test declares.")]
[SuppressMessage("Performance", "CA1861:Avoid constant arrays as arguments", Justification = "Inline expected values keep each test readable.")]
public sealed class RetryStrategyTest
{
	private const int MAX_ATTEMPTS = 3;

	[Fact]
	public async Task DoesNotRetrySuccessfulAction()
	{
		// Given
		int attempts = 0;

		int retries = 0;

		var retryStrategy = new NoDelayRetryStrategy();
		_ = retryStrategy
			.WithMaxAttempts(MAX_ATTEMPTS)
			.WithRetryOn(_ => true)
			.WithOnRetry((_, _, _) => retries++);

		// When
		await retryStrategy.ExecuteAsync(_ =>
			{
				attempts++;
				return Task.CompletedTask;
			}, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(1, attempts);
		Assert.Equal(0, retries);
		Assert.Empty(retryStrategy.Delays);
	}

	[Fact]
	public async Task RetriesFailureWhenRetryConditionMatches()
	{
		// Given
		int attempts = 0;

		var retryStrategy = new NoDelayRetryStrategy();
		_ = retryStrategy
			.WithMaxAttempts(MAX_ATTEMPTS)
			.WithRetryOn(exception => exception is InvalidOperationException);

		// When
		await retryStrategy.ExecuteAsync(_ =>
			{
				attempts++;
				return attempts == 1 ? Task.FromException(new InvalidOperationException()) : Task.CompletedTask;
			}, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(2, attempts);
	}

	[Fact]
	public async Task DoesNotRetryFailureWhenRetryConditionDoesNotMatch()
	{
		// Given
		int attempts = 0;

		var exception = new InvalidOperationException();

		var retryStrategy = new NoDelayRetryStrategy();
		_ = retryStrategy
			.WithMaxAttempts(MAX_ATTEMPTS)
			.WithRetryOn(_ => false);

		// When
		InvalidOperationException actualException = await Assert.ThrowsAsync<InvalidOperationException>(() => retryStrategy.ExecuteAsync(_ =>
			{
				attempts++;
				return Task.FromException(exception);
			}, TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Same(exception, actualException);
		Assert.Equal(1, attempts);
		Assert.Empty(retryStrategy.Delays);
	}

	[Fact]
	public async Task SucceedsOnFinalAttempt()
	{
		// Given
		int attempts = 0;

		var retryAttempts = new List<int>();

		var retryStrategy = new NoDelayRetryStrategy();
		_ = retryStrategy
			.WithMaxAttempts(MAX_ATTEMPTS)
			.WithRetryOn(_ => true)
			.WithOnRetry((attempt, _, _) => retryAttempts.Add(attempt));

		// When
		await retryStrategy.ExecuteAsync(_ =>
			{
				attempts++;
				return attempts < MAX_ATTEMPTS ? Task.FromException(new InvalidOperationException()) : Task.CompletedTask;
			}, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(MAX_ATTEMPTS, attempts);
		Assert.Equal(new[] { 2, 3 }, retryAttempts);
	}

	[Fact]
	public async Task RethrowsFailureAfterMaximumAttempts()
	{
		// Given
		int attempts = 0;

		var exception = new InvalidOperationException();

		var retryStrategy = new NoDelayRetryStrategy();
		_ = retryStrategy
			.WithMaxAttempts(MAX_ATTEMPTS)
			.WithRetryOn(_ => true);

		// When
		InvalidOperationException actualException = await Assert.ThrowsAsync<InvalidOperationException>(() => retryStrategy.ExecuteAsync(_ =>
			{
				attempts++;
				return Task.FromException(exception);
			}, TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Same(exception, actualException);
		Assert.Equal(MAX_ATTEMPTS, attempts);
	}

	[Fact]
	public async Task UsesExponentialBackoffWithBoundedJitter()
	{
		// Given
		var retryStrategy = new NoDelayRetryStrategy();
		_ = retryStrategy
			.WithMaxAttempts(MAX_ATTEMPTS)
			.WithInterval(TimeSpan.FromSeconds(1))
			.WithRetryOn(_ => true);

		// When
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => retryStrategy.ExecuteAsync(_ => Task.FromException(new InvalidOperationException()), TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Collection(retryStrategy.Delays,
			delay => Assert.InRange(delay, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(1250)),
			delay => Assert.InRange(delay, TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(2500)));
	}

	[Fact]
	public async Task DoesNotStartActionWhenAlreadyCanceled()
	{
		// Given
		int attempts = 0;

		using var cts = new CancellationTokenSource();
		cts.Cancel();

		var retryStrategy = new NoDelayRetryStrategy();
		_ = retryStrategy
			.WithMaxAttempts(MAX_ATTEMPTS)
			.WithRetryOn(_ => true);

		// When
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => retryStrategy.ExecuteAsync(_ =>
			{
				attempts++;
				return Task.CompletedTask;
			}, cts.Token))
			.ConfigureAwait(true);

		// Then
		Assert.Equal(0, attempts);
	}

	[Fact]
	public async Task DoesNotRetryCallerCancellation()
	{
		// Given
		int attempts = 0;

		using var cts = new CancellationTokenSource();

		var retryStrategy = new NoDelayRetryStrategy();
		_ = retryStrategy
			.WithMaxAttempts(MAX_ATTEMPTS)
			.WithRetryOn(_ => true);

		// When
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => retryStrategy.ExecuteAsync(_ =>
			{
				attempts++;
				cts.Cancel();
				return Task.FromCanceled(cts.Token);
			}, cts.Token))
			.ConfigureAwait(true);

		// Then
		Assert.Equal(1, attempts);
		Assert.Empty(retryStrategy.Delays);
	}

	[Fact]
	public async Task StopsWhenCanceledDuringDelay()
	{
		// Given
		int attempts = 0;

		using var cts = new CancellationTokenSource();

		var retryStrategy = new NoDelayRetryStrategy(cts);
		_ = retryStrategy
			.WithMaxAttempts(MAX_ATTEMPTS)
			.WithRetryOn(_ => true);

		// When
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => retryStrategy.ExecuteAsync(_ =>
			{
				attempts++;
				return Task.FromException(new InvalidOperationException());
			}, cts.Token))
			.ConfigureAwait(true);

		// Then
		Assert.Equal(1, attempts);
	}

	/// <summary>
	/// A retry strategy that records the requested delays instead of waiting for them.
	/// </summary>
	/// <remarks>
	/// Initializes a new instance of the <see cref="NoDelayRetryStrategy" /> class.
	/// </remarks>
	/// <param name="cts">The cancellation token source to cancel while waiting for the next attempt.</param>
	private sealed class NoDelayRetryStrategy(CancellationTokenSource? cts = null) : RetryStrategy
	{
		private readonly CancellationTokenSource? _cts = cts;

		/// <summary>
		/// Gets the requested delays.
		/// </summary>
		public IList<TimeSpan> Delays { get; }
			= [];

		/// <inheritdoc />
		protected override Task DelayAsync(TimeSpan delay, CancellationToken ct)
		{
			Delays.Add(delay);

			if (_cts == null)
			{
				return Task.CompletedTask;
			}

			_cts.Cancel();
			return Task.FromCanceled(ct);
		}
	}
}
