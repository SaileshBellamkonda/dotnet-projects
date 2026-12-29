// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Keys;

/// <summary>
/// A public key a user may log in with, and its options.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4819 section 4.1.
/// </para>
/// </remarks>
public sealed class SshAuthorizedKey
{
	/// <summary>Gets the key.</summary>
	/// <value>The public key.</value>
	public required SshPublicKey Key { get; init; }

	/// <summary>Gets the options.</summary>
	/// <value>In the order they were given; empty when the key has none.</value>
	public IReadOnlyList<SshAuthorizedKeyOption> Options { get; init; } = [];

	/// <summary>Gets who is responsible for the key.</summary>
	/// <value>A name for review, or <see langword="null"/>.</value>
	public string? Owner { get; init; }

	/// <summary>Gets when the key stops being accepted.</summary>
	/// <value><see langword="null"/>, the default, for never.</value>
	public DateTimeOffset? Expires { get; init; }
}
