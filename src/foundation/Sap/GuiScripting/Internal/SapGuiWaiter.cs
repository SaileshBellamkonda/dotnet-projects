// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Polls for conditions with a bounded timeout.
/// </summary>
/// <remarks>
/// <para>
/// Waiting is polling: the caller supplies the probe, the waiter evaluates it at <see cref="SapGuiScriptingOptions.PollInterval"/> until it holds or the timeout elapses. The
/// clock and the delays come from the <see cref="TimeProvider"/>. A timeout raises a <see cref="SapGuiTimeoutException"/>; there is no unbounded wait. A cancellation is observed
/// before each evaluation and ends a delay that is in progress.
/// </para>
/// </remarks>
internal sealed class SapGuiWaiter
{
	private readonly SapGuiScriptingOptions _options;
	private readonly TimeProvider _timeProvider;
	private readonly ILogger _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiWaiter"/> class.
	/// </summary>
	/// <param name="options">The options that supply the default timeout and the poll interval.</param>
	/// <param name="timeProvider">The clock.</param>
	/// <param name="logger">The logger.</param>
	internal SapGuiWaiter(SapGuiScriptingOptions options, TimeProvider timeProvider, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(logger);

		_options = options;
		_timeProvider = timeProvider;
		_logger = logger;
	}

	/// <summary>
	/// Waits until a condition holds.
	/// </summary>
	/// <param name="condition">The probe; it is evaluated at least once.</param>
	/// <param name="timeout">The longest time to wait, or <see langword="null"/> for the default timeout.</param>
	/// <param name="description">A description of the awaited condition, used in the timeout message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting.</param>
	/// <exception cref="SapGuiTimeoutException">The condition did not hold within the timeout.</exception>
	/// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was canceled.</exception>
	internal void Until(Func<bool> condition, TimeSpan? timeout, string description, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(condition);

		TimeSpan limit = timeout ?? _options.DefaultTimeout;
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(limit, TimeSpan.Zero, nameof(timeout));

		long start = _timeProvider.GetTimestamp();
		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (condition())
			{
				return;
			}

			TimeSpan elapsed = _timeProvider.GetElapsedTime(start);
			if (elapsed >= limit)
			{
				SapGuiLog.WaitTimedOut(_logger, description, limit);
				throw new SapGuiTimeoutException(string.Create(CultureInfo.InvariantCulture, $"Timed out after {limit} waiting for {description}."))
				{
					Condition = description,
					Timeout = limit,
				};
			}

			_timeProvider.Sleep(TimeSpan.FromTicks(Math.Min(_options.PollInterval.Ticks, (limit - elapsed).Ticks)), cancellationToken);
		}
	}

	/// <summary>
	/// Waits until a probe returns a value.
	/// </summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="probe">The probe; it returns <see langword="null"/> while the value is not available.</param>
	/// <param name="timeout">The longest time to wait, or <see langword="null"/> for the default timeout.</param>
	/// <param name="description">A description of the awaited condition, used in the timeout message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting.</param>
	/// <returns>The first value that the probe returned.</returns>
	/// <exception cref="SapGuiTimeoutException">The probe returned no value within the timeout.</exception>
	/// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was canceled.</exception>
	internal T For<T>(Func<T?> probe, TimeSpan? timeout, string description, CancellationToken cancellationToken = default)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(probe);

		T? result = null;
		Until(() => (result = probe()) is not null, timeout, description, cancellationToken);
		return result!;
	}
}
