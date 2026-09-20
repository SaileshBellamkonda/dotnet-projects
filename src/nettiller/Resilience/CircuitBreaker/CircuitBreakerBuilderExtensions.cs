// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience.CircuitBreaker;

/// <summary>
/// Extension methods on the governance scope that add a circuit breaker to the connection guards of a container, change its options and remove it.
/// </summary>
/// <remarks>
/// <para>
/// The scope is opened with <see cref="FeatureScopeExtensions.ConfigureGovernance"/>. The circuit breaker is an item of the governance seam (<see cref="FeatureSeams.GOVERNANCE"/>), the seam on which NetTiller.Core records its own connection guards, and which holds
/// several items and runs them in the order they were added. Governance belongs to the whole container, not to a credential domain: the breaker applies to every domain, whichever builder the verb was called from, and a call from a keyed builder is recorded in
/// the feature log (<see cref="FeatureCatalog"/>) as information that says so, not as a problem.
/// </para>
/// <para>
/// <b>What the breaker is.</b> A connection guard (<see cref="IConnectionGuard"/>) that keeps a circuit for each device: closed while connects are allowed, open after a number of transient connect failures in a row (connect failures and connect timeouts; never a
/// rejected login), and half-open after a cooldown, when one probe attempt decides whether the circuit closes or opens again. The guard is asked before every attempt to connect, so the product steps and activities, a probe, a detection, a leased session and a file
/// transfer are all covered with no change to them, and with the connect retry every attempt is counted. The states, what counts, the key and the limits of the guard (it is in memory, belongs to one process and looks at connects only) are described on the
/// guard, and the options, their defaults and the bound on the devices that are tracked on <see cref="CircuitBreakerOptions"/>. A refused attempt raises a <see cref="DeviceBusyException"/> with fixed text that holds the reason code <c>circuit-breaker.open</c> and
/// nothing else; the connect retry does not repeat it.
/// </para>
/// <para>
/// <b>Telemetry.</b> The breaker counts, on the meter of NetTiller and when the container has the telemetry of NetTiller: <c>nettiller.circuit.transitions</c> where the state of a circuit changes (the outcome <c>opened</c> for a circuit that opens, a half-open circuit whose probe failed included, <c>half_opened</c> for the
/// probe that is let through after the cooldown, <c>closed</c> for a half-open circuit whose probe showed that the device is up; a probe that was given back and replaced, and a closed circuit that is cleared, are no transition) and <c>nettiller.circuit.overflows</c> (a device that failed to connect for the first time met a full
/// table; the outcome is <c>replaced</c> for an idle circuit that made room, an open circuit that nobody probed after its cooldown included, or <c>untracked</c> when nothing could be replaced and the device fails open). The only tag is the outcome: the state of a circuit and the device are never tags, and the
/// instruments are declared in the catalogue of the package (<see cref="ResilienceInstruments"/>). The breaker writes three messages, to the logger of the container for the guard (<c>ILogger&lt;T&gt;</c>) when there is one: a circuit opened (event id 14002, Warning, with the threshold and the cooldown; a circuit
/// that opens again after a failed probe does not write it again), a circuit closed (14003, Information) and the table is full and a device is not tracked (14004, Warning, once for each episode). No message names a device, and a fault of a listener or a logger never changes a decision (the counters and the messages are written by separate steps, so a fault of one never takes away the other). Messages are episode-based and written outside the lock: an episode of a full table ends whenever a newcomer is admitted again, so a sustained flood of devices that arrive staggered can still write about one warning for each slot that was freed (a floor of one message for each cooldown is a possible later bound). The counters are not bounded this way: every occurrence is one measurement.
/// </para>
/// <para>
/// <b>Key and registrations.</b> The breaker is recorded under one fixed key, <c>circuit-breaker</c>: a container holds one breaker, and a fixed key is what lets a verb remove it without being given a type again. The guard is registered directly, as a service of its own
/// that the package keeps internal, and not through <see cref="GovernanceBuilderExtensions.AddConnectionGuard{T}"/>, which would write a second record of the feature log that belongs to NetTiller.Core and which removes a guard by its type, whoever added it: the guards
/// that other packages add are recorded under keys of their own, so removing one of them never removes the breaker, and removing the breaker never removes one of them. Every registration is recorded in the service collection
/// (<see cref="CircuitBreakerRegistrations"/>) so the verb that removes the breaker takes out exactly them and what <see cref="UpdateCircuitBreaker"/> configured, and the registrations that other packages and the host made stay (a host's own <c>Configure&lt;CircuitBreakerOptions&gt;</c> included). The guard is asked in the position of the call
/// among the guards of the container: after the guards that were added before it and before those added later.
/// </para>
/// </remarks>
public static class CircuitBreakerBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = ConnectRetryBuilderExtensions.OWNER;

	/// <summary>The key under which the circuit breaker is recorded in the feature log.</summary>
	internal const string CIRCUIT_BREAKER_KEY = "circuit-breaker";

	/// <summary>Adds the circuit breaker to the connection guards of the container.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The breaker is recorded once for the whole container, under the owner of this package (the full name of its assembly), and a second call changes nothing and says nothing: the registrations are made by the first call only, and the
	/// verb takes no configuration, so there is no other configuration for a second call to ask for. A call from a keyed builder records information that the breaker applies to every credential domain. When another package already holds the key of the
	/// breaker, the call is a problem of the feature log that names this package, and it registers nothing.
	/// </para>
	/// <para>
	/// <b>Options.</b> The options (<see cref="CircuitBreakerOptions"/>) are the options without a name. The verb binds no section of the configuration and the container needs no <c>IConfiguration</c>: <see cref="UpdateCircuitBreaker"/> changes the options from code, and a host
	/// can configure them with the options pattern as any others. They are validated when the host starts, and when the breaker is first created if the host does not start: an invalid value fails with a message that names the option and its limits and never the value. The
	/// options are read once, when the client is first resolved.
	/// </para>
	/// <para>
	/// <b>Position.</b> The guard is registered where this call is made, so it is asked after the guards that were added before and before those that are added later; the first refusal stops the chain. The breaker has no priority of its own.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddCircuitBreaker(this IGovernanceBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, OWNER, FeatureSeams.GOVERNANCE, CIRCUIT_BREAKER_KEY, FeatureScope.Container))
		{
			RegisterBreaker(builder.Services);
		}

		return builder;
	}

	/// <summary>Removes the circuit breaker from the connection guards of the container.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The registrations that <see cref="AddCircuitBreaker"/> and <see cref="UpdateCircuitBreaker"/> made are removed (the guard, the validation of the options, the validator, and every change that was configured), and no other: the guards,
	/// the options and the validators of other packages stay, in their order, and so do the registrations that the host made itself, among them its own configuration of <see cref="CircuitBreakerOptions"/>. The removal takes the registrations out whatever the feature log holds,
	/// so it also does when another package recorded the removal of the breaker without this verb. The breaker is then recorded as removed in the feature log, and can be added again, with the options it has by
	/// default. A guard that was already made by a container that was built is not changed by a removal that comes after; the removal is a change of the registrations. Removing a breaker that is not there is information, not a problem. A call from a keyed builder
	/// is information that it applies to every credential domain.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder RemoveCircuitBreaker(this IGovernanceBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The registrations go first, whatever the log holds; the log then says whether the breaker was in force.
		UnregisterBreaker(builder.Services);
		_ = FeatureOperations.Remove(builder, OWNER, FeatureSeams.GOVERNANCE, CIRCUIT_BREAKER_KEY, FeatureScope.Container);
		return builder;
	}

	/// <summary>Changes the options of the circuit breaker.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <param name="configure">The change; it receives the <see cref="CircuitBreakerOptions"/> of the container.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The change is applied like every other configuration of the options, after the configuration that the host made with the options pattern and after the changes that were registered before it, and the options are read once, when the client is
	/// first resolved; a call after that is not seen. An invalid value fails the validation of the options when the host starts. The call is recorded as an update of the breaker, and it is a problem of the feature log when the breaker has not been added: the change is then
	/// not made, because nothing would read it. When another package holds the key of the breaker the call is recorded and changes nothing here, because there is no breaker of this package for the change to reach. A call from a keyed builder is information that it applies to
	/// every credential domain.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder UpdateCircuitBreaker(this IGovernanceBuilder builder, Action<CircuitBreakerOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		if (FeatureOperations.Update(builder, OWNER, FeatureSeams.GOVERNANCE, CIRCUIT_BREAKER_KEY, FeatureScope.Container) && FindRegistrations(builder.Services) is not null)
		{
			ConfigureOptions(builder.Services, configure);
		}

		return builder;
	}

	/// <summary>Registers the validation of the options of the breaker when the host starts, their validator and the guard, once: a call that finds the record of an earlier call registers nothing.</summary>
	/// <param name="services">The service collection of the container.</param>
	internal static void RegisterBreaker(IServiceCollection services)
	{
		if (FindRegistrations(services) is not null)
		{
			return;
		}

		int start = services.Count;
		_ = services.AddOptions<CircuitBreakerOptions>().ValidateOnStart();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<CircuitBreakerOptions>, CircuitBreakerOptionsValidator>());
		services.AddSingleton<IConnectionGuard>(static provider => new CircuitBreakerGuard(
			provider.GetRequiredService<IOptions<CircuitBreakerOptions>>().Value,
			provider.GetService<TimeProvider>(),
			provider.GetService<NetTillerTelemetry>()?.Meter,
			provider.GetService<ILogger<CircuitBreakerGuard>>()));

		CircuitBreakerRegistrations registrations = new();
		Record(services, start, registrations);
		services.AddSingleton(registrations);
	}

	/// <summary>Removes the registrations that <see cref="RegisterBreaker"/> and <see cref="ConfigureOptions"/> made and the record of them, and nothing else.</summary>
	/// <param name="services">The service collection of the container.</param>
	internal static void UnregisterBreaker(IServiceCollection services)
	{
		if (FindRegistrations(services) is not { } registrations)
		{
			return;
		}

		foreach (ServiceDescriptor descriptor in registrations.Descriptors)
		{
			_ = services.Remove(descriptor);
		}

		_ = services.Remove(services.First(static descriptor => descriptor.ServiceType == typeof(CircuitBreakerRegistrations)));
	}

	// The change is registered after what the breaker registered, and recorded with it when there is a record to add it to.
	private static void ConfigureOptions(IServiceCollection services, Action<CircuitBreakerOptions> configure)
	{
		int start = services.Count;
		_ = services.Configure(configure);
		if (FindRegistrations(services) is { } registrations)
		{
			Record(services, start, registrations);
		}
	}

	// What the registrations added to the collection after position start, except the registrations that every package shares and registers once: the open generic services of the options and the startup validator.
	private static void Record(IServiceCollection services, int start, CircuitBreakerRegistrations registrations)
	{
		for (int index = start; index < services.Count; index++)
		{
			ServiceDescriptor descriptor = services[index];
			if (!descriptor.ServiceType.IsGenericTypeDefinition && descriptor.ServiceType != typeof(IStartupValidator))
			{
				registrations.Descriptors.Add(descriptor);
			}
		}
	}

	private static CircuitBreakerRegistrations? FindRegistrations(IServiceCollection services) =>
		services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(CircuitBreakerRegistrations))?.ImplementationInstance as CircuitBreakerRegistrations;
}
