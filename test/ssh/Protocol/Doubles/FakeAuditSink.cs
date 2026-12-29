// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>An audit sink as a consumer would supply one; it can be made to fail.</summary>
internal sealed class FakeAuditSink(bool fails = false) : ISshAuditSink
{
	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default) =>
		fails ? throw new InvalidOperationException("The sink is set to fail.") : ValueTask.CompletedTask;
}
