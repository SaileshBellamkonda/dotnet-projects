// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Protocol.Registry;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Connection;

// The global requests of the peer, what requests may wait for an answer, and the elevation report. Handlers run on
// their own tasks and the replies leave in the order of the requests.
// Specification: RFC 4254 section 4; RFC 8308 section 3.4.
public sealed partial class SshConnection
{
	private const string ELEVATION = "elevation";

	private readonly Queue<OwedReply> _owedReplies = new();
	private int _pendingGlobalRequests;
	private long _requestBytes;

	/// <summary>Counts the data of a request that waits, and refuses a peer that piles them up. The caller holds the lock.</summary>
	internal void HoldRequest(int length)
	{
		// One on its own is taken whatever its size, which the packet limit bounds.
		if (_requestBytes > 0 && _requestBytes + length > _maximumRequestBytes)
		{
			throw Exceeded(nameof(SshLimits.MaximumPendingRequestBytes));
		}

		_requestBytes += length;
	}

	/// <summary>Frees what a request that no longer waits was counted for. The caller holds the lock.</summary>
	internal void ReleaseRequest(int length) => _requestBytes -= length;

	/// <summary>Reads a name of the peer.</summary>
	/// <returns>The name, or an empty string for one that breaks the naming rules and so reaches no handler.</returns>
	internal static string NameOf(ReadOnlySpan<byte> bytes)
	{
		// The length first: nothing is made of the bytes of one that is too long to be a name.
		string name = bytes.Length <= SshNames.MAXIMUM && Ascii.IsValid(bytes) ? Encoding.ASCII.GetString(bytes) : string.Empty;

		return SshNames.IsValid(name) ? name : string.Empty;
	}

	// The caller holds the lock.
	private void ReceiveGlobalRequest(ref SshDataReader reader, ReadOnlySpan<byte> body)
	{
		string name = NameOf(reader.ReadString());
		bool wantReply = reader.ReadBoolean();

		if (!_globalHandlers.TryGetValue(name, out ISshGlobalRequestHandler? handler))
		{
			if (!wantReply)
			{
				return;
			}

			// Nothing is owed before it, so it need not wait: this is what a keepalive gets.
			if (_owedReplies.Count == 0)
			{
				Reply(SshMessageNumbers.REQUEST_FAILURE, []);

				return;
			}
		}

		// Gap OPS-G10.
		if (_pendingGlobalRequests >= _maximumPendingGlobalRequests)
		{
			throw Exceeded(nameof(SshLimits.MaximumPendingGlobalRequests));
		}

		_pendingGlobalRequests++;
		OwedReply? owed = wantReply ? new OwedReply() : null;

		if (owed is not null)
		{
			_owedReplies.Enqueue(owed);
		}

		if (handler is null)
		{
			owed!.Answer = new SshRequestReply(false, default);

			return;
		}

		byte[] data = body[^reader.Remaining..].ToArray();
		HoldRequest(data.Length);
		SshRequest request = new(name, data, wantReply);
		_ = Task.Run(() => HandleGlobalAsync(handler, request, owed));
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A handler's failure is answered with failure and never ends the connection.")]
	private async Task HandleGlobalAsync(ISshGlobalRequestHandler handler, SshRequest request, OwedReply? owed)
	{
		SshRequestReply reply;

		try
		{
			reply = await handler.HandleAsync(this, request, _closing).ConfigureAwait(false);
		}
		catch (Exception)
		{
			reply = new SshRequestReply(false, default);
		}

		lock (Gate)
		{
			ReleaseRequest(request.Data.Length);

			if (owed is null)
			{
				_pendingGlobalRequests--;

				return;
			}

			// An answer no packet can carry is a failure, not the end of the connection.
			owed.Answer = reply.Succeeded && reply.Data.Length > _transport.MaximumPacketLength - PACKET_MARGIN
				? new SshRequestReply(false, default)
				: reply;

			while (_owedReplies.TryPeek(out OwedReply? next) && next.Answer is SshRequestReply answer)
			{
				_owedReplies.Dequeue();
				_pendingGlobalRequests--;

				if (_end is null)
				{
					Reply(
						answer.Succeeded ? SshMessageNumbers.REQUEST_SUCCESS : SshMessageNumbers.REQUEST_FAILURE,
						answer.Succeeded ? answer.Data.ToArray() : []);
				}
			}
		}
	}

	// RFC 8308 section 3.4: only a client that sent the extension is told, once its extension information is here.
	private async Task ReportElevationAsync(bool performed)
	{
		await Task.WhenAny(_transport.ExtensionsReceived, Closed).ConfigureAwait(false);

		lock (Gate)
		{
			if (_end is null && _transport.PeerExtensions.ContainsKey(SshExtensionInfo.ELEVATION))
			{
				SshRequest report = new(ELEVATION, new byte[] { performed ? (byte)1 : (byte)0 }, WantReply: false);
				Post(SshMessageNumbers.GLOBAL_REQUEST, SshConnectionMessages.GlobalRequest(report));
			}
		}
	}

	private sealed class OwedReply
	{
		public SshRequestReply? Answer { get; set; }
	}
}
