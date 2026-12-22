// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A key exchange method as a consumer would supply one; it exchanges nothing.</summary>
internal sealed class FakeKeyExchange(string name) : ISshKeyExchangeAlgorithm
{
	public string Name => name;

	public ISshHash Hash => throw new InvalidOperationException("Not used by these tests.");

	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.ByteString;

	public SshServerProof ServerProof => SshServerProof.HostSignature;

	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

	public int SecurityStrength => 128;

	public IReadOnlyList<SshMessageDeclaration> Messages { get; init; } = [];

	public ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Not used by these tests.");

	public ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Not used by these tests.");
}
