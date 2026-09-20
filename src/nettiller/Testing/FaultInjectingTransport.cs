// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A transport that passes everything through to the transport it wraps and puts the faults of a <see cref="FaultPlan"/> into the conversation: a connection that drops, an answer that comes late, a flood in place of an answer, a prompt that arrives in pieces, and a shell that asks for a new password.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a fault touches.</b> A write is matched on its line (without its line ending) against the faults of the description. The wrapped transport gets the write, except after a drop before it, and its answer, which every transport of this package makes readable by the time the write returns,
/// is then changed by the fault: withheld (a drop after the write), held back on the manual clock (a delay), replaced (a flood), or cut in two (a split prompt). Text that the wrapped transport makes readable at any other time, such as the banner it shows when the connection opens,
/// passes through unchanged and in order behind the text that is still held back; the one exception is the fault that replaces the first text of the device, the expired password, after which the device says nothing more.
/// </para>
/// <para>
/// <b>Time.</b> Held-back text is released on the <see cref="ManualTimeProvider"/> that the transport was given. Nothing sleeps and no timer is armed: <see cref="WaitForDataAsync"/> advances the manual clock itself to the moment the next text is released when that comes within the timeout, and by the whole timeout
/// when it comes later, so the session sees the wait it asked for, and the test pays no time for it. Text that is held back is also released by the clock alone: a test that advances the clock reads it with <see cref="ReadAvailable"/>.
/// </para>
/// <para>
/// <b>A dropped connection.</b> After a drop the transport reports itself closed, every write fails with a <see cref="DeviceConnectionException"/> whose message is fixed, no more text is made readable (what was held back before the drop is still released) and a wait answers <see langword="false"/> at once. The wrapped transport is
/// not closed: the drop is a fault of the connection as the session sees it, and the device, which is the wrapped transport's, goes on as it was.
/// </para>
/// <para>
/// <b>What it forwards.</b> <see cref="Abort"/> reaches the wrapped transport when that one can be aborted and does nothing when it cannot, as the session treats a transport that cannot be aborted; <see cref="ConnectionDetails"/> are the ones the wrapped transport learned, or empty ones when it has none.
/// Disposing the transport disposes the wrapped transport, once.
/// </para>
/// <para>
/// <b>One reader and one writer.</b> Like the transports it wraps, it may be driven by one reader and one writer at the same time. The text that is held back and the flags of the transport are guarded by one lock, which is never held while the wrapped transport is written to or waited on,
/// so a read, a wait and a write cannot corrupt each other or block each other for more than the moment they take. What the lock cannot give is that a fault is applied to the answer before a reader sees it: the fault is applied after the write returns, to the text that is readable then, so
/// a reader that overlaps the write and takes the answer in between reads it unchanged. A test that needs the fault to be certain drives the transport from one thread, as a session does.
/// </para>
/// <para>
/// <b>What a fault can reach.</b> The faults act on the text that the wrapped transport has made readable when a write returns. A wrapped transport that answers later (a carrier that decodes the answer on another thread, such as the SSH and Telnet transports) gets no <see cref="FaultPlan.Delay"/>,
/// <see cref="FaultPlan.SplitPrompt"/> or flood for text that arrives after the write returned: that text passes through unchanged. A drop before or after a write, and the expired password, do not depend on when the answer arrives.
/// </para>
/// <para>
/// <b>What it hides.</b> The transport offers the transport, abort and connection-details interfaces and no other. A capability that a protocol package reaches through an interface of its own transport (the SSH package asks the transport of a session for its connection, which carries the exec and
/// SFTP channels of file transfer) is not offered by a faulted transport.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// await using FaultInjectingTransport transport = new(device.Attach(clock), FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(3)), clock);
/// </code>
/// </example>
public sealed class FaultInjectingTransport : IDeviceTransport, IAbortableTransport, IDeviceConnectionDetailsSource
{
	private const string DROPPED = "The connection was dropped by an injected fault.";

	private readonly IDeviceTransport _inner;

	private readonly FaultPlan _faults;

	private readonly ManualTimeProvider _time;

	// The text that is held back, oldest first, each with the moment of the manual clock at which it is released. Text is released in the order it was held: only the first entry is looked at, so an entry that is due earlier than the one before it waits behind it.
	private readonly Queue<(TimeSpan Due, string Text)> _held = new();

	// Guards _held, _spoke and _silent, and the reads of the wrapped transport that fill them. It is never held across an await, a write or a wait of the wrapped transport, or a move of the manual clock.
	private readonly Lock _gate = new();

	private volatile bool _dropped;

	private bool _spoke;

	private bool _silent;

	private int _disposed;

	/// <summary>Initializes a new instance of the <see cref="FaultInjectingTransport"/> class.</summary>
	/// <param name="inner">The transport to wrap. This transport disposes it when it is disposed.</param>
	/// <param name="faults">The faults to put into the conversation.</param>
	/// <param name="time">The manual clock on which the held-back text is released; a wait that falls in a delay advances it.</param>
	/// <exception cref="ArgumentNullException"><paramref name="inner"/>, <paramref name="faults"/> or <paramref name="time"/> is <see langword="null"/>.</exception>
	public FaultInjectingTransport(IDeviceTransport inner, FaultPlan faults, ManualTimeProvider time)
	{
		ArgumentNullException.ThrowIfNull(inner);
		ArgumentNullException.ThrowIfNull(faults);
		ArgumentNullException.ThrowIfNull(time);

		_inner = inner;
		_faults = faults;
		_time = time;
	}

