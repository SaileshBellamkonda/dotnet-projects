// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Negotiation;

namespace GoldBull.Ssh.Protocol.Transport;

// When keys are exchanged again, and how long an exchange may take.
// Specification: RFC 4253 section 9; RFC 4344 sections 3.1 and 3.2; RFC 8308 section 3.2.1.
public sealed partial class SshTransport
{
	// A peer's exchange after less data than this counts as started back to back.
	private const long BACK_TO_BACK_BYTES = 1024 * 1024;

	// Guards the running exchange, so that finishing one never waits for a write.
	private readonly Lock _state = new();
	private readonly ITimer _interval;
	private readonly ITimer _deadline;

	// When the peer started its latest exchanges; only the reading flow uses it.
	private readonly Queue<long> _peerExchanges = new();

	private SshKeyUsage? _sentUsage;
	private SshKeyUsage? _receivedUsage;
	private long _sinceExchange;
	private volatile bool _rekeyWanted;

	/// <summary>Exchanges the keys again. A call during an exchange joins it.</summary>
	/// <remarks>Right after connecting with <c>delay-compression</c> offered, the exchange waits for authentication.</remarks>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the new keys are in use in both directions.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the connection ends first.</exception>
	public async ValueTask RequestKeyExchangeAsync(CancellationToken cancellationToken = default)
	{
		Task<bool> done;

		try
		{
			while (true)
			{
				Task trigger;
				await _sending.WaitAsync(cancellationToken).ConfigureAwait(false);

				try
				{
					ThrowIfEnded();

					if (_trigger is null)
					{
						done = (await WriteKexInitAsync().ConfigureAwait(false)).Done;

						break;
					}

					trigger = _trigger.Task;
				}
				finally
				{
					_sending.Release();
				}

				await Task.WhenAny(trigger, Closed).WaitAsync(cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
		{
			await EndAsync(exception).ConfigureAwait(false);

			throw Ended();
		}

		if (!await done.WaitAsync(cancellationToken).ConfigureAwait(false))
		{
			throw Ended();
		}
	}

	/// <summary>
	/// Sends this side's KEXINIT, unless the current exchange already has one, and holds back what the layers above send.
	/// The caller holds the sending lock.
	/// </summary>
	private async ValueTask<(byte[] Init, Task<bool> Done)> WriteKexInitAsync(SshKeyExchangeInit? offer = null, byte[]? guessed = null)
	{
		byte[] payload;
		Task<bool> done;

		lock (_state)
		{
			if (_exchange is not null)
			{
				return (_ownInit!, _exchange.Task);
			}

			payload = (offer ?? Offer()).ToPayload();
			_exchange = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			_ownInit = payload;
			done = _exchange.Task;
			_interval.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

			// The first exchange is inside the time of the handshake.
			if (!SessionId.IsEmpty)
			{
				_deadline.Change(_options.Limits.ReExchangeTimeout, Timeout.InfiniteTimeSpan);
			}
		}

		if (!SessionId.IsEmpty)
		{
			SshTransportLog.RekeyStarted(_options.Logger);
			StartRekeyTrace();
		}

		_held = true;
		_rekeyWanted = false;
		await WriteAsync(payload).ConfigureAwait(false);

		if (guessed is not null)
		{
			await WriteAsync(guessed).ConfigureAwait(false);
		}

		return (payload, done);
	}

	private void CompleteExchange()
	{
		Interlocked.Exchange(ref _sinceExchange, 0);
		_rekeyWanted = false;
		StopRekeyTrace(failure: null);

		lock (_state)
		{
			_deadline.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
			_interval.Change(_options.Limits.ReExchangeInterval, Timeout.InfiniteTimeSpan);
			_exchange?.TrySetResult(true);
			_exchange = null;
			_ownInit = null;
		}

		// A server's success may have waited for this, and writing it must not hold up the reading flow.
		if (IsServer && !_authenticated)
		{
			_ = CatchUpAsync();
		}
	}

	/// <summary>Starts an exchange that a limit asks for, where one may start. The caller holds the sending lock.</summary>
	private async ValueTask StartDueExchangeLockedAsync()
	{
		if (_trigger is null && !SessionId.IsEmpty && (_rekeyWanted || _sentUsage is { IsRekeyDue: true }) && Volatile.Read(ref _exchange) is null)
		{
			await WriteKexInitAsync().ConfigureAwait(false);
		}
	}

	/// <summary>Sends what may go out by now and starts an exchange that is due, apart from the flow that noticed it.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes this task, so whatever stops it ends the connection.")]
	private async Task CatchUpAsync()
	{
		try
		{
			await _sending.WaitAsync(_lifetime.Token).ConfigureAwait(false);

			try
			{
				ResumeSending();
				await StartDueExchangeLockedAsync().ConfigureAwait(false);
			}
			finally
			{
				_sending.Release();
			}
		}
		catch (Exception exception)
		{
			await EndAsync(exception).ConfigureAwait(false);
		}
	}

	/// <summary>Asks for an exchange once the keys of the receiving direction are used up.</summary>
	private void StartDueExchangeForReceived()
	{
		if (_receivedUsage is { IsRekeyDue: true } && !_rekeyWanted && Volatile.Read(ref _exchange) is null)
		{
			// Apart from the reading flow, which must not wait for a write.
			_rekeyWanted = true;
			_ = CatchUpAsync();
		}
	}

	private ITimer CreateTimer(Action<SshTransport> elapsed) =>
		_options.TimeProvider.CreateTimer(_ => elapsed(this), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

	private void OnIntervalElapsed()
	{
		_rekeyWanted = true;
		_ = CatchUpAsync();
	}

	private void OnDeadlineElapsed()
	{
		if (Volatile.Read(ref _exchange) is not null)
		{
			_ = EndAsync(new SshDisconnectedException("The key exchange did not finish in time.")
			{
				DisconnectReason = SshDisconnectReason.KeyExchangeFailed,
				Disconnect = new SshDisconnect { Reason = SshDisconnectReason.KeyExchangeFailed, SentByPeer = false },
			}).AsTask();
		}
	}

	/// <summary>Refuses a peer that keeps starting exchanges, each of which costs this side processor time.</summary>
	private void LimitPeerExchange()
	{
		if (Volatile.Read(ref _exchange) is not null || Interlocked.Read(ref _sinceExchange) >= BACK_TO_BACK_BYTES)
		{
			return;
		}

		long now = _options.TimeProvider.GetTimestamp();

		while (_peerExchanges.TryPeek(out long earlier) && _options.TimeProvider.GetElapsedTime(earlier, now) >= TimeSpan.FromMinutes(1))
		{
			_peerExchanges.Dequeue();
		}

		if (_peerExchanges.Count >= _options.Limits.MaximumPeerReExchangesPerMinute)
		{
			throw ExchangeFailed("The peer started too many key exchanges.");
		}

		_peerExchanges.Enqueue(now);
	}
}
