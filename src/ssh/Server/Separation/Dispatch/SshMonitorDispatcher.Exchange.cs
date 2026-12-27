// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Threading.Channels;

using GoldBull.Ssh.Algorithms;
using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Protocol;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Protocol;

#pragma warning disable GBSSH007 // The proof of host keys serves the experimental rotation hook.

namespace GoldBull.Ssh.Server.Separation.Dispatch;

// The key exchange, whose server half runs here over the network process, and the proof of host keys.
// Specification: RFC 4253 sections 7 to 9.
internal sealed partial class SshMonitorDispatcher
{
	private ExchangeChannel? _exchange;
	private bool _offered;

	private async ValueTask OfferAsync(uint correlation, CancellationToken cancellationToken)
	{
		byte[] offer = _authority.CreateKexInit().ToArray();
		_offered = true;
		await SendAsync(new SshMonitorKexInitReply { Correlation = correlation, ServerInit = offer }, cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask<bool> StartExchangeAsync(SshMonitorKexStart start, CancellationToken cancellationToken)
	{
		if (!_offered)
		{
			await _gate.ViolateAsync(SshMonitorViolation.OutOfState, start.Type).ConfigureAwait(false);

			return false;
		}

		_offered = false;
		SshServerKeyExchangeRequest request = new()
		{
			ClientIdentification = start.ClientIdentification,
			// The monitor's own, whatever the process was told.
			ServerIdentification = _identification,
			ClientInit = start.ClientInit,
		};
		ExchangeChannel channel = new(this, start.Correlation);
		_exchange = channel;
		Track(ExchangeAsync(request, channel, cancellationToken));

		return true;
	}

	private async ValueTask<bool> ContinueExchangeAsync(SshMonitorKexMessage message)
	{
		if (_exchange?.TryDeliver(message.Correlation, message.Payload) == true)
		{
			return true;
		}

		// The request before it is not answered yet.
		await _gate.ViolateAsync(SshMonitorViolation.OutOfState, message.Type).ConfigureAwait(false);

		return false;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "However the exchange fails, the connection ends the same way.")]
	private async Task ExchangeAsync(SshServerKeyExchangeRequest request, ExchangeChannel channel, CancellationToken cancellationToken)
	{
		// The read loop goes on while the exchange computes.
		await Task.Yield();

		try
		{
			bool first = _authority.SessionId.IsEmpty;
			SshKeyExchangeResult result = await _authority.RunAsync(request, channel, cancellationToken).ConfigureAwait(false);
			SshMonitorKexDone done = new()
			{
				Correlation = channel.Correlation,
				SharedSecret = result.SharedSecret.ToArray(),
				ExchangeHash = result.ExchangeHash.ToArray(),
				HostKeyBlob = result.HostKeyBlob.ToArray(),
				HostKeySignature = result.HostKeySignature.ToArray(),
			};
			CryptographicOperations.ZeroMemory(result.SharedSecret.Span);
			// Kept by the authority for the first exchange; nothing here uses a later one.
			result.KeyExchangeState?.Dispose();

			// The connection does not go on where the exchange cannot be recorded. The monitor records it, not the process.
			if (!await RecordExchangeAsync(SshAuditOutcome.Success, reason: null, cancellationToken).ConfigureAwait(false))
			{
				await DisconnectAsync(SshDisconnectReason.ByApplication, "The key exchange could not be recorded.").ConfigureAwait(false);

				return;
			}

			// Counted here, where the exchange was made, and not by what the network process says of it.
			if ((_authority as SshInProcessAuthority)?.Algorithms is { } agreed)
			{
				SshServerTelemetry.CountKeyExchange(agreed.KeyExchange);
			}

			// Before the process learns of it, so that its next request is in order.
			_states.CompleteKeyExchange();

			if (first)
			{
				await _exchanged.CancelAsync().ConfigureAwait(false);
				StartAuthentication(cancellationToken);
			}

			await SendAsync(done, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// The connection ends.
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			SshDisconnectReason reason = (exception as SshException)?.DisconnectReason ?? SshDisconnectReason.KeyExchangeFailed;
			_ = await RecordExchangeAsync(SshAuditOutcome.Failure, reason, CancellationToken.None).ConfigureAwait(false);
			await DisconnectAsync(reason, "The key exchange failed.").ConfigureAwait(false);
		}
	}

	private async ValueTask<bool> RecordExchangeAsync(SshAuditOutcome outcome, SshDisconnectReason? reason, CancellationToken cancellationToken) =>
		_host is null || await _host.Audit.RecordAsync(
			new SshAuditEvent
			{
				Type = SshAuditEventTypes.KEY_EXCHANGE,
				Time = default,
				Outcome = outcome,
				Algorithms = outcome == SshAuditOutcome.Success ? (_authority as SshInProcessAuthority)?.Algorithms : null,
				DisconnectReason = reason,
			},
			cancellationToken).ConfigureAwait(false);

	private async ValueTask<bool> StartProofAsync(SshMonitorHostKeyProof proof, CancellationToken cancellationToken)
	{
		SshHostKeyProofForm form = (SshHostKeyProofForm)proof.Form;

		if (!Enum.IsDefined(form))
		{
			await _gate.ViolateAsync(SshMonitorViolation.Malformed, proof.Type).ConfigureAwait(false);

			return false;
		}

		if (Interlocked.Increment(ref _operations) > MAXIMUM_OPERATIONS)
		{
			_ = Interlocked.Decrement(ref _operations);
			await RefuseAsync(proof.Correlation, SshMonitorRefusal.Denied, cancellationToken).ConfigureAwait(false);

			return true;
		}

		Track(ProveAsync(proof.Correlation, form, [.. proof.Keys.Select(static key => (ReadOnlyMemory<byte>)key)], cancellationToken));

		return true;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A signer is a plug-in; its failure fails the request.")]
	private async Task ProveAsync(uint correlation, SshHostKeyProofForm form, ReadOnlyMemory<byte>[] keys, CancellationToken cancellationToken)
	{
		await Task.Yield();

		try
		{
			IReadOnlyList<ReadOnlyMemory<byte>>? proofs;

			try
			{
				proofs = await _authority.ProveAsync(form, keys, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
			{
				proofs = null;
			}

			if (proofs is null)
			{
				await RefuseAsync(correlation, SshMonitorRefusal.Denied, cancellationToken).ConfigureAwait(false);
			}
			else
			{
				await SendAsync(
					new SshMonitorHostKeyProofReply { Correlation = correlation, Proofs = [.. proofs.Select(static proof => proof.ToArray())] },
					cancellationToken).ConfigureAwait(false);
			}
		}
		finally
		{
			_ = Interlocked.Decrement(ref _operations);
		}
	}

	// What the exchange sends and receives. One request is outstanding: the next is taken after its last reply.
	private sealed class ExchangeChannel(SshMonitorDispatcher owner, uint first) : ISshKeyExchangeChannel
	{
		private readonly Channel<(uint Correlation, byte[] Payload)> _received = Channel.CreateBounded<(uint, byte[])>(1);
		private int _outstanding = 1;

		public uint Correlation { get; private set; } = first;

		public bool TryDeliver(uint correlation, byte[] payload) =>
			Interlocked.CompareExchange(ref _outstanding, 1, 0) == 0 && _received.Writer.TryWrite((correlation, payload));

		public ValueTask SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default) =>
			owner.SendAsync(new SshMonitorKexSend { Correlation = Correlation, Payload = payload.ToArray() }, cancellationToken);

		public async ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken = default)
		{
			if (Volatile.Read(ref _outstanding) != 0 && !_received.Reader.TryPeek(out _))
			{
				uint answered = Correlation;
				// Cleared before the reply goes out, since the next request follows it at once.
				Volatile.Write(ref _outstanding, 0);
				await owner.SendAsync(new SshMonitorDone { Correlation = answered }, cancellationToken).ConfigureAwait(false);
			}

			(uint correlation, byte[] payload) = await _received.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
			Correlation = correlation;

			return payload;
		}
	}
}
