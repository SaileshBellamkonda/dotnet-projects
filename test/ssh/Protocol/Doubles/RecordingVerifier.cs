// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>Trusts every host key, or only the one it is given, and records what it was asked.</summary>
internal sealed class RecordingVerifier(byte[]? trusted = null) : ISshHostKeyVerifier
{
	public ConcurrentQueue<SshHostKeyContext> Asked { get; } = new();

	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		Asked.Enqueue(context);
		bool known = trusted is null || context.HostKey.Blob.Span.SequenceEqual(trusted);

		return ValueTask.FromResult(new SshHostKeyVerification { Decision = known ? SshHostKeyDecision.Trusted : SshHostKeyDecision.Changed });
	}
}
