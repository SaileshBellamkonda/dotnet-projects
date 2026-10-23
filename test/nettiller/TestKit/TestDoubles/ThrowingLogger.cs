// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// An <see cref="ILogger"/> that throws a fault of the test from <see cref="Log{TState}"/> and, when asked, from <see cref="IsEnabled"/>, from the moment the test arms it until it has thrown the number of faults that the test allowed, so a test
/// can open a session with a working logger and break the logger for the one call under test. It counts the faults it threw, so a test can show that the logger was reached.
/// </summary>
internal sealed class ThrowingLogger : ILogger
{
	private readonly Func<Exception> _fault;

	private readonly bool _throwFromIsEnabled;

	private int _armed;

	private int _faults;

	private int _limit;

	/// <summary>Initializes a new instance of the <see cref="ThrowingLogger"/> class.</summary>
	/// <param name="fault">Makes the exception that every member throws once the logger is armed.</param>
	/// <param name="throwFromIsEnabled">Whether <see cref="IsEnabled"/> throws as well; when it does not, it answers <see langword="true"/>.</param>
	public ThrowingLogger(Func<Exception> fault, bool throwFromIsEnabled)
	{
		ArgumentNullException.ThrowIfNull(fault);

		_fault = fault;
		_throwFromIsEnabled = throwFromIsEnabled;
	}

	/// <summary>Gets how many faults the logger threw.</summary>
	public int Faults => Volatile.Read(ref _faults);

	/// <summary>Makes the later calls throw, until the number of faults that is allowed has been thrown.</summary>
	/// <param name="faults">How many faults the logger throws from now on; every later call throws when it is not given.</param>
	public void Arm(int faults = int.MaxValue)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(faults);

		int taken = Volatile.Read(ref _faults);
		Volatile.Write(ref _limit, faults > int.MaxValue - taken ? int.MaxValue : taken + faults);
		Volatile.Write(ref _armed, 1);
	}

	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel)
	{
		if (_throwFromIsEnabled && MustFault())
		{
			_ = Interlocked.Increment(ref _faults);
			throw _fault();
		}

		return true;
	}

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		if (MustFault())
		{
			_ = Interlocked.Increment(ref _faults);
			throw _fault();
		}
	}

	private bool MustFault() => Volatile.Read(ref _armed) == 1 && Volatile.Read(ref _faults) < Volatile.Read(ref _limit);
}