	/// <inheritdoc/>
	public bool IsAlive => !_dropped && _inner.IsAlive;

	/// <summary>Gets what the wrapped transport learned about the device while it connected.</summary>
	/// <value>The details of the wrapped transport when it offers them; otherwise details with no member set.</value>
	public DeviceConnectionDetails ConnectionDetails => _inner is IDeviceConnectionDetailsSource source ? source.ConnectionDetails : new DeviceConnectionDetails();

	/// <summary>Starts tearing the connection of the wrapped transport down and returns at once.</summary>
	/// <remarks>Does nothing when the wrapped transport cannot be aborted.</remarks>
	public void Abort() => (_inner as IAbortableTransport)?.Abort();

	/// <inheritdoc/>
	/// <exception cref="DeviceConnectionException">The connection was dropped by a fault, before this write or by an earlier one; the message is fixed and the wrapped transport got nothing.</exception>
	public async ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(data);

		FaultPlan.Rule? fault;
		lock (_gate)
		{
			if (_dropped)
			{
				throw new DeviceConnectionException(DROPPED);
			}

			// Whatever the device said before this line is delivered as it came, ahead of the answer to the line.
			Collect();
			fault = _faults.Match(data.TrimEnd('\r', '\n'));
			if (fault is { Kind: FaultPlan.FaultKind.DropBefore })
			{
				_dropped = true;
				throw new DeviceConnectionException(DROPPED);
			}
		}

		await _inner.WriteAsync(data, cancellationToken).ConfigureAwait(false);
		if (fault is { } rule)
		{
			lock (_gate)
			{
				Change(rule);
			}
		}
	}

	/// <inheritdoc/>
	public string ReadAvailable()
	{
		lock (_gate)
		{
			Collect();
			StringBuilder text = new();
			while (IsDue())
			{
				_ = text.Append(_held.Dequeue().Text);
			}

			return text.ToString();
		}
	}

	/// <inheritdoc/>
	public async ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		TimeSpan advance = TimeSpan.Zero;
		bool arrives = false;
		bool held = false;
		lock (_gate)
		{
			Collect();
			if (IsDue())
			{
				return true;
			}

			if (_held.Count > 0)
			{
				// Nothing is released yet: the wait runs on the manual clock to the moment the next text is, or to its own end when that comes first.
				TimeSpan left = _held.Peek().Due - _time.Elapsed;
				arrives = timeout < TimeSpan.Zero || left <= timeout;
				advance = arrives ? left : timeout;
				held = true;
			}
		}

		if (held)
		{
			// The clock moves outside the lock: it runs the timers that are due, which are the code of the test.
			_time.Advance(advance);
			return arrives;
		}

		if (_dropped || !await _inner.WaitForDataAsync(timeout, cancellationToken).ConfigureAwait(false))
		{
			return false;
		}

		lock (_gate)
		{
			Collect();
			return IsDue();
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 1)
		{
			return;
		}

		await _inner.DisposeAsync().ConfigureAwait(false);
	}

	private static string Repeated(string unit, int characters) => string.Concat(Enumerable.Repeat(unit, (characters + unit.Length - 1) / unit.Length));

	private bool IsDue() => _held.TryPeek(out (TimeSpan Due, string Text) next) && next.Due <= _time.Elapsed;

	// Takes what the wrapped transport has made readable and holds it for delivery now, behind whatever is still held. Nothing is taken after a drop.
	private void Collect()
	{
		if (!_dropped)
		{
			Hold(TakeFromDevice(), _time.Elapsed);
		}
	}

	// What the wrapped transport has made readable. The first text of the device is the one that an expired password replaces, and the program that asks for the new password answers nothing that the session writes, so the text that follows is discarded.
	private string TakeFromDevice()
	{
		string text = _inner.ReadAvailable();
		if (text.Length == 0)
		{
			return text;
		}

		if (_spoke)
		{
			return _silent ? string.Empty : text;
		}

		_spoke = true;
		if (_faults.ExpiredPasswordOutput is not { } question)
		{
			return text;
		}

		_silent = true;
		return question;
	}

	// The answer to the line of a fault: the text that the wrapped transport made readable when the write returned, which the fault withholds, holds back, replaces or cuts in two.
	private void Change(FaultPlan.Rule rule)
	{
		string answer = TakeFromDevice();
		TimeSpan now = _time.Elapsed;
		switch (rule.Kind)
		{
			case FaultPlan.FaultKind.DropAfter:
				_dropped = true;
				break;
			case FaultPlan.FaultKind.Delay:
				Hold(answer, now + rule.Time);
				break;
			case FaultPlan.FaultKind.FloodGarbage:
				Hold(Repeated(FaultPlan.GARBAGE_LINE, rule.Size), now);
				break;
			case FaultPlan.FaultKind.FloodAnsi:
				Hold(Repeated(FaultPlan.ESCAPE_SEQUENCE, rule.Size), now);
				break;
			default:
				// The drop before the write was handled before the line was sent, so the one kind that is left is the split prompt.
				int cut = Math.Max(0, answer.Length - rule.Size);
				Hold(answer[..cut], now);
				Hold(answer[cut..], now + rule.Time);
				break;
		}
	}

	private void Hold(string text, TimeSpan due)
	{
		if (text.Length == 0)
		{
			return;
		}

		_held.Enqueue((due, text));
	}
}
