// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Extension methods on the governance scope that add a hash-chained audit to the governance of a container and remove it.
/// </summary>
/// <remarks>
/// <para>
/// The scope is opened with <see cref="FeatureScopeExtensions.ConfigureGovernance"/>. The hash-chained audit is an item of the governance seam (<see cref="FeatureSeams.GOVERNANCE"/>), the seam on which NetTiller.Core records its own audit
/// sinks, and which holds several items and runs them in the order they were added. Governance belongs to the whole container, not to a credential domain: the audit applies to every domain, whichever builder the verb was called from, and a call
/// from a keyed builder is recorded in the feature log (<see cref="FeatureCatalog"/>) as information that says so, not as a problem. The sink is shared by every credential domain and writes one chain for all of them; it never sees the failure mode of a domain
/// (<see cref="AuditFailureMode"/>), which the audit filter of the core applies to what the sink throws.
/// </para>
/// <para>
/// <b>What the audit is.</b> An audit sink (<see cref="IAuditSink"/>) that writes one record for each audit event of the container: the index of the record in the chain, the SHA-256 hash of the record before it (a fixed value for the first), every member of the event
/// (the dry-run marker included) and the hash of all of them, as one line of NDJSON, appended to a destination that the host supplies and flushed before the call returns. An event holds no command text, so a record never does. A host verifies a destination, or a stream
/// of lines, with <see cref="AuditChainVerifier"/>: an edited, deleted, moved, repeated or inserted record is reported with the index of the first record that is wrong and a fixed reason. <b>The limits are those of a plain hash chain:</b> records cut off the end cannot be
/// detected from the chain alone, and whoever can write the destination can change a record and chain the records after it again; the head of the chain (<see cref="IAuditChainStatus.Head"/>, and <see cref="AuditChainVerification.Head"/> for a destination) holds the count
/// and the hash that a host keeps outside the destination to catch both. A chain that is not anchored shows that the lines the verifier sees agree with one another, not who wrote them, that none is missing or that nothing was removed: whoever can write the destination can append
/// a record, or write a whole chain.
/// </para>
/// <para>
/// <b>The destination.</b> The verb takes a factory of a <see cref="Stream"/>, not a path, so the package never touches the file system and no path can come from untrusted input through it. The host decides how the destination is opened; for a file, open it append-only,
/// for example <c>() =&gt; new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read)</c>, with a path of its own configuration and a directory that only the service can write. The factory is called at the first record, not by the verb, and again at the next record
/// when it fails. The sink appends at the end of a destination that can be sought, whatever the position of the stream that the host gives it (a file that is opened without append does not have its records overwritten); a destination that cannot be sought is written at its current position. The sink owns the stream it gets, flushes it after every record and disposes it when the container is disposed, after the record that is being written, for at most five seconds (see the remarks of the sink): a destination that hangs is then left alone. A destination
/// that cannot be opened or written fails every event with the exception that it throws, and the core logs the failure of an event that is not the start of an operation once and goes on (see the remarks of the sink); it never fails the host or the resolution of the client.
/// When the chain starts at the genesis, a destination that can be sought and holds data is refused as one that cannot be opened and nothing is written to it: a host that wants a new chain gives a new or an empty destination, and a host that continues a chain gives the head.
/// A destination that cannot be sought, such as a stream to a network sink, cannot be checked. A destination has one writer: a second process or container that appends to it forks the chain.
/// </para>
/// <para>
/// <b>Restart.</b> A chain is continued, not found: a host that writes to a destination that already holds records verifies it with <see cref="AuditChainVerifier"/> and hands the head to the overload of the verb that takes it, which then numbers the next record from the
/// count and links it to the hash. A host that does not hand it over, to a destination that can be sought and holds data, has the destination refused (see above). After a crash, or a write that failed, the last line can be torn: the verifier reports it as a record that is not well formed
/// and <see cref="AuditChainVerification.ValidByteLength"/> is the length of the records before it, so the host cuts the destination to that length and then continues from <see cref="AuditChainVerification.Head"/>; it cuts only when the bytes after that length are one partial last line: a failure in the middle of the file (a corruption, an edit, a byte-order mark, which gives a length of zero) would delete every record after it, so it keeps a copy and looks first. A host that continues without cutting writes the next record
/// onto the torn bytes, and the chain verifies no further than that line. A tear that lost only the line feed of the last record verifies as valid, with a length that holds no line feed, and the next record would be written onto its end: a host checks that the destination ends
/// with a line feed before it appends. Whether a destination that can be read and sought should be continued without the host's help is left to the owner.
/// </para>
/// <para>
/// <b>Queue and durability (owner-vetoable).</b> The pending records are bounded by <see cref="AuditChainOptions.MaxPendingRecords"/>. The sink appends before it returns, so a call that returns without throwing has written and flushed its record, except that an event that is not a start and is dropped completes without throwing and is counted, and a call that waits has not: queue
/// acceptance is not durability, and the calls that are waiting, with the record that is being written, are lost when the process ends. When the limit is reached the event of a start is refused at once (the call throws, so that a domain that fails closed refuses the operation)
/// and any other event is dropped at once and counted (<see cref="IAuditChainStatus.DroppedRecords"/>), so the operation is not slowed. A dropped event leaves no trace in the destination (the index of a record is the chain's own and is given when the record is appended): only <see cref="IAuditChainStatus.DroppedRecords"/>, which is in memory and lost when
/// the process ends, counts it. A start with no end record therefore means that the outcome of the operation is unknown, never that the operation did not run.
/// </para>
/// <para>
/// <b>Key and registrations.</b> The audit is recorded under one fixed key, <c>hash-chained-audit</c>: a container holds one chain, and a fixed key is what lets a verb remove it without being given a type or an instance again. The sink is registered directly, as a service
/// of its own that the package keeps internal, and not through <see cref="GovernanceBuilderExtensions.AddAuditSink(IGovernanceBuilder, IAuditSink)"/>, which would write a second record of the feature log that belongs to NetTiller.Core and which removes a sink by its type, whoever added
/// it: the audit sinks that NetTiller.Core adds are recorded under keys of their own, so removing one of them never removes this audit, and removing this audit never removes one of them. Every registration is recorded in the service collection (<see cref="ChainRegistrations"/>) so the
/// verb that removes the audit takes out exactly them, and the registrations that other packages made stay. The record keeps the destination and the head of the first call, which is how a second call is judged: the same destination (the same delegate) and the same head
/// change nothing, and another destination or head is a problem of the feature log.
/// </para>
/// </remarks>
public static class AuditChainBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Governance.AuditChain";

	/// <summary>The key under which the hash-chained audit is recorded in the feature log.</summary>
	internal const string HASH_CHAINED_AUDIT_KEY = "hash-chained-audit";

	/// <summary>The configuration section the options of the audit are bound from.</summary>
	internal const string SECTION_PATH = "NetTiller:Governance:AuditChain";

	/// <summary>The text of the problem that a second call with another destination or another head records: fixed, it names no value.</summary>
	internal const string ANOTHER_DESTINATION = "The hash-chained audit is already in force with another destination or another head; this call changes nothing and the first call stays in force.";

	/// <summary>Adds the hash-chained audit to the governance of the container, writing a chain that starts now to the destination.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <param name="destination">Opens the destination of the chain: a stream that can be written, which the sink owns from then on, flushes after every record and disposes with the container. Open a file append-only. It is called at the first record and again at the next record when it fails, never by this verb.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="destination"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The audit is recorded once for the whole container, under the owner of this package (the full name of its assembly), and a second call with the same destination (the same delegate: a lambda that is written again is another delegate) and
	/// the same head, through either overload, changes nothing. A second call with another destination or another head is a problem of the feature log, which fails the start of the host, and the first call stays in force: its factory is the only one that is ever called. A call from a keyed builder records information that the audit applies to every credential domain. When another package already holds the key of the audit, the call is a problem of the feature log that names this
	/// package, and it registers nothing.
	/// </para>
	/// <para>
	/// <b>Options.</b> The limit of pending records (<see cref="AuditChainOptions"/>) is bound from the section <c>NetTiller:Governance:AuditChain</c>, so the container must provide <c>IConfiguration</c> (every ASP.NET Core and Generic Host application does), and is validated when
	/// the host starts: an invalid value fails the start with a message that names the option and its limits and never the value.
	/// </para>
	/// <para>
	/// <b>What is registered.</b> The options, their binding, their validation at start and their validator; the sink, under its own internal type and as the audit sink of the container; and the status of the chain (<see cref="IAuditChainStatus"/>), which is the same instance. A
	/// destination that already holds records is continued with <see cref="AddHashChainedAudit(IGovernanceBuilder, Func{Stream}, AuditChainHead)"/>. See the remarks of the class for the destination, the queue, what the audit proves and what it cannot.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddHashChainedAudit(this IGovernanceBuilder builder, Func<Stream> destination) => AddHashChainedAudit(builder, destination, AuditChainHead.Genesis);

	/// <summary>Adds the hash-chained audit to the governance of the container, continuing the chain that the destination already holds.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <param name="destination">Opens the destination of the chain; see <see cref="AddHashChainedAudit(IGovernanceBuilder, Func{Stream})"/>. For a continued chain, open it append-only at its end.</param>
	/// <param name="continueFrom">The head of the chain that the destination holds, from <see cref="AuditChainVerification.Head"/> of a verification of it: the next record gets the index that is its count and names its hash. Pass <see cref="AuditChainHead.Genesis"/> for a chain that starts now.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="destination"/> or <paramref name="continueFrom"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The rules are those of <see cref="AddHashChainedAudit(IGovernanceBuilder, Func{Stream})"/>, and the audit is the same item whichever overload added it, so a second call is judged as there. The head is trusted as it is given: a host that hands over a head that does not
	/// belong to the destination makes a chain that the verifier reports at the first record of the new run.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddHashChainedAudit(this IGovernanceBuilder builder, Func<Stream> destination, AuditChainHead continueFrom)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(destination);
		ArgumentNullException.ThrowIfNull(continueFrom);

		if (FeatureOperations.Add(builder, OWNER, FeatureSeams.GOVERNANCE, HASH_CHAINED_AUDIT_KEY, FeatureScope.Container))
		{
			RegisterChain(builder.Services, destination, continueFrom);
		}
		else if (FindRegistrations(builder.Services) is { } registered && !registered.Matches(destination, continueFrom))
		{
			// The audit is in force with what the first call asked for; a second call that asks for another destination or head is a problem, not a quiet change that is ignored.
			_ = builder.RecordFinding(FeatureSeams.GOVERNANCE, HASH_CHAINED_AUDIT_KEY, FeatureSeverity.Problem, ANOTHER_DESTINATION, OWNER);
		}

		return builder;
	}

	/// <summary>Removes the hash-chained audit from the governance of the container.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The registrations that <see cref="AddHashChainedAudit(IGovernanceBuilder, Func{Stream})"/> made are removed (the sink, its status, the binding and the validation of the options, the validator), and no other: the audit sinks, the options and the
	/// validators of other packages stay, and so do the registrations that the host made itself. The audit is then recorded as removed in the feature log, and can be added again. A sink that was already made by a container that was built is not changed by a removal that comes
	/// after; the removal is a change of the registrations. Removing an audit that is not there is information, not a problem. A call from a keyed builder is information that it applies to every credential domain.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder RemoveHashChainedAudit(this IGovernanceBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The registrations go first, whatever the log holds; the log then says whether the audit was in force.
		UnregisterChain(builder.Services);
		_ = FeatureOperations.Remove(builder, OWNER, FeatureSeams.GOVERNANCE, HASH_CHAINED_AUDIT_KEY, FeatureScope.Container);
		return builder;
	}

	/// <summary>Registers the options of the audit, their binding to the configuration section, their validation when the host starts, their validator, the sink and its status, once: a call that finds the record of an earlier call registers nothing.</summary>
	/// <param name="services">The service collection of the container.</param>
	/// <param name="destination">Opens the destination of the chain.</param>
	/// <param name="continueFrom">The head the chain continues from.</param>
	internal static void RegisterChain(IServiceCollection services, Func<Stream> destination, AuditChainHead continueFrom)
	{
		if (FindRegistrations(services) is not null)
		{
			return;
		}

		int start = services.Count;
		_ = services.AddOptions<AuditChainOptions>().BindConfiguration(SECTION_PATH).ValidateOnStart();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<AuditChainOptions>, AuditChainOptionsValidator>());
		services.AddSingleton(provider => new HashChainedAuditSink(destination, continueFrom, provider.GetRequiredService<IOptions<AuditChainOptions>>().Value.MaxPendingRecords, provider.GetService<TimeProvider>()));
		services.AddSingleton<IAuditSink>(static provider => provider.GetRequiredService<HashChainedAuditSink>());
		services.AddSingleton<IAuditChainStatus>(static provider => provider.GetRequiredService<HashChainedAuditSink>());

		ChainRegistrations registrations = new(destination, continueFrom);
		Record(services, start, registrations);
		services.AddSingleton(registrations);
	}

	/// <summary>Removes the registrations that <see cref="RegisterChain"/> made and the record of them, and nothing else.</summary>
	/// <param name="services">The service collection of the container.</param>
	internal static void UnregisterChain(IServiceCollection services)
	{
		if (FindRegistrations(services) is not { } registrations)
		{
			return;
		}

		foreach (ServiceDescriptor descriptor in registrations.Descriptors)
		{
			_ = services.Remove(descriptor);
		}

		_ = services.Remove(services.First(static descriptor => descriptor.ServiceType == typeof(ChainRegistrations)));
	}

	// What the registrations added to the collection after position start, except the registrations that every package shares and registers once: the open generic services of the options and the startup validator.
	private static void Record(IServiceCollection services, int start, ChainRegistrations registrations)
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

	private static ChainRegistrations? FindRegistrations(IServiceCollection services) =>
		services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(ChainRegistrations))?.ImplementationInstance as ChainRegistrations;
}
