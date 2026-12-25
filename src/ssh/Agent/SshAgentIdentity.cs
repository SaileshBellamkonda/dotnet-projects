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
	private readonly SshAgentClient _client;

	internal SshAgentIdentity(SshAgentClient client, SshPublicKey publicKey, string comment)
	{
		_client = client;
		PublicKey = publicKey;
		Comment = comment;
		Algorithms = SshAgentAlgorithms.IsRsa(publicKey.KeyType)
			? [
				SshAgentAlgorithms.Named(SshPublicKeyAlgorithmNames.RSA_SHA2_512, publicKey.KeyType),
				SshAgentAlgorithms.Named(SshPublicKeyAlgorithmNames.RSA_SHA2_256, publicKey.KeyType),
			]
			: [publicKey.KeyType];
	}

	/// <inheritdoc/>
	public SshPublicKey PublicKey { get; }

	/// <inheritdoc/>
	/// <value>
	/// For an RSA key <c>rsa-sha2-512</c> and <c>rsa-sha2-256</c>, for an RSA certificate those names with the suffix of
	/// its type; otherwise the key type.
	/// </value>
	public IReadOnlyList<string> Algorithms { get; }

	/// <summary>Gets the comment the agent keeps with the key.</summary>
	/// <value>Untrusted text.</value>
	public string Comment { get; }

	/// <inheritdoc/>
	/// <exception cref="SshKeyException">
	/// Thrown with <see cref="SshKeyFailure.AlgorithmNotSupported"/> for an algorithm that is not listed, with
	/// <see cref="SshKeyFailure.Unspecified"/> when the agent refuses, with
	/// <see cref="SshKeyFailure.DeviceUnavailable"/> when it cannot be reached or does not answer in time, with
	/// <see cref="SshKeyFailure.LimitExceeded"/> for a reply above the limit and with <see cref="SshKeyFailure.Malformed"/>
	/// for a damaged reply or a signature of another algorithm.
	/// </exception>
	/// <exception cref="ObjectDisposedException">Thrown when the client is or gets disposed.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public async ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(algorithm);

		if (!Algorithms.Contains(algorithm, StringComparer.Ordinal))
		{
			throw new SshKeyException($"The key cannot sign with '{algorithm}'.") { Failure = SshKeyFailure.AlgorithmNotSupported };
		}

		return await _client.SignAsync(PublicKey.Blob, algorithm, data, cancellationToken).ConfigureAwait(false);
	}
}
