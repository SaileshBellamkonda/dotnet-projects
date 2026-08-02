// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Cli;

/// <summary>
/// Provides a <see cref="CancellationToken"/> that is cancelled when the process receives a shutdown signal
/// from <see cref="Console.CancelKeyPress"/> (Ctrl+C / Ctrl+Break) or <see cref="AppDomain.ProcessExit"/>.
/// </summary>
/// <remarks>
/// <para>
/// Instantiate this class at the start of a console application's entry point and pass <see cref="Token"/>
/// to long-running operations. Disposal cancels the token if it has not been cancelled already and
/// detaches all event handlers.
/// </para>
/// <para>
/// On the first <see cref="Console.CancelKeyPress"/>, <see cref="ConsoleCancelEventArgs.Cancel"/> is set to
/// <see langword="true"/> so the process is not terminated immediately, allowing graceful shutdown via the
/// cancellation token. A further press, once cancellation was requested, is left to the default behaviour and
/// ends the process, so a shutdown that hangs can still be stopped.
/// </para>
/// </remarks>
public sealed class ConsoleAppCancellationTokenSource : IDisposable
{
	/// <summary>The underlying token source used to issue the cancellation signal.</summary>
	private readonly CancellationTokenSource _cancellationTokenSource;

	/// <summary>Registration that detaches shutdown event handlers once the token is cancelled.</summary>
	private readonly CancellationTokenRegistration _cancellationTokenRegistration;

	/// <summary><see langword="true"/> once <see cref="Dispose()"/> has been called.</summary>
	private bool _disposedValue;

	/// <summary>
	/// Initializes a new <see cref="ConsoleAppCancellationTokenSource"/>, subscribing to
	/// <see cref="Console.CancelKeyPress"/> and <see cref="AppDomain.ProcessExit"/> signals.
	/// </summary>
	public ConsoleAppCancellationTokenSource()
	{
		_cancellationTokenSource = new();

		Console.CancelKeyPress += Console_CancelKeyPress;
		AppDomain.CurrentDomain.ProcessExit += CurrentDomain_ProcessExit;

		Token = _cancellationTokenSource.Token;

		_cancellationTokenRegistration = Token.Register(() =>
		{
			AppDomain.CurrentDomain.ProcessExit -= CurrentDomain_ProcessExit;
			Console.CancelKeyPress -= Console_CancelKeyPress;
		});
	}

	/// <summary>Gets the <see cref="CancellationToken"/> that is cancelled on process shutdown or Ctrl+C.</summary>
	/// <value>A <see cref="CancellationToken"/> linked to the lifecycle of this instance.</value>
	public CancellationToken Token { get; }

	/// <summary>
	/// Handles <see cref="AppDomain.ProcessExit"/>; requests cancellation if not already cancelled or disposed.
	/// </summary>
	/// <param name="sender">The event source (unused).</param>
	/// <param name="e">Event data (unused).</param>
	private void CurrentDomain_ProcessExit(object? sender, EventArgs e)
	{
		if (_disposedValue || _cancellationTokenSource.IsCancellationRequested)
		{
			return;
		}

		_cancellationTokenSource.Cancel();
	}

	/// <summary>
	/// Handles <see cref="Console.CancelKeyPress"/>; the first time, suppresses process termination and requests cancellation.
	/// </summary>
	/// <param name="sender">The event source (unused).</param>
	/// <param name="e">Event data; <see cref="ConsoleCancelEventArgs.Cancel"/> is set to <see langword="true"/> to prevent immediate exit, unless cancellation was already requested.</param>
	private void Console_CancelKeyPress(object? sender, ConsoleCancelEventArgs e)
	{
		if (_disposedValue || _cancellationTokenSource.IsCancellationRequested)
		{
			// A press after cancellation was requested ends the process.
			return;
		}

		e.Cancel = true;
		_cancellationTokenSource.Cancel();
	}

	/// <summary>
	/// Cancels the token (if not already cancelled), detaches event handlers, and releases all resources.
	/// </summary>
	public void Dispose()
	{
		if (_disposedValue)
		{
			return;
		}

		if (!_cancellationTokenSource.IsCancellationRequested)
		{
			_cancellationTokenSource.Cancel();
		}

		_cancellationTokenRegistration.Dispose();
		_cancellationTokenSource.Dispose();
		_disposedValue = true;
	}
}
