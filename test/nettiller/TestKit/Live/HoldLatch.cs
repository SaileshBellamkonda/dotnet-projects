// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// Holds one command of a scripted device until the test lets it go: the device receives the line, tells the test it arrived, and does not answer until released. It keeps a
/// device session (and with it the device's concurrency slot) busy for exactly as long as a test needs, without a sleep.
/// </summary>
/// <remarks>
/// <see cref="Stall"/> is called by the server's pump for every line; for the held command it blocks the pump thread until <see cref="Release"/> (or a 30 second cap), then
/// returns <see langword="false"/> so that the device answers the line normally. Dispose the server before the latch.
/// </remarks>
internal sealed class HoldLatch : IDisposable
{
	private static readonly TimeSpan _cap = TimeSpan.FromSeconds(30);

	private readonly string _command;

	private readonly ManualResetEventSlim _entered = new(initialState: false);

	private readonly ManualResetEventSlim _released = new(initialState: false);

	/// <summary>Initializes a new instance of the <see cref="HoldLatch"/> class.</summary>
	/// <param name="command">The command to hold, as typed.</param>
	public HoldLatch(string command)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(command);

		_command = command;
	}

	/// <summary>Gets a value that is <see langword="true"/> once the device has received the held command.</summary>
	public bool Entered => _entered.IsSet;

	/// <summary>Gets the server options that hold the command.</summary>
	public ScriptedServerOptions ServerOptions => new() { Stall = Stall };

	/// <summary>Lets the held command through.</summary>
	public void Release() => _released.Set();

	/// <inheritdoc/>
	public void Dispose()
	{
		_released.Set();
		_entered.Dispose();
		_released.Dispose();
	}

	private bool Stall(string line)
	{
		// The server hands over the line with its terminator.
		if (string.Equals(line.TrimEnd('\r', '\n'), _command, StringComparison.Ordinal))
		{
			_entered.Set();
			_ = _released.Wait(_cap);
		}

		return false;
	}
}
