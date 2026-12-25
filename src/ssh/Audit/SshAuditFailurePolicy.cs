// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// What happens to an operation whose audit event a sink cannot take.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshAuditFailurePolicy
{
	/// <summary>The operation is refused while a sink fails or its queue is full.</summary>
	Refuse = 0,

	/// <summary>The operation is carried out; the event is lost for that sink.</summary>
	Continue = 1,
}
