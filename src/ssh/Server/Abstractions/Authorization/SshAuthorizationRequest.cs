// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authorization;

/// <summary>
/// Something an authenticated user asks for.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 sections 4, 5 and 6.
/// </para>
/// </remarks>
public sealed class SshAuthorizationRequest
{
	/// <summary>Gets the kind of thing.</summary>
	/// <value>A login, a channel or a request.</value>
	public required SshAuthorizationKind Kind { get; init; }

	/// <summary>Gets the user.</summary>
	/// <value>The authenticated user.</value>
	public required SshAuthenticatedUser User { get; init; }

	/// <summary>Gets the connection.</summary>
	/// <value><see langword="null"/> for a login, when there is none yet.</value>
	public ISshConnection? Connection { get; init; }

	/// <summary>Gets the channel type.</summary>
	/// <value>Set for a channel open and a channel request.</value>
	public string? ChannelType { get; init; }

	/// <summary>Gets the request name.</summary>
	/// <value>Set for a channel request and a global request, such as <c>shell</c>, <c>exec</c> or <c>subsystem</c>.</value>
	public string? RequestName { get; init; }

	/// <summary>Gets what the request names.</summary>
	/// <value>
	/// The exact command line of <c>exec</c>, the name of a subsystem, of an environment variable or of a signal; otherwise
	/// <see langword="null"/>. It is untrusted.
	/// </value>
	public string? Target { get; init; }

	/// <summary>Gets the fields of the open or request.</summary>
	/// <value>Untrusted, for types a plug-in defines; valid until the policy's task completes.</value>
	public ReadOnlyMemory<byte> Data { get; init; }
}
