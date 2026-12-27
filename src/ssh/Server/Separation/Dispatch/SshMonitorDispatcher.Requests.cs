// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Ssh.Protocol;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

// The global requests that the server's own code sends the client. The network process sends them in the order they are
// made here and says what came back; an answer that names no request still open breaks the protocol.
// Specification: RFC 4254 section 4.
internal sealed partial class SshMonitorDispatcher
{
	// The requests that may wait for the client at once; a further one waits for a place.
	private const int MAXIMUM_CLIENT_REQUESTS = 64;

	private readonly SemaphoreSlim _asking = new(MAXIMUM_CLIENT_REQUESTS, MAXIMUM_CLIENT_REQUESTS);
	private readonly ConcurrentDictionary<uint, TaskCompletionSource<(SshMonitorGlobalOutcome Outcome, SshRequestReply Reply)>> _asked = new();
	private uint _request;

	private async ValueTask<SshRequestReply> SendGlobalRequestAsync(SshRequest request, CancellationToken cancellationToken)
	{
		// RFC 4251 section 6: printable US-ASCII, at most 64 characters.
		if (request.Name is not { Length: > 0 and <= SshMonitorMaximum.NAME } || request.Name.AsSpan().ContainsAnyExceptInRange('!', '~')
			|| request.Name.Contains(',', StringComparison.Ordinal))
		{
			throw new ArgumentException("The request name is not a valid name.", nameof(request));
		}

		if (request.Data.Length > SshMonitorMaximum.ROUND)
		{
			throw new ArgumentException("The data is larger than a packet can carry.", nameof(request));
		}

		cancellationToken.ThrowIfCancellationRequested();

		if (_user is null)
		{
			throw new InvalidOperationException("No user is logged in.");
		}

		uint id;
		TaskCompletionSource<(SshMonitorGlobalOutcome Outcome, SshRequestReply Reply)> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		try
		{
			using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _endingToken);
			await _asking.WaitAsync(either.Token).ConfigureAwait(false);
			id = Interlocked.Increment(ref _request);
			_asked[id] = answer;
			// A message is not cut short when the caller gives up; the place is freed by the answer.
			await SendAsync(
				new SshMonitorGlobalRequest { RequestId = id, Name = request.Name, WantReply = request.WantReply, Data = request.Data.ToArray() },
				_endingToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			throw Disconnected();
		}

		// Looked at after the request is listed, so that the end of the connection cannot miss it.
		if (_endingToken.IsCancellationRequested)
		{
			_ = answer.TrySetResult(default);
		}

		(SshMonitorGlobalOutcome outcome, SshRequestReply reply) = await answer.Task.WaitAsync(cancellationToken).ConfigureAwait(false);

		return outcome switch
		{
			SshMonitorGlobalOutcome.Answered => reply,
			SshMonitorGlobalOutcome.TooLarge => throw new ArgumentException("The data is larger than a packet can carry.", nameof(request)),
			_ => throw Disconnected(),
		};
	}

	private async ValueTask<bool> TakeGlobalReplyAsync(SshMonitorGlobalReply reply)
	{
		if (!_asked.TryRemove(reply.RequestId, out TaskCompletionSource<(SshMonitorGlobalOutcome Outcome, SshRequestReply Reply)>? answer))
		{
			await _gate.ViolateAsync(SshMonitorViolation.OutOfState, reply.Type).ConfigureAwait(false);

			return false;
		}

		_ = _asking.Release();
		// Copied: the message is erased once it is dealt with.
		_ = answer.TrySetResult(((SshMonitorGlobalOutcome)reply.Outcome, new SshRequestReply(reply.Succeeded, reply.Data.ToArray())));

		return true;
	}

	// Nothing answers them now.
	private void EndRequests()
	{
		foreach (TaskCompletionSource<(SshMonitorGlobalOutcome Outcome, SshRequestReply Reply)> answer in _asked.Values)
		{
			_ = answer.TrySetResult(default);
		}

		_asked.Clear();
	}

	private SshDisconnectedException Disconnected() =>
		new("The connection has ended.") { DisconnectReason = Reason ?? SshDisconnectReason.ByApplication };
}
