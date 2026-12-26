// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Server.Authorization;

/// <summary>
/// A user and how they authenticated.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 5.
/// </para>
/// </remarks>
public sealed class SshAuthenticatedUser
{
	/// <summary>Gets the user name.</summary>
	/// <value>The name of the requests.</value>
	public required string UserName { get; init; }

	/// <summary>Gets the methods that passed.</summary>
	/// <value>In the order they passed; empty for a user that needed none.</value>
	public IReadOnlyList<string> Methods { get; init; } = [];

	/// <summary>Gets the fingerprints of the keys that passed.</summary>
	/// <value>
	/// Each as <c>SHA256:</c> followed by the SHA-256 digest in base64 without padding; empty when no key was used.
	/// </value>
	public IReadOnlyList<string> KeyFingerprints { get; init; } = [];

	/// <summary>Gets the restrictions of the credentials that passed.</summary>
	/// <value>
	/// All of them apply. The server refuses what the attributes of RFC 4819 take away, before any policy is asked, and
	/// runs the command of <c>command-override</c> in place of what <c>exec</c> and <c>shell</c> ask. A login with a
	/// critical attribute that is not one of them is refused.
	/// </value>
	public IReadOnlyList<SshAuthorizedKeyOption> KeyOptions { get; init; } = [];

	/// <summary>Gets the operating system account of the user.</summary>
	/// <value><see langword="null"/> for a server that does not use operating system accounts.</value>
	public SshAccount? Account { get; init; }

	/// <summary>Gets the address of the client.</summary>
	/// <value><see langword="null"/> when the carrier has none.</value>
	public EndPoint? RemoteEndPoint { get; init; }
}
