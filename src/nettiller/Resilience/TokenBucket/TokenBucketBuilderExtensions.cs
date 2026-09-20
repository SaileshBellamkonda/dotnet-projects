// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience.TokenBucket;

/// <summary>
/// Extension methods on the governance scope that add a token bucket to the connection guards of a container, change its options and remove it again.
/// </summary>
/// <remarks>
/// <para>
/// The scope is opened with <see cref="FeatureScopeExtensions.ConfigureGovernance"/>. The token bucket is an item of the governance seam (<see cref="FeatureSeams.GOVERNANCE"/>), which holds several items and runs them in the order they were added, and it is a connection guard
/// (<see cref="IConnectionGuard"/>): the client asks it before every attempt to connect, together with the other guards of the container, in registration order, and every guard must allow. Governance belongs to the whole container, not to a credential domain: the bucket applies
/// to every domain, whichever builder the verb was called from, and a call from a keyed builder is recorded in the feature log (<see cref="FeatureCatalog"/>) as information that says so, not as a problem.
/// </para>
/// <para>
/// <b>What the bucket does.</b> It keeps a bucket of attempts for every credential domain, site and device (<see cref="TokenBucketOptions"/>: the key, the size and the rate); the bucket of a device is shared by every caller of it. Each attempt to connect takes one token; a bucket that has none refuses the attempt, as
/// <see cref="ConnectionRefusal.Busy"/> with the reason code <c>ratelimit.exhausted</c> (the client raises a <see cref="DeviceBusyException"/> with fixed text that names the reason code and nothing else, and no connection is opened), and the allowance comes back one token
/// at a time as the clock of the container passes (<see cref="TokenBucketOptions.RefillInterval"/>). An attempt that a later guard refused (<see cref="ConnectionAttemptResult.NotAttempted"/>) gives its token back, so a refusal by another guard costs nothing; an attempt that failed,
/// that the caller canceled (also when it was canceled while a later guard was deciding: the outcome does not tell the two apart) or that connected keeps it, because the device may have been contacted. A session that the pool hands out again is not a connect and is never limited. The time is read from the <see cref="TimeProvider"/> of the container, so a test that fakes it moves the allowance without waiting.
/// </para>
/// <para>
/// <b>It fails closed, and its table is bounded.</b> A bucket that cannot decide (the function that finds the site throws) refuses the attempt with the reason code <c>ratelimit.failed</c>, with the same fixed text; nothing that went wrong is in the text. The table keeps at most
/// <see cref="TokenBucketOptions.MaxKeys"/> buckets: a full bucket is dropped to make room (it cannot be told from a new one), and when none is full the attempt for a device that has no bucket is refused with <c>ratelimit.saturated</c> until one is. A refusal never
/// reaches the transport. The cancellation of the caller is not a refusal: it reaches the caller as it is, and takes no token.
/// </para>
/// <para>
/// <b>Telemetry.</b> Each refusal by the bucket (all three reason codes, a saturated table included) is counted by the instrument <c>nettiller.ratelimit.rejected</c> on the meter of NetTiller (unit <c>{attempt}</c>), when the container has the telemetry of NetTiller; the counter has no tag, so it has
/// no series per device, and it is declared once, with the instruments of the other guards, in the catalogue of the package (<see cref="ResilienceInstruments"/>). The bucket writes one log message, when the table has no room for a device that has no bucket (event id 14001, Warning, with the capacity of the table as its only value), once for each
/// episode of saturation and never for a refusal; a logger of the container for the guard (<c>ILogger&lt;T&gt;</c>) receives it, and a container without one writes nothing. The message and the counters carry no device, host or credential, and a fault of a listener of the meter or of the logger never changes a decision: the refusal stays the one that was decided (it never turns into a failure of the guard), and the count and the message are written by separate steps. The message is episode-based and written outside the lock: an episode ends whenever a device without a bucket is admitted again, so a sustained flood of devices that arrive staggered while buckets are freed one by one can still write about one warning for each freed bucket (a floor of one message for each interval is a possible later bound). The bucket starts no span.
/// </para>
/// <para>
/// <b>The registrations</b> (the options, their validation when the host starts, their validator and the guard) are made once, by the first call, and are recorded in the service collection (<see cref="BucketRegistrations"/>), so a second call changes nothing and the verb that removes
/// the bucket takes out exactly them, and the registrations that other packages made stay. The guard is registered directly and not through <see cref="GovernanceBuilderExtensions.AddConnectionGuard{T}"/>, which would record the guard under the owner of NetTiller.Core and which removes a guard by its type:
/// the guards that NetTiller.Core or a host adds are recorded under keys of their own, so removing one of them never removes the bucket, and removing the bucket never removes one of them.
/// </para>
/// </remarks>
public static class TokenBucketBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = ConnectRetryBuilderExtensions.OWNER;

	/// <summary>The key under which the token bucket is recorded in the feature log.</summary>
	internal const string TOKEN_BUCKET_KEY = "token-bucket";

	/// <summary>Adds the token bucket to the connection guards of the container.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The bucket is recorded once for the whole container, under the owner of this package (the full name of its assembly), and a second call changes nothing: the registrations are made by the first call only. A call from a keyed builder records
	/// information that the bucket applies to every credential domain. When another package already holds the key of the bucket, the call is a problem of the feature log that names this package, and it registers nothing.
	/// </para>
	/// <para>
	/// <b>Options.</b> The options (<see cref="TokenBucketOptions"/>) are the options without a name. <see cref="UpdateTokenBucket"/> changes them from code, and a host can bind them from configuration with <c>services.Configure&lt;TokenBucketOptions&gt;(section)</c>; the verb
	/// binds no section itself, so it does not need <c>IConfiguration</c>. They are validated when the host starts, and when the guard is first used if the host does not start: an invalid value fails with a message that names the option and its limits and never the value.
	/// </para>
	/// <para>
	/// <b>Position.</b> The guard is registered where this call is made, so it is asked after the guards that were added before and before those that are added later. The bucket has no priority of its own.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddTokenBucket(this IGovernanceBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, OWNER, FeatureSeams.GOVERNANCE, TOKEN_BUCKET_KEY, FeatureScope.Container))
		{
			RegisterBucket(builder.Services);
		}

		return builder;
	}

	/// <summary>Removes the token bucket from the connection guards of the container.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The registrations that <see cref="AddTokenBucket"/> and <see cref="UpdateTokenBucket"/> made are removed (the guard, the validation of the options, the validator and the changes of the options that <see cref="UpdateTokenBucket"/> made), and no other: the guards,
	/// the options and the validators of other packages stay, and so do the registrations that the host made itself (a <c>services.Configure&lt;TokenBucketOptions&gt;</c> of the host stays, and is read again if the bucket is added again). The bucket is then recorded as removed in the feature log, and can be added again.
	/// A guard that a container that was built already made is not changed by a removal that comes after: the removal is a change of the registrations. When another package holds the key, this package has registered nothing and the call takes nothing out. Removing a bucket that is not there is information, not a problem. A call from a keyed builder is information that it applies to every credential domain.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder RemoveTokenBucket(this IGovernanceBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The registrations go first, whatever the log holds; the log then says whether the bucket was in force.
		UnregisterBucket(builder.Services);
		_ = FeatureOperations.Remove(builder, OWNER, FeatureSeams.GOVERNANCE, TOKEN_BUCKET_KEY, FeatureScope.Container);
		return builder;
	}

	/// <summary>Changes the options of the token bucket.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <param name="configure">The change; it receives the <see cref="TokenBucketOptions"/> of the container.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The change is applied like every other configuration of the options, after the changes that were registered before it, and the options are read once, when the guard is first used; a call after that is not seen. An invalid value fails the validation of the options.
	/// The call is recorded as an update of the bucket, and it is a problem of the feature log when the bucket has not been added: the change is then not made, because nothing would read it. The change is not made either when another package holds the key of the bucket. A call from a keyed builder is information that it applies to every credential domain.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder UpdateTokenBucket(this IGovernanceBuilder builder, Action<TokenBucketOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		if (FeatureOperations.Update(builder, OWNER, FeatureSeams.GOVERNANCE, TOKEN_BUCKET_KEY, FeatureScope.Container))
		{
			ConfigureOptions(builder.Services, configure);
		}

		return builder;
	}

	/// <summary>Registers the options of the bucket, their validation when the host starts, their validator and the guard, once: a call that finds the record of an earlier call registers nothing.</summary>
	/// <param name="services">The service collection of the container.</param>
	internal static void RegisterBucket(IServiceCollection services)
	{
		if (FindRegistrations(services) is not null)
		{
			return;
		}

		int start = services.Count;
		_ = services.AddOptions<TokenBucketOptions>().ValidateOnStart();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TokenBucketOptions>, TokenBucketOptionsValidator>());
		services.AddSingleton<IConnectionGuard>(static provider => new TokenBucketGuard(
			provider.GetRequiredService<IOptions<TokenBucketOptions>>().Value,
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			CreateCounter(provider.GetService<NetTillerTelemetry>()),
			provider.GetService<ILogger<TokenBucketGuard>>()));

		BucketRegistrations registrations = new();
		Record(services, start, registrations);
		services.AddSingleton(registrations);
	}

	/// <summary>Removes the registrations that <see cref="RegisterBucket"/> and <see cref="ConfigureOptions"/> made and the record of them, and nothing else.</summary>
	/// <param name="services">The service collection of the container.</param>
	internal static void UnregisterBucket(IServiceCollection services)
	{
		if (FindRegistrations(services) is not { } registrations)
		{
			return;
		}

		foreach (ServiceDescriptor descriptor in registrations.Descriptors)
		{
			_ = services.Remove(descriptor);
		}

		_ = services.Remove(services.First(static descriptor => descriptor.ServiceType == typeof(BucketRegistrations)));
	}

	// The counter of refusals lives on the meter of NetTiller, next to the instruments of the engine, and is created from the declaration of the package (the one place that names it); a container without the telemetry of NetTiller counts nothing.
	private static Counter<long>? CreateCounter(NetTillerTelemetry? telemetry) =>
		telemetry is null ? null : ResilienceInstruments.RateLimitRejected.CreateCounter(telemetry.Meter);

	// The change is registered after what the bucket registered, and recorded with it.
	private static void ConfigureOptions(IServiceCollection services, Action<TokenBucketOptions> configure)
	{
		// Nothing reads a change of the options when this package did not add the bucket (another package holds the key of the item): the change would be a registration that no removal takes out.
		if (FindRegistrations(services) is not { } registrations)
		{
			return;
		}

		int start = services.Count;
		_ = services.Configure(configure);
		Record(services, start, registrations);
	}

	// What the registrations added to the collection after position start, except the registrations that every package shares and registers once: the open generic services of the options and the startup validator.
	private static void Record(IServiceCollection services, int start, BucketRegistrations registrations)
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

	private static BucketRegistrations? FindRegistrations(IServiceCollection services) =>
		services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(BucketRegistrations))?.ImplementationInstance as BucketRegistrations;
}
