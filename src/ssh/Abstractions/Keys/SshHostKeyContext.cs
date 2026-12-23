// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Keys;

/// <summary>
/// What a host key verifier is asked to decide on.
/// </summary>
/// <remarks>
/// <para>
/// An instance is immutable, holds no secret and can be kept.
/// </para>
/// <para>
/// Specification: RFC 4251 section 4.1; RFC 4253 section 9; RFC 4462 section 2.1.
/// </para>
/// </remarks>
public sealed class SshHostKeyContext
{
	/// <summary>Gets the name of the server.</summary>
	/// <value>As the caller gave it, before any name resolution.</value>
	public required string HostName { get; init; }

	/// <summary>Gets the port.</summary>
	/// <value>The port the caller asked for. Trust is kept per name and port.</value>
	public required int Port { get; init; }

	/// <summary>Gets the key the server presented.</summary>
	/// <value>The public key, which can be kept.</value>
	public required SshPublicKey HostKey { get; init; }

	/// <summary>Gets the negotiated host key algorithm.</summary>
	/// <value>The algorithm name.</value>
	public required string Algorithm { get; init; }

	/// <summary>Gets the address the connection reaches.</summary>
	/// <value><see langword="null"/> when the carrier has no address, such as a tunnel.</value>
	public EndPoint? RemoteEndPoint { get; init; }

	/// <summary>Gets a value that indicates whether this is a later key exchange of a running connection.</summary>
	/// <value>
	/// <see langword="true"/> for a re-exchange, and when a key is looked up again before its connection is used again. In
	/// both cases nobody is to be prompted.
	/// </value>
	public bool IsReExchange { get; init; }

	/// <summary>Gets a value that indicates whether the key exchange method proved the server by itself.</summary>
	/// <value>
	/// <see langword="true"/> for a method such as GSS-API (<see cref="Algorithms.SshServerProof.Method"/>), where the
	/// host key is not what authenticates the server and a new key is no cause for alarm. <see langword="false"/> wherever
	/// the key is what proves the server, a method that proves it by the use of the new keys included.
	/// </value>
	public bool ServerProvedByKeyExchange { get; init; }
}
