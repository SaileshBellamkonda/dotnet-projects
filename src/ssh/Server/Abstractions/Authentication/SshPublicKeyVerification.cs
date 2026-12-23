// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// Whether a key may be used.
/// </summary>
/// <remarks>
/// <para>
/// A result that sets nothing refuses the key.
/// </para>
/// <para>
/// Specification: RFC 4252 section 7.
/// </para>
/// </remarks>
public sealed class SshPublicKeyVerification
{
	/// <summary>Gets a value that indicates whether the key may authenticate the user.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Accepted { get; init; }

	/// <summary>Gets the restrictions of the key.</summary>
	/// <value>
	/// Empty when it has none. As RFC 4819 defines them, <c>port-forward</c> lists hosts, each reached on every port, and
	/// a <c>subsystem</c> list names subsystems that start even where <c>command-override</c> forces a command for
	/// <c>exec</c> and <c>shell</c>.
	/// </value>
	public IReadOnlyList<SshAuthorizedKeyOption> Options { get; init; } = [];

	/// <summary>Gets further named values for the audit event of the attempt, such as who a certificate names.</summary>
	/// <value>
	/// Empty by default. They hold no secret. The server keeps them on a refusal too, within the limits of
	/// <see cref="SshServerAuthenticationResult.AuditProperties"/>.
	/// </value>
	public IReadOnlyDictionary<string, string> AuditProperties { get; init; } = ReadOnlyDictionary<string, string>.Empty;
}
