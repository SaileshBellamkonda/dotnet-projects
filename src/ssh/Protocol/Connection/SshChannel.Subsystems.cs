// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Connection;

// Starting a subsystem: it runs for as long as it likes, so the channel's later requests wait only for its answer.
// Specification: RFC 4254 section 6.5.
internal sealed partial class SshChannel
{
	/// <summary>Answers a subsystem request with success. Takes the lock.</summary>
	public void AcceptSubsystem(SshSubsystemRequest start)
	{
		lock (_gate)
		{
			// The channel first: a request given up because its channel ended was not answered by anyone.
			ThrowIfCannotSend();

			if (start.IsAnswered)
			{
				throw new InvalidOperationException("The subsystem request was already answered.");
			}

			start.Accept();
			Note(SshSessionRequestNames.SUBSYSTEM);

			// The reply goes before anything the subsystem writes.
			if (start.WantReply)
			{
				_connection.Reply(SshMessageNumbers.CHANNEL_SUCCESS, SshConnectionMessages.Channel(_peerNumber));
			}
		}
	}

	// Returns null when the subsystem accepted, which answered the request.
	private async Task<bool?> StartSubsystemAsync(ISshSubsystem subsystem, bool wantReply)
	{
		SshSubsystemRequest start = new(this, wantReply);
		Task running;

		lock (_gate)
		{
			if (!_connection.HasRoomForTask)
			{
				_connection.Refused(nameof(SshLimits.MaximumChannels));

				return false;
			}

			_connection.TaskStarted();
			running = Task.Run(() => subsystem.RunAsync(start, _cancellation.Token).AsTask());
		}

		_ = FinishSubsystemAsync(running, start);
		// A subsystem that neither answers nor minds its token must not hold up what follows the channel's end.
		await Task.WhenAny(start.Accepted, running, _over.Task).ConfigureAwait(false);

		lock (_gate)
		{
			if (start.Accepted.IsCompleted)
			{
				return null;
			}

			start.Refuse();

			return false;
		}
	}

	private async Task FinishSubsystemAsync(Task running, SshSubsystemRequest start)
	{
		// However it ended, the channel says nothing of why.
		await running.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		lock (_gate)
		{
			_connection.TaskEnded();

			// RFC 4254 section 6.5: the channel is the subsystem's, and closes with it.
			if (start.Accepted.IsCompleted)
			{
				CloseForHandler();
			}
		}
	}
}
