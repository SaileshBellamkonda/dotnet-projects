// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Chaos;

/// <summary>
/// The transport factory that stands in front of the factory of the fake-device protocol and hands every session a <see cref="GatedTransport"/>, and the place where a test says which write holds a session and waits until a session is held.
/// </summary>
/// <remarks>
/// A test arms one line with <see cref="Arm"/>: the next time any connection writes exactly that line, that connection holds, which is the moment a test acts on a call that is still running. <see cref="Entered"/> completes when the session has blocked in its wait, and
/// <see cref="Release"/> lets it go on. The arming is used once; a second hold needs a second <see cref="Arm"/>.
/// </remarks>
internal sealed class DeviceGates : IDeviceTransportFactory
{
	private readonly Lock _sync = new();

	private readonly List<GatedTransport> _transports = [];

	private IDeviceTransportFactory? _inner;

	private string? _armed;

	private GatedTransport? _held;

	private TaskCompletionSource _entered = Signal();

	private (string Line, string Padding, int Pieces, TimeSpan Interval)? _trickle;

	/// <inheritdoc/>
	public string Name => Inner.Name;

	/// <summary>Gets a task that completes when a session blocked in its wait on a held connection.</summary>
	/// <value>The task of the last <see cref="Arm"/>.</value>
	internal Task Entered
	{
		get
		{
			lock (_sync)
			{
				return _entered.Task;
			}
		}
	}

	/// <summary>Gets or sets what runs after a connection wrote a line and the device answered it, with the line: the place where a scenario starts a timer of the manual clock at the moment of a write.</summary>
	/// <value>The action, or <see langword="null"/> for none.</value>
	internal Action<string>? AfterWrite { get; set; }

	/// <summary>Gets the transports that were created, in the order the sessions opened them.</summary>
	/// <value>One transport for each connection so far.</value>
	internal IReadOnlyList<GatedTransport> Transports
	{
		get
		{
			lock (_sync)
			{
				return [.. _transports];
			}
		}
	}

	private IDeviceTransportFactory Inner => _inner ?? throw new InvalidOperationException("The gates stand in front of no factory yet.");

	/// <summary>Puts the gates in front of the factory that the protocol registered.</summary>
	/// <param name="inner">The factory of the protocol.</param>
	internal void StandInFrontOf(IDeviceTransportFactory inner) => _inner = inner;

	/// <summary>Arms a line: the next write of exactly that line, on any connection, holds that connection after the device has answered it.</summary>
	/// <param name="line">The line, without its line ending.</param>
	internal void Arm(string line)
	{
		lock (_sync)
		{
			_armed = line;
			_entered = Signal();
		}
	}

	/// <summary>
	/// Makes the answer to the next write of a line trickle in: the answer without its last character is readable at once, then a piece of padding becomes readable at each interval of the manual clock, and the last character of the answer comes after the last piece. The trickle is used once.
	/// </summary>
	/// <param name="line">The line, without its line ending.</param>
	/// <param name="padding">The text of each piece.</param>
	/// <param name="pieces">How many pieces of padding come before the last character.</param>
	/// <param name="interval">The time between two pieces, counted from the write.</param>
	internal void Trickle(string line, string padding, int pieces, TimeSpan interval)
	{
		lock (_sync)
		{
			_trickle = (line, padding, pieces, interval);
		}
	}

	/// <summary>Lets the held connection go on.</summary>
	/// <exception cref="InvalidOperationException">No connection is held.</exception>
	internal void Release() => (_held ?? throw new InvalidOperationException("No connection is held.")).Release();

	/// <summary>Lets every connection that is held go on, and does nothing for the others: a scenario that ended early calls it so that no call stays blocked while its container is disposed.</summary>
	internal void ReleaseAll()
	{
		foreach (GatedTransport transport in Transports)
		{
			transport.Release();
		}
	}

	/// <inheritdoc/>
	public async ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		IDeviceTransport transport = await Inner.CreateAsync(request, cancellationToken);
		GatedTransport gated = new(transport, this, (ManualTimeProvider)request.TimeProvider);
		lock (_sync)
		{
			_transports.Add(gated);
		}

		return gated;
	}

	/// <summary>Asks whether a write holds its connection; the transport calls it after the device answered the write.</summary>
	/// <param name="line">The line that was written, without its line ending.</param>
	/// <param name="connection">The connection that wrote it.</param>
	/// <returns><see langword="true"/> when the line was armed, which disarms it.</returns>
	internal bool Holds(string line, GatedTransport connection)
	{
		lock (_sync)
		{
			if (!string.Equals(_armed, line, StringComparison.Ordinal))
			{
				return false;
			}

			_armed = null;
			_held = connection;
			return true;
		}
	}

	/// <summary>Asks whether the answer to a write trickles in; the transport calls it after the device answered the write.</summary>
	/// <param name="line">The line that was written, without its line ending.</param>
	/// <returns>The pieces of the trickle, which is then used up, or <see langword="null"/> when the line was not set up for one.</returns>
	internal (string Padding, int Pieces, TimeSpan Interval)? TrickleOf(string line)
	{
		lock (_sync)
		{
			if (_trickle is not { } trickle || !string.Equals(trickle.Line, line, StringComparison.Ordinal))
			{
				return null;
			}

			_trickle = null;
			return (trickle.Padding, trickle.Pieces, trickle.Interval);
		}
	}

	/// <summary>Reports that a session blocked in its wait on the held connection.</summary>
	internal void SignalEntered()
	{
		lock (_sync)
		{
			_ = _entered.TrySetResult();
		}
	}

	private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
