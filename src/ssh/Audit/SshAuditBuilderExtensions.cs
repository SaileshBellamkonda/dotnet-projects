// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// Adds the audit trail to a client or a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshAuditBuilderExtensions
{
	/// <summary>Adds the audit trail: events are chained, queued for every sink and handled by the failure policy.</summary>
	/// <remarks>
	/// Sinks are added with their own verb, <c>AddAuditSink</c>. The trail is a singleton <see cref="SshAuditTrail"/> of
	/// the container, keyed by the name of a named builder.
	/// </remarks>
	/// <param name="scope">The governance scope of the builder.</param>
	/// <param name="owner">The name of the caller, under which the registrations are recorded.</param>
	/// <param name="configure">Changes the settings.</param>
	/// <returns>The same scope.</returns>
	/// <exception cref="ArgumentException">Thrown when the scope is <see langword="null"/> or the owner is blank.</exception>
	public static ISshGovernanceBuilder AddAuditTrail(this ISshGovernanceBuilder scope, string owner, Action<SshAuditOptions>? configure = null) =>
		throw new NotImplementedException();

	/// <summary>Removes the audit trail; sinks then get events directly, without chain or queue.</summary>
	/// <param name="scope">The governance scope of the builder.</param>
	/// <param name="owner">The name of the caller, under which the removal is recorded.</param>
	/// <returns>The same scope.</returns>
	/// <exception cref="ArgumentException">Thrown when the scope is <see langword="null"/> or the owner is blank.</exception>
	public static ISshGovernanceBuilder RemoveAuditTrail(this ISshGovernanceBuilder scope, string owner) =>
		throw new NotImplementedException();
}
