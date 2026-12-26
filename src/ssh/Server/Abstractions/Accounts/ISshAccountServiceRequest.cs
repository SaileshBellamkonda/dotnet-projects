// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>A subsystem request of a network process, which reaches an account through the server's process only.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
public interface ISshAccountServiceRequest
{
	/// <summary>Gets whether the server has operating system accounts.</summary>
	/// <value><see langword="true"/> when nothing of the login may be done in this process.</value>
	bool ServesAccount { get; }

	/// <summary>Sends one request to the server's process.</summary>
	/// <param name="request">The request, at most <see cref="SshAccountServiceLimits.MAXIMUM_REQUEST"/> bytes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the reply, or <see langword="null"/> when it was refused.</returns>
	ValueTask<ReadOnlyMemory<byte>?> AskAsync(ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default);
}
