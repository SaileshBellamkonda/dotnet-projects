// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>A request that has its identifier and waits for the reply.</summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 3 and 7.
/// </para>
/// </remarks>
internal sealed class SshSftpPendingRequest
{
	private readonly TaskCompletionSource<SshSftpIdentifiedMessage> _reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private CancellationTokenRegistration _cancellation;

	public SshSftpPendingRequest(uint id, SshSftpIdentifiedMessage request, ReadOnlyMemory<byte> packet)
	{
		Id = id;
		Request = request;
		Packet = packet;

		// A request whose caller went away still gets its failure; reading it here keeps it from counting as lost.
		_ = _reply.Task.ContinueWith(
			static task => _ = task.Exception,
			CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
	}

	public uint Id { get; }

	public SshSftpIdentifiedMessage Request { get; }

	public ReadOnlyMemory<byte> Packet { get; }

	/// <summary>Gets or sets a value that says whether the request counts towards the most that are outstanding.</summary>
	public bool HoldsSlot { get; set; }

	/// <summary>Gets or sets a value that says whether the caller stopped waiting after the request was sent.</summary>
	public bool GivenUp { get; set; }

	/// <summary>Gets or sets a value that says whether the packet was handed to the channel; a reply before that is none.</summary>
	public bool Sent { get; set; }

	/// <summary>Gets or sets the packet of the reply, kept for a request of a consumer only.</summary>
	public ReadOnlyMemory<byte> ReplyPacket { get; set; }

	/// <summary>Gets what is done with a reply that arrives after its caller stopped waiting.</summary>
	public Action<SshSftpIdentifiedMessage>? Abandoned { get; init; }

	public Task<SshSftpIdentifiedMessage> Reply => _reply.Task;

	/// <summary>Ends the wait when the token of the caller is cancelled, and then says so.</summary>
	public void CancelWith(Action<SshSftpPendingRequest> givenUp, CancellationToken cancellationToken) =>
		_cancellation = cancellationToken.UnsafeRegister(
			(_, token) =>
			{
				if (_reply.TrySetCanceled(token))
				{
					givenUp(this);
				}
			},
			null);

	public void Complete(SshSftpIdentifiedMessage reply)
	{
		_ = _cancellation.Unregister();

		if (!_reply.TrySetResult(reply))
		{
			Abandoned?.Invoke(reply);
		}
	}

	public void Fail(SshSftpException failure)
	{
		_ = _cancellation.Unregister();
		_ = _reply.TrySetException(failure);
	}
}
