// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>A subsystem the peer asks to start on a session. The connection's lock guards what changes.</summary>
/// <remarks>Specification: RFC 4254 section 6.5.</remarks>
internal sealed class SshSubsystemRequest(SshChannel channel, bool wantReply) : ISshSubsystemRequest
{
	private readonly TaskCompletionSource _accepted = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private bool _refused;

	public ISshConnection Connection => channel.Connection;

	/// <summary>Gets a value indicating whether the peer waits for a reply.</summary>
	public bool WantReply => wantReply;

	/// <summary>Gets a task that completes when the subsystem accepted.</summary>
	public Task Accepted => _accepted.Task;

	/// <summary>Gets a value indicating whether the request was accepted or answered with failure.</summary>
	public bool IsAnswered => _refused || _accepted.Task.IsCompleted;

	public void Accept() => _accepted.TrySetResult();

	public void Refuse() => _refused = true;

	public ValueTask<ISshChannel> AcceptAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		channel.AcceptSubsystem(this);

		return ValueTask.FromResult<ISshChannel>(channel);
	}
}
