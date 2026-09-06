// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The records, the findings and the requirements that the verbs wrote to a service collection, in the order they were written.
/// </summary>
/// <remarks>
/// <para>
/// One log lives in a service collection, found by looking for its instance among the descriptors (the collection is the only state a builder has), and it is also registered as a singleton so that the validators and
/// the <see cref="FeatureCatalog"/> read the same instance. The log is written while the container is configured, on one thread; the lock only makes the snapshots consistent for a reader on another thread.
/// </para>
/// <para>
/// The log keeps what happened and nothing else. Which features are in force is computed from the records when it is asked for (<see cref="Effective"/>), so the answer does not depend on the order in which
/// readers and writers ran. The rules are those of <see cref="FeatureCatalog"/>. The findings are written beside the records, by <see cref="FeatureOperations"/> for the verbs of NetTiller.Core and by
/// <see cref="FeatureRecording.RecordFinding{TBuilder}"/> for any other verb, and <see cref="FeatureValidator"/> fails the validation of the options while one of them is a problem.
/// </para>
/// <para>
/// A record that a default group of NetTiller.Core wrote (<see cref="AddDefault"/>) is marked as a default, for as long as it is the record that put its item in force. It is an ordinary record for the catalog; the mark only tells
/// <see cref="FeatureOperations.Select"/> that the item in force is the choice of the library and not the selection of a builder, which a selection from any builder takes the place of.
/// </para>
/// </remarks>
internal sealed class FeatureLog
{
	private readonly Lock _gate = new();

	private readonly List<FeatureRecord> _history = [];

	private readonly List<FeatureFinding> _findings = [];

	private readonly List<FeatureRequirement> _requirements = [];

	private readonly Dictionary<string, Type> _typeKeys = new(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<int> _settled = [];

	private readonly HashSet<int> _defaults = [];

	private int _writing;

	private int _driverRegistryComposed;

	/// <summary>Gets the records, in the order they were written.</summary>
	/// <value>A snapshot.</value>
	internal IReadOnlyList<FeatureRecord> History
	{
		get
		{
			lock (_gate)
			{
				return [.. _history];
			}
		}
	}

	/// <summary>Gets the findings, in the order they were written.</summary>
	/// <value>A snapshot.</value>
	internal IReadOnlyList<FeatureFinding> Findings
	{
		get
		{
			lock (_gate)
			{
				return [.. _findings];
			}
		}
	}

	/// <summary>Gets the problems that nothing has settled: the findings that fail the validation of the options.</summary>
	/// <value>A snapshot, in the order the findings were written. A problem that a later update of the host settled (<see cref="Settle(string, string)"/>) is still in <see cref="Findings"/>, as part of the history, and is not in this list.</value>
	internal IReadOnlyList<FeatureFinding> OpenProblems
	{
		get
		{
			lock (_gate)
			{
				return [.. _findings.Where((finding, index) => finding.Severity == FeatureSeverity.Problem && !_settled.Contains(index))];
			}
		}
	}

	/// <summary>Gets the requirements, in the order they were stated.</summary>
	/// <value>A snapshot, without repeats.</value>
	internal IReadOnlyList<FeatureRequirement> Requirements
	{
		get
		{
			lock (_gate)
			{
				return [.. _requirements];
			}
		}
	}

	/// <summary>Finds the log of a service collection without creating it.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The log of <paramref name="services"/>, or <see langword="null"/> when nothing was recorded in it.</returns>
	internal static FeatureLog? Find(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		foreach (ServiceDescriptor descriptor in services)
		{
			if (descriptor.ServiceType == typeof(FeatureLog) && descriptor.ImplementationInstance is FeatureLog existing)
			{
				return existing;
			}
		}

		return null;
	}

	/// <summary>Registers the catalog of the features, which reads the log of the container, or an empty one when the container has none.</summary>
	/// <param name="services">The service collection.</param>
	/// <remarks>
	/// <para>
	/// <c>AddNetTiller</c> calls this, so a container built over a collection that NetTiller was added to can resolve the catalog also when no verb has written to the log. A collection that nothing was written to has no log,
	/// and so no hook, no check and no validator: the catalog is empty then. The default groups of NetTiller.Core record themselves in the first <c>AddNetTiller</c>, so a collection that NetTiller was added to has a log; the empty
	/// catalog is the catalog of a collection whose defaults record nothing. A write creates the log (<see cref="ForWriting"/>) and the catalog registered here reads it.
	/// </para>
	/// </remarks>
	internal static void RegisterCatalog(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddSingleton(static provider => new FeatureCatalog(provider.GetService<FeatureLog>() ?? new FeatureLog()));
	}

	/// <summary>Finds the log of a service collection, or creates and registers it together with the catalog over it.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The log of <paramref name="services"/>.</returns>
	internal static FeatureLog For(IServiceCollection services)
	{
		if (Find(services) is { } existing)
		{
			return existing;
		}

		FeatureLog log = new();
		services.AddSingleton(log);
		RegisterCatalog(services);
		return log;
	}

	/// <summary>Finds the log of a service collection, or creates and registers it, for a caller that writes to it.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The log of <paramref name="services"/>.</returns>
	/// <remarks>
	/// <para>
	/// The first write to a log also registers the validator that fails the validation of the options of NetTiller while the log holds a problem, the check on start that fails the start of a host for the same reason
	/// (<see cref="FeatureValidator"/> over <see cref="FeatureValidationOptions"/>) and the hook that logs the catalog when a host starts (<see cref="FeatureStartupReport"/>), so every collection that has something to report
	/// has them and no other collection has them.
	/// </para>
	/// </remarks>
	internal static FeatureLog ForWriting(IServiceCollection services)
	{
		FeatureLog log = For(services);
		if (Interlocked.Exchange(ref log._writing, 1) == 0)
		{
			FeatureStartupReport.Register(services);
			services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NetTillerOptions>, FeatureValidator>());
			services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<FeatureValidationOptions>, FeatureValidator>());
			_ = services.AddOptions<FeatureValidationOptions>().ValidateOnStart();
		}

