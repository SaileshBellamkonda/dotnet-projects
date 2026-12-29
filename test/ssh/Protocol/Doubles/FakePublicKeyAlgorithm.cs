// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A public key algorithm as a consumer would supply one; it accepts no signature.</summary>
internal sealed class FakePublicKeyAlgorithm(string name) : ISshPublicKeyAlgorithm
{
	public string Name => name;

	public string KeyType { get; init; } = "ssh-rsa";

	public SshHostKeyCapabilities Capabilities => SshHostKeyCapabilities.Signature;

	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) => false;
}
