// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// Extension methods on the governance scope that add the lockout guard to the connection guards of a container, remove it and change its options.
/// </summary>
/// <remarks>
/// <para>
/// The scope is opened with <see cref="FeatureScopeExtensions.ConfigureGovernance"/>. The lockout guard is an item of the governance seam (<see cref="FeatureSeams.GOVERNANCE"/>), the seam on which NetTiller.Core records its connection guards, which
/// holds several items and asks them in the order they were added. Governance belongs to the whole container, not to a credential domain: the guard applies to every domain, whichever builder the verb was called from, and a call from a keyed builder
/// is recorded in the feature log (<see cref="FeatureCatalog"/>) as information that says so, not as a problem.
/// </para>
/// <para>
/// <b>What the guard is.</b> A connection guard (<see cref="IConnectionGuard"/>) that protects the account of a device from being locked by the device itself. Network devices lock an account after a few failed logins; a client that keeps
/// connecting with a password the device has refused makes that happen. The guard counts, for each pair of a device and a set of credentials (the fingerprint that the client hands every guard), the attempts that the device itself refused
/// (<see cref="ConnectionAttemptOutcome.IsDeviceRefusal"/>). When <see cref="LockoutGuardOptions.MaxRefusals"/> of them follow one another, it refuses further attempts for that pair for <see cref="LockoutGuardOptions.Cooldown"/>, before
/// anything is opened: the client raises a <see cref="DeviceAuthenticationException"/> whose failure kind is <see cref="NetTillerFailureKind.LockoutGuard"/> (the type name is kept, because the step layers match type names), with fixed text that holds
/// the reason code <c>lockout.active</c> and no device, user or secret, and the transport is never created. A connection with the pair clears its count, and so does <see cref="ILockoutGuard.Reset"/>. A changed credential starts a new
/// count: a set of credentials with another hash is another pair, which starts at zero, and the pair of the old credentials keeps its own count and its own cooldown (it is not reset), so a return to the old credentials inside the cooldown is still refused.
/// </para>
/// <para>
/// <b>What counts.</b> Only a refusal of the credentials by the device, as the client marks it. Counted are every authentication failure of the SSH library (which includes a refusal by a jump host, whose credentials are not part of the fingerprint,
/// and a failure that an outage of an authentication server causes on the device), the login dialog that asks for the credentials again, and the login of an ASA. A secret that could not be resolved, a decoder or configuration error, a login that timed out, a refused
/// connection, an expired password, the banner with which a device closes a connection, an attempt that was canceled, and an attempt that a later guard refused are not counted: none of them is a failed login on the device. One attempt counts once,
/// however many methods the SSH client tried in it (key, password and keyboard-interactive in turn), so a limit of three can mean up to nine failed logins on a device that counts each method; the owner confirms the limit.
/// </para>
/// <para>
/// <b>The device and the credentials.</b> The device is the identity of the target as the client builds it: its device key, trimmed, when it has one, otherwise host and port. It is not canonical: the name, the address and the device key of one device
/// are three identities with three counts and three leases, so each of them gets the whole limit of refusals. The credentials are the fingerprint, a keyed hash that is stable for the process and covers the user name, the password, the enable secret,
/// the key material and its passphrase: another enable secret is another pair for the same login account, and a key that is replaced in place under the same path keeps its fingerprint and needs a reset. The credential domain is not part of the pair, so
/// the clients of one process that use one device key and the same credentials share a count.
/// </para>
/// <para>
/// <b>After the cooldown.</b> The refusals are still consecutive: the count stays at its limit, the next attempt is allowed, and when the device refuses it the cooldown starts again at once. Only a connection clears the count (or a reset, or the removal of the
/// entry to make room): a count never decays by time, so a refusal that comes a week after the last one is the next one in a row. Attempts that
/// are already in flight when the limit is reached are not stopped; the lease limit of the device bounds how many there can be, and their refusals do not extend the cooldown.
/// </para>
/// <para>
/// <b>Limits.</b> The guard sees the credentials only as a hash, so it cannot tell two passwords of one account apart: the device counts both against the account, the guard counts each password for itself, so a client that alternates
/// between several wrong passwords can still make the device lock the account. The guard counts what this process observes: it keeps its state in memory only, loses it when the process ends, and does not share it with other instances of
/// the application or with another client of the device. A session that the pool hands out again and a session that a caller builds by hand do not connect through the client, so the guard never sees them. A fault inside the observation of an outcome
/// is dropped by the engine and loses the count of that attempt. The number of pairs is bounded (<see cref="LockoutGuardOptions.MaxTrackedEntries"/>, 16384 by default). When the table is full, a new pair may replace only a pair that is not in a cooldown and has
/// not been counted for at least one cooldown, the one counted longest ago (a pair that is tried less often than once per cooldown gains little from the guard, so it may be replaced); when there is none, the new pair is not counted and fails open, and the
/// entries keep their counts. So a fleet that is larger than the table is not guarded as a whole until entries become idle. Set <see cref="LockoutGuardOptions.MaxTrackedEntries"/> at least to the number of devices that can fail with a bad credential within one
/// sweep; both modes are reported (see <b>Telemetry</b>). A refusal of a jump host counts against the pair of the target, so after the password of a jump host
/// was rotated each target needs <see cref="ILockoutGuard.Reset"/>.
/// A probe of a device (<see cref="INetTillerClient.TestConnectionAsync"/>) reports a refusal of the guard as data, with the exception type name <c>DeviceAuthenticationException</c> as its error kind, and the probe results of the step layers, which carry only that type name, read it as an authentication failure; only a caller that holds the exception sees the failure kind <see cref="NetTillerFailureKind.LockoutGuard"/>.
/// </para>
/// <para>
/// <b>Telemetry.</b> The guard counts, on the meter of NetTiller and when the container has the telemetry of NetTiller: <c>nettiller.lockout.locks</c> (a pair reached the limit and its cooldown started, which includes the lock that follows the first refusal after a cooldown),
/// <c>nettiller.lockout.refusals</c> (an attempt was refused because its pair is locked) and <c>nettiller.lockout.overflows</c> (a pair that was refused by the device for the first time met a full table; its one tag is the outcome <c>replaced</c> or <c>untracked</c>, the second meaning that the
/// pair is not counted and its device fails open). The first two have no tag. The instruments are declared in the catalogue of the package (<see cref="ResilienceInstruments"/>), and a device, a user or a credential is never a tag. The guard writes two Warning messages, to the logger of the container
/// for the guard (<c>ILogger&lt;T&gt;</c>) when there is one: a pair was locked (event id 14005, with the limit and the cooldown) and the table is full and a pair was not counted (14006, with the capacity), the second once for each episode, never for an attempt. No message names a
/// device, a user or a fingerprint, and a fault of a listener or a logger never changes a decision (the counters and the messages are written by separate steps, so a fault of one never takes away the other). Messages are episode-based and written outside the lock: an episode of a full table ends whenever a newcomer is admitted again, so a sustained flood of pairs that arrive staggered can still write about one warning for each slot that was freed (a floor of one message for each cooldown is a possible later bound). The counters are not bounded this way: every occurrence is one measurement.
/// </para>
/// <para>
/// <b>Registrations.</b> The guard is one item under the fixed key <c>lockout-guard</c>. It is registered directly, as a service of its own that the package keeps internal, and not through
/// <see cref="GovernanceBuilderExtensions.AddConnectionGuard{T}(IGovernanceBuilder)"/>, which would write a second record of the feature log that belongs to NetTiller.Core and which removes a guard by its type, whoever added it. Every registration
/// is recorded in the service collection (<see cref="LockoutRegistrations"/>) so the verb that removes the guard takes out exactly them, and the registrations that other packages made stay.
/// </para>
/// </remarks>
public static class LockoutGuardBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = ConnectRetryBuilderExtensions.OWNER;

	/// <summary>The key under which the lockout guard is recorded in the feature log.</summary>
	internal const string LOCKOUT_GUARD_KEY = "lockout-guard";

	/// <summary>Adds the lockout guard to the connection guards of the container.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The guard is recorded once for the whole container, under the owner of this package (the full name of its assembly), and a second call changes nothing: the verb takes no configuration, so there is nothing
	/// a second call could ask for differently. A call from a keyed builder records information that the guard applies to every credential domain. When another package already holds the key of the guard, the call is a problem of the feature
	/// log that names this package, and it registers nothing. The guard is asked in the order in which the connection guards were added.
	/// </para>
	/// <para>
	/// <b>What is registered.</b> The options (<see cref="LockoutGuardOptions"/>), their validation at application start and their validator; the guard, as the connection guard of the container; and the control surface
	/// (<see cref="ILockoutGuard"/>), which is the same instance. The options are changed with <see cref="UpdateLockoutGuard"/> and read when the guard is first resolved. The guard reads the time from the <see cref="TimeProvider"/> of the container.
	/// See the remarks of the class for what the guard counts, what it does not protect against and how a refusal reaches the caller.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddLockoutGuard(this IGovernanceBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, OWNER, FeatureSeams.GOVERNANCE, LOCKOUT_GUARD_KEY, FeatureScope.Container))
		{
			RegisterGuard(builder.Services);
		}

		return builder;
	}

	/// <summary>Removes the lockout guard from the connection guards of the container.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The registrations that <see cref="AddLockoutGuard"/> and <see cref="UpdateLockoutGuard"/> made are removed (the guard, its control surface, the options and their validation, the validator, and every change
	/// made to the options), and no other: the connection guards of other packages, the options and the validators of other packages stay, and so do the registrations that the host made itself. The guard is then recorded as removed in the feature log,
	/// and can be added again. A guard that was already made by a container that was built is not changed by a removal that comes after; the removal is a change of the registrations. Removing a guard that is not there is information, not a problem.
	/// A call from a keyed builder is information that it applies to every credential domain.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder RemoveLockoutGuard(this IGovernanceBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The registrations go first, whatever the log holds; the log then says whether the guard was in force.
		UnregisterGuard(builder.Services);
		_ = FeatureOperations.Remove(builder, OWNER, FeatureSeams.GOVERNANCE, LOCKOUT_GUARD_KEY, FeatureScope.Container);
		return builder;
	}

	/// <summary>Changes the options of the lockout guard.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <param name="configure">The change; it receives the <see cref="LockoutGuardOptions"/> of the container.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The change is applied like every other configuration of the options, after the changes that were registered before it, and the options are read once, when the guard is first resolved; a call after that is not
	/// seen. An invalid value fails the validation of the options at application start. Updating a guard that was never added is a problem of the feature log that names this package: the change is not made and nothing is registered. A change is
	/// recorded with the guard, so removing the guard removes it. A call from a keyed builder is information that it applies to every credential domain.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder UpdateLockoutGuard(this IGovernanceBuilder builder, Action<LockoutGuardOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		if (FeatureOperations.Update(builder, OWNER, FeatureSeams.GOVERNANCE, LOCKOUT_GUARD_KEY, FeatureScope.Container))
		{
			ConfigureOptions(builder.Services, configure);
		}

		return builder;
	}

	/// <summary>Registers the options of the guard, their validation when the host starts, their validator, the guard and its control surface, once: a call that finds the record of an earlier call registers nothing.</summary>
	/// <param name="services">The service collection of the container.</param>
	internal static void RegisterGuard(IServiceCollection services)
	{
		if (FindRegistrations(services) is not null)
		{
			return;
		}

		int start = services.Count;
		_ = services.AddOptions<LockoutGuardOptions>().ValidateOnStart();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<LockoutGuardOptions>, LockoutGuardOptionsValidator>());
		services.AddSingleton(static provider => new DeviceLockoutGuard(
			provider.GetRequiredService<IOptions<LockoutGuardOptions>>().Value,
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			provider.GetService<NetTillerTelemetry>()?.Meter,
			provider.GetService<ILogger<DeviceLockoutGuard>>()));
		services.AddSingleton<IConnectionGuard>(static provider => provider.GetRequiredService<DeviceLockoutGuard>());
		services.AddSingleton<ILockoutGuard>(static provider => provider.GetRequiredService<DeviceLockoutGuard>());

		LockoutRegistrations registrations = new();
		Record(services, start, registrations);
		services.AddSingleton(registrations);
	}

	/// <summary>Removes the registrations that <see cref="RegisterGuard"/> and the updates made and the record of them, and nothing else.</summary>
	/// <param name="services">The service collection of the container.</param>
	internal static void UnregisterGuard(IServiceCollection services)
	{
		if (FindRegistrations(services) is not { } registrations)
		{
			return;
		}

		foreach (ServiceDescriptor descriptor in registrations.Descriptors)
		{
			_ = services.Remove(descriptor);
		}

		_ = services.Remove(services.First(static descriptor => descriptor.ServiceType == typeof(LockoutRegistrations)));
	}

	// The change is registered after what the guard registered, and recorded with it when there is a record to add it to.
	private static void ConfigureOptions(IServiceCollection services, Action<LockoutGuardOptions> configure)
	{
		int start = services.Count;
		_ = services.Configure(configure);
		if (FindRegistrations(services) is { } registrations)
		{
			Record(services, start, registrations);
		}
	}

	// What the registrations added to the collection after position start, except the registrations that every package shares and registers once: the open generic services of the options and the startup validator.
	private static void Record(IServiceCollection services, int start, LockoutRegistrations registrations)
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

	private static LockoutRegistrations? FindRegistrations(IServiceCollection services) =>
		services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(LockoutRegistrations))?.ImplementationInstance as LockoutRegistrations;
}
