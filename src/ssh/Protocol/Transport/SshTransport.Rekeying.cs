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
	// Gap TRN-G42.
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

	// When the running exchange started; guarded like the exchange itself.
	private long _exchangeStarted;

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
				await EnterSendingAsync(cancellationToken).ConfigureAwait(false);

				try
				{
					ThrowIfEnded();

					if (_trigger is null)
					{
						done = await WriteKexInitAsync(_lifetime.Token).ConfigureAwait(false);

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

	/// <summary>Sends this side's KEXINIT, unless the current exchange has one. The caller holds the sending lock.</summary>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the task of the exchange.</returns>
	private async ValueTask<Task<bool>> WriteKexInitAsync(CancellationToken cancellationToken)
	{
		(byte[] payload, Task<bool> done, bool claimed) = ClaimExchange(offer: null);

		if (claimed)
		{
			await WriteClaimedKexInitAsync(payload, guessed: null, cancellationToken).ConfigureAwait(false);
		}

		return done;
	}

	/// <summary>Queues this side's KEXINIT, unless the current exchange has one. For the reading flow.</summary>
	/// <param name="offer">What to offer, or <see langword="null"/> for the usual offer.</param>
	/// <param name="guessed">A guessed first message of the method, sent right after the KEXINIT.</param>
	/// <returns>The KEXINIT of the exchange.</returns>
	private byte[] PostKexInit(SshKeyExchangeInit? offer = null, byte[]? guessed = null)
	{
		(byte[] payload, _, bool claimed) = ClaimExchange(offer);

		if (claimed)
		{
			Post(cancellationToken => WriteClaimedKexInitAsync(payload, guessed, cancellationToken));
		}

		return payload;
	}

	// Starts an exchange unless one runs; whoever starts it writes its KEXINIT.
	private (byte[] Init, Task<bool> Done, bool Claimed) ClaimExchange(SshKeyExchangeInit? offer)
	{
		byte[] payload;
		Task<bool> done;

		lock (_state)
		{
			if (_exchange is not null)
			{
				return (_ownInit!, _exchange.Task, false);
			}

			// A server's KEXINIT is its authority's; only a client offers one of its own, with a guess.
			payload = _authority is null ? (offer ?? Offer()).ToPayload() : _authority.CreateKexInit().ToArray();
			_exchange = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			_exchangeStarted = _options.TimeProvider.GetTimestamp();
			_ownInit = payload;
			done = _exchange.Task;
			_interval.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

			// The first exchange is inside the time of the handshake.
			if (!SessionId.IsEmpty)
			{
				// Gaps TRN-G13, TRN-G32.
				_deadline.Change(_options.Limits.ReExchangeTimeout, Timeout.InfiniteTimeSpan);
			}
		}

		if (!SessionId.IsEmpty)
		{
			SshTransportLog.RekeyStarted(_options.Logger);
			StartRekeyTrace();
		}

		_rekeyWanted = false;
		ExchangeStarted?.Invoke();

		return (payload, done, true);
	}

	private async ValueTask WriteClaimedKexInitAsync(byte[] payload, byte[]? guessed, CancellationToken cancellationToken)
	{
		_held = true;
		await WriteAsync(payload, cancellationToken).ConfigureAwait(false);

		if (guessed is not null)
		{
			await WriteAsync(guessed, cancellationToken).ConfigureAwait(false);
		}
	}

	private void CompleteExchange()
	{
		Interlocked.Exchange(ref _sinceExchange, 0);
		_rekeyWanted = false;
		StopRekeyTrace(failure: null);
		_options.KeyExchangeListener?.Invoke(Algorithms!);

		TaskCompletionSource<bool>? finished;

		lock (_state)
		{
			_deadline.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
			_interval.Change(_options.Limits.ReExchangeInterval, Timeout.InfiniteTimeSpan);
			finished = _exchange;
			_exchange = null;
			_ownInit = null;
		}

		// Queued behind NEWKEYS: who waits for the exchange is told once this side's new keys are on the wire too.
		Post(
			_ =>
			{
				finished?.TrySetResult(true);

				return ValueTask.CompletedTask;
			},
			() => finished?.TrySetResult(false));

		// A server's success may have waited for this, and writing it must not hold up the reading flow.
		if (IsServer && !_authenticated)
		{
			_ = CatchUpAsync();
		}
	}

	/// <summary>Starts an exchange that a limit asks for, where one may start. The caller holds the sending lock.</summary>
	private async ValueTask StartDueExchangeLockedAsync(CancellationToken cancellationToken)
	{
		if (_trigger is null && !SessionId.IsEmpty && (_rekeyWanted || _sentUsage is { IsRekeyDue: true }) && Volatile.Read(ref _exchange) is null)
		{
			await WriteKexInitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Sends what may go out by now and starts an exchange that is due, apart from the flow that noticed it.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes this task, so whatever stops it ends the connection.")]
	private async Task CatchUpAsync()
	{
		try
		{
			await EnterSendingAsync(_lifetime.Token).ConfigureAwait(false);

			try
			{
				ResumeSending();
				await StartDueExchangeLockedAsync(_lifetime.Token).ConfigureAwait(false);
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
		lock (_state)
		{
			if (_exchange is null)
			{
				return;
			}

			// A timer that fired late may find the exchange it was set for finished and another one running.
			TimeSpan left = _options.Limits.ReExchangeTimeout - _options.TimeProvider.GetElapsedTime(_exchangeStarted);

			if (left > TimeSpan.Zero)
			{
				_deadline.Change(left, Timeout.InfiniteTimeSpan);

				return;
			}
		}

		_ = EndAsync(new SshDisconnectedException("The key exchange did not finish in time.")
		{
			DisconnectReason = SshDisconnectReason.KeyExchangeFailed,
			Disconnect = new SshDisconnect { Reason = SshDisconnectReason.KeyExchangeFailed, SentByPeer = false },
		}).AsTask();
	}

	/// <summary>Refuses a peer that keeps starting exchanges, each of which costs this side processor time.</summary>
	private void LimitPeerExchange()
	{
		// Before authentication every exchange counts, however much data came before it.
		if (Volatile.Read(ref _exchange) is not null || (IsPeerAuthenticated && Interlocked.Read(ref _sinceExchange) >= BACK_TO_BACK_BYTES))
		{
			return;
		}

		long now = _options.TimeProvider.GetTimestamp();

		while (_peerExchanges.TryPeek(out long earlier) && _options.TimeProvider.GetElapsedTime(earlier, now) >= TimeSpan.FromMinutes(1))
		{
			_peerExchanges.Dequeue();
		}

		// Gap TRN-G42.
		if (_peerExchanges.Count >= _options.Limits.MaximumPeerReExchangesPerMinute)
		{
			throw ExchangeFailed("The peer started too many key exchanges.");
		}

		_peerExchanges.Enqueue(now);
	}
}
