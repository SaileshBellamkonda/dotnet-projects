// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// One key of an agent, as a signer. The private key stays in the agent.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 sections 5.5, 5.6 and 5.6.1.
/// </para>
/// </remarks>
public sealed class SshAgentIdentity : ISshSigner
{
	internal SshAgentIdentity() => throw new NotImplementedException();

	/// <inheritdoc/>
	public SshPublicKey PublicKey { get; }

	/// <inheritdoc/>
	/// <value>For an RSA key <c>rsa-sha2-512</c> and <c>rsa-sha2-256</c>; otherwise the key type.</value>
	public IReadOnlyList<string> Algorithms { get; } = [];

	/// <summary>Gets the comment the agent keeps with the key.</summary>
	/// <value>Untrusted text.</value>
	public string Comment { get; } = string.Empty;

	/// <inheritdoc/>
	/// <exception cref="SshKeyException">
	/// Thrown when the agent refuses or does not answer in time, or answers with a signature of another algorithm.
	/// </exception>
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
