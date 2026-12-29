// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// One use of one path.
/// </summary>
/// <remarks>
/// <para>
/// An operation on two paths, such as a rename or a link, is asked about once for each.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshPathRequest
{
	/// <summary>Gets the user.</summary>
	/// <value>The authenticated user.</value>
	public required SshAuthenticatedUser User { get; init; }

	/// <summary>Gets the connection.</summary>
	/// <value>The connection the request came on.</value>
	public required ISshConnection Connection { get; init; }

	/// <summary>Gets the path.</summary>
	/// <value>
	/// Absolute in the file service's own name space, resolved and confined. For an operation on a link itself it is the
	/// path of the link; otherwise links are followed, and it is the target.
	/// </value>
	public required string Path { get; init; }

	/// <summary>Gets what would be done with it.</summary>
	/// <value>One operation.</value>
	public required SshPathOperation Operation { get; init; }
}
