// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>The requests of one connection to a service of operating system accounts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
public interface ISshAccountServiceSession : IAsyncDisposable
{
	/// <summary>Carries out one request. Calls can overlap.</summary>
	/// <param name="request">The request, at most <see cref="SshAccountServiceLimits.MAXIMUM_REQUEST"/> bytes; its sender is not trusted.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the reply, at most <see cref="SshAccountServiceLimits.MAXIMUM_REPLY"/>
	/// bytes. A failure of the request is told in the reply, not thrown.
	/// </returns>
	ValueTask<ReadOnlyMemory<byte>> HandleAsync(ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default);
}