		return log;
	}

	/// <summary>Gets whether the container built the driver registry, and so applied the driver operations that were recorded.</summary>
	/// <value><see langword="false"/> until the registry factory of NetTiller has run, and for good when the application registered its own registry.</value>
	internal bool DriverRegistryComposed => Volatile.Read(ref _driverRegistryComposed) == 1;

	/// <summary>Notes that the container built the driver registry.</summary>
	internal void NoteDriverRegistryComposed() => Volatile.Write(ref _driverRegistryComposed, 1);

	/// <summary>Gives a type the key under which the verbs record it on a seam, so that two types never share a key on a seam.</summary>
	/// <param name="seam">The id of the seam; a key is only judged against the keys of its own seam.</param>
	/// <param name="key">The key that the name of the type gives; the simple name of a type does not tell it from a closed generic type with other arguments, from a type of another namespace, or from a type whose long name is cut at the same place.</param>
	/// <param name="type">The implementation type.</param>
	/// <returns><paramref name="key"/> when no other type holds it on the seam; otherwise the key ending in the fingerprint of <paramref name="type"/>. The same type always gets the same key on a seam from the same log.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="seam"/>, <paramref name="key"/> or <paramref name="type"/> is <see langword="null"/>.</exception>
	/// <remarks>The registrations of a service collection are decided by the type, and the records are decided by the key,
	/// so a key that two types share would make the second type look like the first one: the verb would not register it,
	/// and removing one of them would record the removal of both. Seams and keys are compared ignoring case, as the log
	/// compares them.</remarks>
	internal string ClaimKey(string seam, string key, Type type)
	{
		ArgumentNullException.ThrowIfNull(seam);
		ArgumentNullException.ThrowIfNull(key);
		ArgumentNullException.ThrowIfNull(type);

		lock (_gate)
		{
			string candidate = key;
			for (int attempt = 0; ; attempt++)
			{
				string claim = seam + "|" + candidate;
				if (!_typeKeys.TryGetValue(claim, out Type? holder))
				{
					_typeKeys[claim] = type;
					return candidate;
				}

				if (holder == type)
				{
					return candidate;
				}

				candidate = FeatureNames.WithFingerprint(key, type, attempt);
			}
		}
	}

	/// <summary>Settles the problems that were written for an item, because the host has chosen the value of the item with an update.</summary>
	/// <param name="seam">The id of the seam, compared ignoring case.</param>
	/// <param name="key">The key of the item, compared ignoring case.</param>
	/// <exception cref="ArgumentNullException"><paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <remarks>The findings stay in <see cref="Findings"/>, because the log keeps what happened; they no longer fail the validation of the options. A problem that is written after this call is not settled by it.</remarks>
	internal void Settle(string seam, string key)
	{
		ArgumentNullException.ThrowIfNull(seam);
		ArgumentNullException.ThrowIfNull(key);

		SettleWhere(seam, key, static _ => true);
	}

	/// <summary>Settles the problems with one text that were written for an item by the builder of one credential domain, and leaves the other problems of the item open.</summary>
	/// <param name="seam">The id of the seam, compared ignoring case.</param>
	/// <param name="key">The key of the item, compared ignoring case.</param>
	/// <param name="text">The text of the problems to settle, compared exactly.</param>
	/// <param name="domain">The service key of the credential domain whose builder wrote the problems, compared exactly: a problem of a domain whose name differs only in case stays open.</param>
	/// <exception cref="ArgumentNullException"><paramref name="seam"/>, <paramref name="key"/>, <paramref name="text"/> or <paramref name="domain"/> is <see langword="null"/>.</exception>
	/// <remarks>The findings stay in <see cref="Findings"/>, because the log keeps what happened; the ones that were settled no longer fail the validation of the options. A problem that is written after this call is not settled by it.</remarks>
	internal void Settle(string seam, string key, string text, string domain)
	{
		ArgumentNullException.ThrowIfNull(seam);
		ArgumentNullException.ThrowIfNull(key);
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(domain);

		SettleWhere(seam, key, finding => string.Equals(finding.Text, text, StringComparison.Ordinal) && string.Equals(finding.Domain, domain, StringComparison.Ordinal));
	}

	/// <summary>Writes a record.</summary>
	/// <param name="record">The record; the caller has checked the names.</param>
	internal void Add(FeatureRecord record)
	{
		lock (_gate)
		{
			_history.Add(record);
		}
	}

	/// <summary>Writes a record that a default group of NetTiller.Core made, and marks it as a default.</summary>
	/// <param name="record">The record; the caller has checked the names.</param>
	/// <remarks>The record is part of the history like any other. The mark ends when a later record takes over the item, so a selection of a host that replaces a default is an ordinary selection from then on.</remarks>
	internal void AddDefault(FeatureRecord record)
	{
		lock (_gate)
		{
			_ = _defaults.Add(_history.Count);
			_history.Add(record);
		}
	}

	/// <summary>Writes a finding.</summary>
	/// <param name="finding">The finding; the caller has checked the names.</param>
	internal void Add(FeatureFinding finding)
	{
		lock (_gate)
		{
			_findings.Add(finding);
		}
	}

	/// <summary>States a requirement. The same requirement again, ignoring the case of the seam and the key, is kept once.</summary>
	/// <param name="requirement">The requirement; the caller has checked the names.</param>
	internal void Add(FeatureRequirement requirement)
	{
		lock (_gate)
		{
			if (!_requirements.Exists(known => SameRequirement(known, requirement)))
			{
				_requirements.Add(requirement);
			}
		}
	}

	/// <summary>Adds the records up to the features that are in force.</summary>
	/// <returns>A snapshot, in the order the items were first put in force.</returns>
	internal IReadOnlyList<FeatureRecord> Effective() => [.. View().Select(static entry => entry.Record)];

	/// <summary>Gets whether a feature is in force in a credential domain.</summary>
	/// <param name="seam">The id of the seam, compared ignoring case.</param>
	/// <param name="key">The key of the item, compared ignoring case.</param>
	/// <param name="domain">The service key of the credential domain, compared exactly, or <see langword="null"/> for the default one.</param>
	/// <returns><see langword="true"/> when a container feature of that seam and key is in force, or a domain feature of it is in force in <paramref name="domain"/>.</returns>
	internal bool Has(string seam, string key, string? domain) => Satisfies(Effective(), seam, key, domain);

	/// <summary>Finds the requirements that no feature in force satisfies.</summary>
	/// <returns>A snapshot, in the order the requirements were stated.</returns>
	internal IReadOnlyList<FeatureRequirement> Unmet()
	{
		IReadOnlyList<FeatureRecord> effective = Effective();
		return [.. Requirements.Where(requirement => !Satisfies(effective, requirement.Seam, requirement.Key, requirement.Domain))];
	}

	/// <summary>Finds the item in force that a seam, a key and a scope name.</summary>
	/// <param name="seam">The id of the seam, compared ignoring case.</param>
	/// <param name="key">The key of the item, compared ignoring case.</param>
	/// <param name="scope">Whether the item belongs to a credential domain or to the container.</param>
	/// <param name="domain">The service key of the credential domain, compared exactly; it matters for a domain item only.</param>
	/// <returns>The record that put the item in force, or <see langword="null"/> when the item is not in force.</returns>
	internal FeatureRecord? InForce(string seam, string key, FeatureScope scope, string? domain)
	{
		FeatureRecord probe = new(seam, key, FeatureAction.Added, scope, domain, string.Empty);
		foreach (FeatureRecord record in Effective())
		{
			if (SameItem(record, probe))
			{
				return record;
			}
		}

		return null;
	}

	/// <summary>Finds the items in force that a selection takes the place of: the item it selects when that is in force already and, on an exclusive seam, the other items of its partition.</summary>
	/// <param name="selection">The record of the selection, made or about to be made.</param>
	/// <returns>A snapshot, in the order the items were put in force.</returns>
	internal IReadOnlyList<FeatureRecord> Superseded(FeatureRecord selection) => [.. SupersededEntries(selection).Select(static entry => entry.Record)];

	/// <summary>Finds the items in force that a selection takes the place of, leaving out the items that a default group put in force.</summary>
	/// <param name="selection">The record of the selection, made or about to be made.</param>
	/// <returns>A snapshot, in the order the items were put in force: the items of <see cref="Superseded"/> that a builder, a package or the host put in force.</returns>
	/// <remarks>A default is the choice of the library, not the selection of a builder, so it neither conflicts with the selection of another builder nor is reported as a selection that was replaced.</remarks>
	internal IReadOnlyList<FeatureRecord> SupersededExceptDefaults(FeatureRecord selection) => [.. SupersededEntries(selection).Where(static entry => !entry.Default).Select(static entry => entry.Record)];

	private void SettleWhere(string seam, string key, Func<FeatureFinding, bool> matches)
	{
		lock (_gate)
		{
			for (int index = 0; index < _findings.Count; index++)
			{
				FeatureFinding finding = _findings[index];
				if (finding.Severity == FeatureSeverity.Problem && SameName(finding.Seam, seam) && SameName(finding.Key, key) && matches(finding))
				{
					_ = _settled.Add(index);
				}
			}
		}
	}

	// The features in force, each with the mark of whether a default group put it in force. The records are added up in the order they were written; a record that takes over an item carries its own mark.
	private List<Entry> View()
	{
		FeatureRecord[] history;
		HashSet<int> defaults;
		lock (_gate)
		{
			history = [.. _history];
			defaults = [.. _defaults];
		}

		List<Entry> effective = [];
		for (int index = 0; index < history.Length; index++)
		{
			Apply(effective, history[index], defaults.Contains(index));
		}

		return effective;
	}

	private List<Entry> SupersededEntries(FeatureRecord selection)
	{
		SeamKind? kind = FeatureSeams.KindOf(selection.Seam);
		bool exclusive = kind is SeamKind.Exclusive or SeamKind.ExclusivePerKey;
		return [.. View().Where(existing => SameItem(existing.Record, selection) || (exclusive && SamePartition(existing.Record, selection, kind!.Value)))];
	}

	private static bool Satisfies(IReadOnlyList<FeatureRecord> effective, string seam, string key, string? domain) =>
		effective.Any(item => SameName(item.Seam, seam) && SameName(item.Key, key) && (item.Scope == FeatureScope.Container || string.Equals(item.Domain, domain, StringComparison.Ordinal)));

	// A removal takes out the item. An update changes how an item is configured, not which item is in force or who supplied it, so the view keeps the record that put the item in force and the history keeps the update. A
	// selection or a replacement on an exclusive seam takes out the other items of its partition, never the item itself. Anything else puts the item in force, in the place of the earlier record of the same item, or at
	// the end when the item is not in force yet.
	private static void Apply(List<Entry> effective, FeatureRecord record, bool isDefault)
	{
		if (record.Action == FeatureAction.Removed)
		{
			_ = effective.RemoveAll(existing => SameItem(existing.Record, record));
			return;
		}

		if (record.Action == FeatureAction.Updated)
		{
			return;
		}

		SeamKind? kind = FeatureSeams.KindOf(record.Seam);
		if ((record.Action is FeatureAction.Selected or FeatureAction.Replaced) && (kind is SeamKind.Exclusive or SeamKind.ExclusivePerKey))
		{
			_ = effective.RemoveAll(existing => !SameItem(existing.Record, record) && SamePartition(existing.Record, record, kind.Value));
		}

		int index = effective.FindIndex(existing => SameItem(existing.Record, record));
		if (index >= 0)
		{
			effective[index] = new Entry(record, isDefault);
		}
		else
		{
			effective.Add(new Entry(record, isDefault));
		}
	}

	// An item is its seam and key (ignoring case) and its scope; a domain item is also its credential domain, a container item is one item whichever builder recorded it.
	private static bool SameItem(FeatureRecord existing, FeatureRecord record) =>
		SameName(existing.Seam, record.Seam)
		&& SameName(existing.Key, record.Key)
		&& existing.Scope == record.Scope
		&& (record.Scope == FeatureScope.Container || string.Equals(existing.Domain, record.Domain, StringComparison.Ordinal));

	// The items that exclude each other on an exclusive seam: in a credential domain for a domain item; in the container for a container item, or, on an exclusive-per-key seam, the container items of one key.
	private static bool SamePartition(FeatureRecord existing, FeatureRecord record, SeamKind kind)
	{
		if (!SameName(existing.Seam, record.Seam) || existing.Scope != record.Scope)
		{
			return false;
		}

		if (record.Scope == FeatureScope.Domain)
		{
			return string.Equals(existing.Domain, record.Domain, StringComparison.Ordinal);
		}

		return kind != SeamKind.ExclusivePerKey || SameName(existing.Key, record.Key);
	}

	private static bool SameName(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

	private static bool SameRequirement(FeatureRequirement known, FeatureRequirement requirement) =>
		SameName(known.Seam, requirement.Seam) && SameName(known.Key, requirement.Key) && string.Equals(known.Domain, requirement.Domain, StringComparison.Ordinal);

	// A feature in force and whether the record that put it in force was written by a default group.
	private readonly record struct Entry(FeatureRecord Record, bool Default);
}
