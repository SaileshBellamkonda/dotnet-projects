// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The names and tags of the NetTiller health checks, and the registrations a host adds to its <c>HealthCheckService</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Checks.</b> <see cref="ENGINE_NAME"/> says whether the engine can still run an operation (<see cref="LIVE_TAG"/> and <see cref="READY_TAG"/>); <see cref="POOL_NAME"/>, <see cref="LEASES_NAME"/> and
/// <see cref="CLOSES_NAME"/> grade the session pool, the device slots and the session closes of the whole process (<see cref="READY_TAG"/>); <see cref="DOMAIN_NAME"/> followed by <c>-</c> and the credential domain
/// grades one domain (<see cref="READY_TAG"/>); <see cref="PROTOCOL_NAME"/> followed by <c>-</c> and the key of an endpoint protocol grades the calls of the operation runner to that protocol (<see cref="READY_TAG"/>, see
/// <see cref="CreateProtocolRegistrations"/>). A liveness probe maps the checks tagged <see cref="LIVE_TAG"/>, a readiness probe those tagged <see cref="READY_TAG"/>. Thresholds are in
/// <see cref="NetTillerHealthOptions"/>.
/// </para>
/// <para>
/// <b>Registration.</b> This package takes the abstractions of the health check package only, which hold the types a check is written against but not the <c>HealthCheckService</c> or its builder, so it cannot add the checks to a
/// host's service (Core takes no health check package at all). Register the services with <see cref="NetTillerHealthChecksBuilderExtensions.AddHealthChecks"/>, then add the registrations that <see cref="CreateRegistrations"/> returns to the host's builder:
/// </para>
/// <code>
/// services.AddNetTiller("NetTiller").ConfigureObservability(static observability => observability.AddHealthChecks());
/// services.AddNetTiller("NetTiller:Lab", serviceKey: "lab").ConfigureObservability(static observability => observability.AddHealthChecks());
/// IHealthChecksBuilder checks = services.AddHealthChecks();
/// foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateRegistrations(["lab", null]))
/// {
///     checks.Add(registration);
/// }
/// </code>
/// <para>
/// The registrations resolve their check from the container when they run, so they work in any host that builds a <c>HealthCheckService</c>, with or without ASP.NET Core.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class NetTillerHealthChecks
{
	/// <summary>The tag of the checks a liveness probe runs: the engine can still run an operation.</summary>
	public const string LIVE_TAG = "nettiller-live";

	/// <summary>The tag of the checks a readiness probe runs: the engine can run operations and recent work succeeded.</summary>
	public const string READY_TAG = "nettiller-ready";

	/// <summary>The name of the check of the engine.</summary>
	public const string ENGINE_NAME = "nettiller-engine";

	/// <summary>The name of the check of the session pool.</summary>
	public const string POOL_NAME = "nettiller-pool";

	/// <summary>The name of the check of the device slots.</summary>
	public const string LEASES_NAME = "nettiller-leases";

	/// <summary>The name of the check of the session closes.</summary>
	public const string CLOSES_NAME = "nettiller-closes";

	/// <summary>The start of the name of the check of a credential domain; the name of the domain follows after a hyphen.</summary>
	public const string DOMAIN_NAME = "nettiller-domain";

	/// <summary>The start of the name of the check of an endpoint protocol; the key of the protocol follows after a hyphen.</summary>
	[Experimental("GBNP0003", Message = "The per-protocol health is experimental: no protocol package feeds it yet and it may change in a minor release.")]
	public const string PROTOCOL_NAME = "nettiller-protocol";

	/// <summary>Creates the registrations of the NetTiller health checks: the four checks of the process and one check for each credential domain.</summary>
	/// <param name="credentialDomains">
	/// The credential domains to check: the service key of each <c>AddNetTiller</c> registration, and <see langword="null"/> for the default registration. <see langword="null"/> checks the default domain only.
	/// A key that is not a plain name (letters, digits and <c>_</c>, <c>-</c>, <c>.</c>, <c>:</c>, at most 64 characters), and a key beyond the first <see cref="NetTillerHealth.MAX_CREDENTIAL_DOMAINS"/> domains the counters name, is
	/// counted under <c>other</c>, so such keys share one check.
	/// </param>
	/// <param name="failureStatus">The status that an unhealthy result is reported as, or <see langword="null"/> for <see cref="HealthStatus.Unhealthy"/>. Pass <see cref="HealthStatus.Degraded"/> for a check that must never fail a probe.</param>
	/// <returns>The registrations, with unique names, to add to the <c>IHealthChecksBuilder</c> of the host.</returns>
	/// <remarks>
	/// The services behind the registrations must be added with <see cref="NetTillerHealthChecksBuilderExtensions.AddHealthChecks"/> for the same credential domains. A registration whose services are missing does not throw (the health check
	/// service would fail the whole report); its check reports the failure status with a fixed description that says what to add.
	/// </remarks>
	public static IReadOnlyList<HealthCheckRegistration> CreateRegistrations(IEnumerable<string?>? credentialDomains = null, HealthStatus? failureStatus = null)
	{
		List<HealthCheckRegistration> registrations =
		[
			new(ENGINE_NAME, static provider => provider.GetService<NetTillerEngineHealthCheck>() ?? (IHealthCheck)NetTillerMissingHealthCheck.Instance, failureStatus, [LIVE_TAG, READY_TAG]),
			new(POOL_NAME, static provider => provider.GetService<NetTillerPoolHealthCheck>() ?? (IHealthCheck)NetTillerMissingHealthCheck.Instance, failureStatus, [READY_TAG]),
			new(LEASES_NAME, static provider => provider.GetService<NetTillerLeaseHealthCheck>() ?? (IHealthCheck)NetTillerMissingHealthCheck.Instance, failureStatus, [READY_TAG]),
			new(CLOSES_NAME, static provider => provider.GetService<NetTillerCloseHealthCheck>() ?? (IHealthCheck)NetTillerMissingHealthCheck.Instance, failureStatus, [READY_TAG]),
		];

		HashSet<string> seen = new(StringComparer.Ordinal);
		foreach (string? domain in credentialDomains ?? [null])
		{
			string bound = NetTillerHealth.BoundDomain(domain);
			if (seen.Add(bound))
			{
				registrations.Add(new HealthCheckRegistration(
					$"{DOMAIN_NAME}-{bound}",
					provider => provider.GetKeyedService<NetTillerDomainHealthCheck>(bound) ?? (IHealthCheck)NetTillerMissingHealthCheck.Instance,
					failureStatus,
					[READY_TAG]));
			}
		}

		return registrations;
	}

	/// <summary>Creates the registrations of the checks of the endpoint protocols: one for each protocol that a registry lists.</summary>
	/// <param name="registries">The registries of the endpoint protocols, one for each credential domain that has any. A protocol that several of them list gets one check, because its counts are those of the process.</param>
	/// <param name="failureStatus">The status that an unhealthy result is reported as, or <see langword="null"/> for <see cref="HealthStatus.Unhealthy"/>.</param>
	/// <returns>The registrations, with unique names.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="registries"/> or one of them is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The registries exist only once the container is built, so add the registrations where the health check options are configured:
	/// </para>
	/// <code>
	/// services.AddOptions&lt;HealthCheckServiceOptions&gt;().Configure&lt;IDeviceEndpointRegistry&gt;(static (checks, registry) =&gt;
	/// {
	///     foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateProtocolRegistrations([registry]))
	///     {
	///         checks.Registrations.Add(registration);
	///     }
	/// });
	/// </code>
	/// <para>
	/// The services behind them are those of <see cref="NetTillerHealthChecksBuilderExtensions.AddHealthChecks"/>; without them a check reports the failure status and says what to add.
	/// </para>
	/// </remarks>
	[Experimental("GBNP0003", Message = "The per-protocol health is experimental: no protocol package feeds it yet and it may change in a minor release.")]
	public static IReadOnlyList<HealthCheckRegistration> CreateProtocolRegistrations(IEnumerable<IDeviceEndpointRegistry> registries, HealthStatus? failureStatus = null)
	{
		ArgumentNullException.ThrowIfNull(registries);

		List<HealthCheckRegistration> registrations = [];
		HashSet<string> seen = new(StringComparer.Ordinal);
		foreach (IDeviceEndpointRegistry registry in registries)
		{
			ArgumentNullException.ThrowIfNull(registry, nameof(registries));
			foreach (DeviceEndpointDescriptor descriptor in registry.Descriptors)
			{
				string protocol = descriptor.Key;
				if (seen.Add(protocol))
				{
					registrations.Add(new HealthCheckRegistration(
						$"{PROTOCOL_NAME}-{protocol}",
						provider => provider.GetService<IHealthSource>() is { } source
							? new NetTillerProtocolHealthCheck(source, provider.GetRequiredService<IOptionsMonitor<NetTillerHealthOptions>>(), protocol)
							: (IHealthCheck)NetTillerMissingHealthCheck.Instance,
						failureStatus,
						[READY_TAG]));
				}
			}
		}

		return registrations;
	}
}
