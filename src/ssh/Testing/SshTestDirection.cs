// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Testing;

/// <summary>A direction of an in-memory connection.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshTestDirection
{
	/// <summary>Bytes the client sends.</summary>
	ClientToServer,

	/// <summary>Bytes the server sends.</summary>
	ServerToClient,
}
