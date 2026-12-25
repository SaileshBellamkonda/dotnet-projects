// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Keys;

/// <summary>
/// One entry of a known host store.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 section 4.1.
/// </para>
/// </remarks>
public sealed class SshKnownHost
{
	/// <summary>Gets the name of the server.</summary>
	/// <value>The name a caller connects to.</value>
	public required string HostName { get; init; }

	/// <summary>Gets the port.</summary>
	/// <value>The port of the server.</value>
	public required int Port { get; init; }

	/// <summary>Gets the key.</summary>
	/// <value>The public key of the entry.</value>
	public required SshPublicKey Key { get; init; }

	/// <summary>Gets what the entry says about the key.</summary>
	/// <value>The kind of the entry.</value>
	public required SshKnownHostKind Kind { get; init; }

	/// <summary>Gets where the entry is kept.</summary>
	/// <value>Text for people, such as a file and line; <see langword="null"/> for an entry that is not stored yet.</value>
	public string? Source { get; init; }
}
