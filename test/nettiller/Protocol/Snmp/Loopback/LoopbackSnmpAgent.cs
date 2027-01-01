// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.NetTiller.Protocol.Snmp.Loopback;

/// <summary>
/// An agent on a loopback UDP port that records what it receives and replays scripted datagrams, with the faults of <see cref="Faults"/> applied to them.
/// </summary>
/// <remarks>
/// <para>
/// It knows nothing of SNMP and shares no code with the package, so that a mistake of the client cannot also be a mistake of its test double. Each request is answered with the next entry of the
/// script (<see cref="Enqueue"/>), then by the responder, and otherwise not at all. Replies go to the address the request came from.
/// </para>
/// <para>
/// <see cref="LoopbackDeviceBase.RequestsSeen"/> counts datagrams and <see cref="LoopbackDeviceBase.BytesReceived"/> their bytes. <see cref="LoopbackDeviceBase.Requests"/> holds a printable
/// stand-in of one character per byte; read <see cref="Datagrams"/> for the bytes.
/// </para>
/// </remarks>
internal sealed class LoopbackSnmpAgent : LoopbackDeviceBase, IAsyncDisposable
{
	private readonly Lock _state = new();

	private readonly Socket _socket = Bind();

	// The source of the replies that come from the wrong port.
	private readonly Socket _stranger = Bind();

	private readonly CancellationTokenSource _stop = new();

	private readonly Func<ReadOnlyMemory<byte>, byte[]?>? _responder;

	private readonly TimeProvider _time;

	private readonly List<byte[]> _datagrams = [];

	private readonly Queue<byte[][]> _script = new();

	private readonly List<ITimer> _timers = [];

	private readonly Task _loop;

	private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private Action? _held;

	private int _handled;

	private bool _disposed;

	/// <summary>Initializes an agent that listens at once.</summary>
	/// <param name="responder">Builds the reply to a request that the script has no entry for; it returns <see langword="null"/>, or is <see langword="null"/>, to leave the request unanswered.</param>
	/// <param name="timeProvider">The clock of delayed replies; <see langword="null"/> for the system clock.</param>
	public LoopbackSnmpAgent(Func<ReadOnlyMemory<byte>, byte[]?>? responder = null, TimeProvider? timeProvider = null)
	{
		_responder = responder;
		_time = timeProvider ?? TimeProvider.System;
		EndPoint = (IPEndPoint)_socket.LocalEndPoint!; // a bound socket has one
		_loop = Task.Run(ReceiveAsync);
	}

	/// <summary>Gets the address the agent listens on.</summary>
	public IPEndPoint EndPoint { get; }

	/// <summary>Gets the faults to inject.</summary>
	public AgentFaults Faults { get; } = new();

	/// <summary>Gets a copy of the received datagrams, in the order they arrived.</summary>
	public IReadOnlyList<byte[]> Datagrams
	{
		get
		{
			lock (_state)
			{
				return [.. _datagrams];
			}
		}
	}

	/// <summary>Adds the answer to one more request to the script.</summary>
	/// <param name="replies">The datagrams to send back, in order; none leaves the request unanswered.</param>
	public void Enqueue(params byte[][] replies)
	{
		ArgumentNullException.ThrowIfNull(replies);

		lock (_state)
		{
			_script.Enqueue(replies);
		}
	}

	/// <summary>Waits until the agent has sent, held, scheduled or dropped the replies of a number of requests.</summary>
	/// <param name="count">The number of requests, counted from the start.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the requests have been handled.</returns>
	public async Task WaitForHandledAsync(int count, CancellationToken cancellationToken = default)
	{
		while (true)
		{
			Task changed;
			lock (_state)
			{
				if (_handled >= count)
				{
					return;
				}

				changed = _changed.Task;
			}

			await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Closes the port and discards the replies that were not sent yet.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when the receive loop has ended. It fails with what the responder threw, if it threw.</returns>
	public async ValueTask DisposeAsync()
	{
		lock (_state)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			_held = null;
			foreach (ITimer timer in _timers)
			{
				timer.Dispose();
			}

			_timers.Clear();
		}

		await _stop.CancelAsync().ConfigureAwait(false);
		try
		{
			await _loop.ConfigureAwait(false);
		}
		finally
		{
			_socket.Dispose();
			_stranger.Dispose();
			_stop.Dispose();
		}
	}

	private static Socket Bind()
	{
		Socket socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
		socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		return socket;
	}

	private async Task ReceiveAsync()
	{
		byte[] buffer = new byte[ushort.MaxValue];
		try
		{
			while (true)
			{
				SocketReceiveFromResult result;
				try
				{
					result = await _socket.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), _stop.Token).ConfigureAwait(false);
				}
				catch (SocketException exception) when (exception.SocketErrorCode == SocketError.ConnectionReset)
				{
					// Windows reports on the next receive that an earlier reply reached a closed port.
					continue;
				}

				Answer(buffer[..result.ReceivedBytes], result.RemoteEndPoint);
			}
		}
		catch (OperationCanceledException) when (_stop.IsCancellationRequested)
		{
			// Disposal ends the loop.
		}
		catch (Exception exception)
		{
			// A test that waits for a request must see why none will be handled.
			lock (_state)
			{
				_ = _changed.TrySetException(exception);
			}

			throw;
		}
	}

	private void Answer(byte[] request, EndPoint sender)
	{
		byte[][]? replies;
		lock (_state)
		{
			NoteRequest(string.Create(request.Length, request, static (text, bytes) =>
			{
				for (int i = 0; i < bytes.Length; i++)
				{
					text[i] = char.IsAsciiLetterOrDigit((char)bytes[i]) ? (char)bytes[i] : '.';
				}
			}));
			_datagrams.Add(request);
			_ = _script.TryDequeue(out replies);
		}

		replies ??= _responder?.Invoke(request) is { } answer ? [answer] : [];
		foreach (byte[] reply in replies)
		{
			Reply(reply, sender);
		}

		lock (_state)
		{
			_handled++;
			_changed.SetResult();
			_changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		}
	}

	private void Reply(byte[] reply, EndPoint sender)
	{
		AgentFaults.Fault fault = Faults.Take();
		if (fault.Drop)
		{
			return;
		}

		ReadOnlyMemory<byte> datagram = fault.Garble ? AgentFaults.Garbage : reply;
		if (fault.Length is { } length)
		{
			datagram = datagram[..Math.Min(length, datagram.Length)];
		}

		Socket source = fault.OtherPort ? _stranger : _socket;
		void Send()
		{
			lock (_state)
			{
				// A timer that was already firing may arrive after disposal.
				if (_disposed)
				{
					return;
				}

				_ = source.SendTo(datagram.Span, SocketFlags.None, sender);
				if (fault.Duplicate)
				{
					_ = source.SendTo(datagram.Span, SocketFlags.None, sender);
				}
			}
		}

		lock (_state)
		{
			if (_disposed)
			{
				return;
			}

			if (fault.Swap && _held is null)
			{
				_held = Schedule;
				return;
			}

			Schedule();
			Action? held = _held;
			_held = null;
			held?.Invoke();
		}

		void Schedule()
		{
			if (fault.Delay == TimeSpan.Zero)
			{
				Send();
			}
			else
			{
				_timers.Add(_time.CreateTimer(_ => Send(), null, fault.Delay, Timeout.InfiniteTimeSpan));
			}
		}
	}
}
