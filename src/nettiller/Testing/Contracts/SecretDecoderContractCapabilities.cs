// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The optional behaviours of a secret decoder, stated by its harness. Every flag defaults to the behaviour of a decoder with no infrastructure behind it.
/// </summary>
public sealed class SecretDecoderContractCapabilities
{
	/// <summary>Gets whether the harness can make the infrastructure behind the decoder fail.</summary>
	/// <value>
	/// <see langword="false"/> by default. A decoder that reads the environment cannot fail. When it is <see langword="true"/>, <see cref="ISecretDecoderContractHarness.CreateDecoderWithFailingInfrastructureAsync"/> returns a
	/// decoder of the same implementation whose infrastructure fails (a file that cannot be read, a vault that cannot be reached), and the scenario of the failing infrastructure runs.
	/// </value>
	public bool CanFail { get; init; }
}
