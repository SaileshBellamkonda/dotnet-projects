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
/// A result that sets nothing refuses, and so does an approval that names nobody. An approval that names the user who
/// asks does not count: the request stays held until its time is up and is then denied. Names are compared without
/// case.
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
