// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// One credential domain of a <see cref="NetTillerWorkerHost"/>: the Core options its activities connect with, under an optional service key.
/// </summary>
/// <remarks>
/// <para>
/// A domain is needed per credential SET, not per device type: with request-level connection overrides on (the default) one domain serves many hosts and types. A request selects its domain by
/// <c>DeviceTargetV2.ServiceKey</c>; the domain without a key is the default one (at most one per host, keys unique).
/// </para>
/// <para>
/// <see cref="Secrets"/> is what the host's secrecy scan looks for in every history, input, output and status it sees. By default that is the domain's password, enable secret, key passphrase and the
/// jump host's password and passphrase. A lab with a FIXED, well-known credential that is a substring of ordinary device output (VyOS ships <c>admin</c>/<c>admin</c>, and <c>admin</c> is part of
/// <c>admin@n1</c>, <c>admin-state</c> and <c>port-admin-disabled</c>) must opt out of scanning it with <c>ScannedSecrets = []</c>, because a scan for it can only produce false alarms; keep scanning
/// the distinctive ones (the SR Linux password <c>NokiaSrl1!</c> is fine, and so is every generated Linux password).
/// </para>
/// </remarks>
/// <param name="Key">The service key of the domain; <see langword="null"/> for the default domain.</param>
/// <param name="Core">The Core options of the domain. The host copies every property of them, so the original may be reused or discarded.</param>
internal sealed record NetTillerDomain(string? Key, NetTillerOptions Core)
{
	/// <summary>
	/// Gets a value indicating whether a request may name another host, port or device type than this domain's own (<c>NetTillerActivityOptions.AllowRequestConnectionOverride</c>, <see langword="true"/> by default).
	/// With <see langword="false"/> such a request is refused as <c>Unsupported</c> before any connection is made.
	/// </summary>
	/// <value><see langword="true"/> (the default) to allow request-level connection overrides.</value>
	public bool AllowRequestConnectionOverride { get; init; } = true;

	/// <summary>
	/// Gets a value indicating whether the sessions of the host retry a login the router refuses (<c>RefusedLoginRetryFactory</c> wraps the session factory of the host). RouterOS throttles SSH logins: after a burst of
	/// about 20 it answers most logins like a wrong password. Only the default (key-less) domain may set it, because the wrapper replaces the unkeyed session factory, which every domain without a factory of its own uses.
	/// </summary>
	/// <value><see langword="false"/> (the default) for a device that does not throttle logins.</value>
	public bool RetriesRefusedLogins { get; init; }

	/// <summary>Gets the secrets the host scans for, or <see langword="null"/> to derive them from <see cref="Core"/> (see <see cref="Secrets"/>).</summary>
	/// <value>An explicit list (an empty one scans for nothing for this domain), or <see langword="null"/>.</value>
	public IReadOnlyList<string>? ScannedSecrets { get; init; }

	/// <summary>Gets the secrets of this domain that no history, input, output or status may contain.</summary>
	/// <value><see cref="ScannedSecrets"/> when set; otherwise the non-empty password, enable secret and key passphrase of <see cref="Core"/> and of the jump host of its SSH settings (<see cref="LabSshSettings"/>).</value>
	public IReadOnlyList<string> Secrets => ScannedSecrets ??
		[.. ((string?[])[Core.Password, Core.PrivilegedModeSecret, Core.PrivateKeyPassphrase, LabSshSettings.For(Core).JumpHost?.Password, LabSshSettings.For(Core).JumpHost?.PrivateKeyPassphrase])
			.Where(static secret => !string.IsNullOrEmpty(secret))
			.Select(static secret => secret!)
			.Distinct(StringComparer.Ordinal)];

	/// <summary>Creates the default (key-less) domain.</summary>
	/// <param name="core">The Core options of the domain.</param>
	/// <returns>The domain.</returns>
	public static NetTillerDomain Default(NetTillerOptions core) => new(null, core);
}
