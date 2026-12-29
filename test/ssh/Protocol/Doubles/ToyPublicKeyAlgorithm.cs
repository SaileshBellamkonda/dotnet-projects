// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A host key algorithm that accepts every signature.</summary>
internal sealed class ToyPublicKeyAlgorithm(string name) : ISshPublicKeyAlgorithm
{
	public string Name => name;

	public string KeyType => name;

	public SshHostKeyCapabilities Capabilities { get; init; } = SshHostKeyCapabilities.Signature;

	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) => true;
}
