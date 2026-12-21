// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// How the thing an audit event reports ended.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshAuditOutcome
{
	/// <summary>It was tried and did not work.</summary>
	Failure = 0,

	/// <summary>It worked, or it was allowed.</summary>
	Success = 1,

	/// <summary>A policy or a limit refused it.</summary>
	Denied = 2,
}
