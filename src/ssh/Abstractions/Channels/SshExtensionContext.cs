// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Channels;

/// <summary>
/// What an extension knows when it is asked for its value: the transport has its first keys and there is no connection
/// yet.
/// </summary>
/// <remarks>Specification: RFC 8308 section 2.4; RFC 4253 section 7.2.</remarks>
public sealed record SshExtensionContext
{
	/// <summary>Gets a value indicating whether the side that sends is the server.</summary>
	/// <value><see langword="true"/> on the server.</value>
	public required bool IsServer { get; init; }

	/// <summary>Gets the session identifier.</summary>
	/// <value>The exchange hash of the first key exchange.</value>
	public required ReadOnlyMemory<byte> SessionId { get; init; }

	/// <summary>Gets the negotiated algorithms.</summary>
	/// <value>Those of the key exchange the message follows.</value>
	public required SshNegotiatedAlgorithms Algorithms { get; init; }
}
