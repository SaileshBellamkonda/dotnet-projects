// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// The far end of a session: a shell that prints the login text and the prompt when the session opens, and answers every line it is written with the echo of the line, the reply of the device to the two commands that the detection asks, and the prompt.
/// </summary>
/// <remarks>
/// A wait that ends without data moves the <see cref="SteppedClock"/> by the length of the wait, so the quiet period and the timeouts of the detector pass at once. The shell never closes the channel, and it keeps every line it is written (<see cref="Written"/>),
/// so that a test can say which commands the detector sent and which it did not.
/// </remarks>
/// <param name="clock">The clock that a wait moves.</param>
/// <param name="device">The device that the shell plays.</param>
internal sealed class ScriptedShell(SteppedClock clock, ShellDevice device) : IDeviceTransport
{
	private static readonly TimeSpan _fuse = TimeSpan.FromHours(6);

	private readonly StringBuilder _pending = new StringBuilder().Append(device.Banner).Append(device.Prompt);

	private readonly List<string> _written = [];

	private bool _disposed;

	/// <inheritdoc/>
	public bool IsAlive => !_disposed;

	/// <summary>Gets the lines that the session wrote to the shell, in order, each without its line break.</summary>
	/// <value>Every line written so far, those of the login included if the session wrote any.</value>
	internal IReadOnlyList<string> Written => _written;

	/// <inheritdoc/>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(data);
		cancellationToken.ThrowIfCancellationRequested();
		ObjectDisposedException.ThrowIf(_disposed, this);

		string command = data.TrimEnd('\r', '\n');
		_written.Add(command);
		string output = command switch
		{
			"uname -a" => device.UnameReply,
			"show version" => device.VersionReply,
			_ => string.Empty,
		};
		_ = _pending.Append(command).Append("\r\n");
		if (output.Length > 0)
		{
			_ = _pending.Append(output).Append("\r\n");
		}

		_ = _pending.Append(device.Prompt);
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public string ReadAvailable()
	{
		string text = _pending.ToString();
		_ = _pending.Clear();
		return text;
	}

	/// <inheritdoc/>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (_pending.Length > 0)
		{
			return ValueTask.FromResult(true);
		}

		clock.Advance(timeout < TimeSpan.Zero ? TimeSpan.FromHours(1) : timeout);
		return clock.Elapsed > _fuse
			? throw new InvalidOperationException("The scripted time ran past the fuse limit: a wait loop is not ending.")
			: ValueTask.FromResult(false);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		_disposed = true;
		return ValueTask.CompletedTask;
	}
}
