// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// The answer of an approver.
/// </summary>
/// <remarks>
/// <para>
/// A result that sets nothing refuses. An approval that names nobody, or names the user who asks, refuses too.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshApproval
{
	/// <summary>Gets a value that indicates whether the request goes on.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Approved { get; init; }

	/// <summary>Gets who decided.</summary>
	/// <value>A name for the audit record.</value>
	public string? Approver { get; init; }
}
