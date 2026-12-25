// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi.Doubles;

/// <summary>
/// A method under another description: what it says about the server's proof and the host key, and the host key it
/// claims the server sent.
/// </summary>
internal sealed class ShapedKeyExchange(ISshKeyExchangeAlgorithm inner) : ISshKeyExchangeAlgorithm
{
	public string Name { get; init; } = inner.Name;

	public SshServerProof ServerProof { get; init; } = inner.ServerProof;

	public SshHostKeyCapabilities RequiredHostKeyCapabilities { get; init; } = inner.RequiredHostKeyCapabilities;

	/// <summary>Gets the host key the client's result carries; empty keeps that of the method.</summary>
	public ReadOnlyMemory<byte> ClaimedHostKey { get; init; }

	public ISshHash Hash => inner.Hash;

	public SshSharedSecretEncoding SharedSecretEncoding => inner.SharedSecretEncoding;

	public int SecurityStrength => inner.SecurityStrength;

	public IReadOnlyList<SshMessageDeclaration> Messages => inner.Messages;

	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		SshKeyExchangeResult result = await inner.RunClientAsync(context, cancellationToken);

		return ClaimedHostKey.IsEmpty
			? result
			: new SshKeyExchangeResult
			{
				SharedSecret = result.SharedSecret,
				ExchangeHash = result.ExchangeHash,
				HostKeyBlob = ClaimedHostKey,
				KeyExchangeState = result.KeyExchangeState,
			};
	}

	public ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		inner.RunServerAsync(context, cancellationToken);
}
