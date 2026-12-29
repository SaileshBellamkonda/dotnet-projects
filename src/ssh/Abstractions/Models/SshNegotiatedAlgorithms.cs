// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// The algorithms one key exchange agreed on.
/// </summary>
/// <remarks>
/// <para>
/// An instance is immutable and safe to share between threads. A later key exchange produces a new instance. Names are
/// algorithm names only, so an instance holds no secret.
/// </para>
/// <para>
/// Specification: RFC 4253 section 7.1.
/// </para>
/// </remarks>
public sealed record SshNegotiatedAlgorithms
{
	/// <summary>Gets the key exchange method.</summary>
	/// <value>The negotiated name.</value>
	public required string KeyExchange { get; init; }

	/// <summary>Gets the server host key algorithm.</summary>
	/// <value>The negotiated name.</value>
	public required string HostKey { get; init; }

	/// <summary>Gets the cipher for data the client sends.</summary>
	/// <value>The negotiated name.</value>
	public required string CipherClientToServer { get; init; }

	/// <summary>Gets the cipher for data the server sends.</summary>
	/// <value>The negotiated name.</value>
	public required string CipherServerToClient { get; init; }

	/// <summary>Gets the MAC algorithm for data the client sends.</summary>
	/// <value>The negotiated name, or <see langword="null"/> when no MAC is negotiated for the cipher.</value>
	public string? MacClientToServer { get; init; }

	/// <summary>Gets the MAC algorithm for data the server sends.</summary>
	/// <value>The negotiated name, or <see langword="null"/> when no MAC is negotiated for the cipher.</value>
	public string? MacServerToClient { get; init; }

	/// <summary>Gets the compression method for data the client sends.</summary>
	/// <value>The negotiated name.</value>
	public required string CompressionClientToServer { get; init; }

	/// <summary>Gets the compression method for data the server sends.</summary>
	/// <value>The negotiated name.</value>
	public required string CompressionServerToClient { get; init; }
}
