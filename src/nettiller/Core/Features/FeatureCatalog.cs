// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// A read-only view of the features that the verbs registered: the ones in force, the history that led to them, and the findings about them.
/// </summary>
/// <remarks>
/// <para>
/// Every verb that records itself (<see cref="FeatureRecording.RecordFeature{TBuilder}"/>) writes to the feature log of the service collection, and the catalog reads that log. The catalog is registered as a singleton
/// by <c>AddNetTiller</c> and by the first write to the log, and the log is created by the first record, finding (<see cref="FeatureRecording.RecordFinding{TBuilder}"/>) or requirement (<see cref="FeatureRequirementExtensions.RequireFeature"/>) that is
/// written to the service collection: a container built over a collection that NetTiller was added to has the catalog,
/// which starts with the default groups of NetTiller.Core (the first <c>AddNetTiller</c> of a collection records them)
/// and then holds what the verbs of the host recorded. It answers for the whole container: the records of every
/// credential domain are
/// in it, each with its domain. The lists are snapshots taken when they are read; a record that is made later is not in a list that was read earlier. The registration of features is configuration-time work on one thread, so the catalog is meant to be read
/// when the container has been built.
/// </para>
/// <para>
/// <b>The default groups.</b> Each default group that <c>AddNetTiller</c> applies and that records itself is listed under the owner of NetTiller.Core: the signature detector (<see cref="FeatureSeams.DEVICE_TYPE_DETECTOR"/>), the in-process lease coordinator
/// (<see cref="FeatureSeams.LEASE_COORDINATOR"/>), the file transcript sink of each credential domain (<see cref="FeatureSeams.TRANSCRIPT_SINK"/>) and the built-in volatile-line and redaction rules (<see cref="FeatureSeams.CONFIG_RULE"/>). A group may record nothing, and
/// then it is not listed: the group of the fleet runner registers a service only. A feature that a host has to ask for
/// (the health checks, the file inventory, the governance filters, the drivers and the protocol of a credential domain) is not listed until its verb is called. A default that the host registered before <c>AddNetTiller</c> is the host's own
/// registration and is not listed.
/// </para>
/// <para>
/// <b>The features in force.</b> The records add up in the order they were made. An item is identified by its seam and key, compared ignoring case, and, for a domain feature, by its credential domain; a container
/// feature is one item whichever builder recorded it. A record that adds, replaces or selects an item puts it in force, in the place of the earlier record of the same item, or at the end when the item was not in force
/// yet; a removal takes it out. An update does not change the effective view: the item stays as the record that put it in force described it, with that record's action and owner, and the update is in
/// <see cref="History"/>; an update of an item that is not in force does nothing. On an exclusive seam (see <see cref="SeamKind"/>) a selection or a replacement also takes out every other item of its partition, and the
/// item it selects keeps its place when it was in force already: the other items of the credential domain for a domain feature, the other items of the container for a container feature of an exclusive seam, the item of
/// the same key for a container feature of an exclusive-per-key seam. A seam that is not well known (<see cref="FeatureSeams.KindOf"/>) is additive.
/// </para>
/// <para>
/// <b>The findings.</b> They are written beside the records, by the verbs: the verbs of NetTiller.Core decide from the records that are in the log whether a call is information or a problem, and write the finding with the
/// record; a verb of another package writes its own with <see cref="FeatureRecording.RecordFinding{TBuilder}"/>. A problem fails the validation of the options of NetTiller, and with it the start of a host that validates on
/// start, unless the host settled it with an update of the item (for example <c>UpdatePlatformExtension</c> after two packages claimed the key); a settled problem stays in <see cref="Findings"/> as part of the history and
/// no longer fails the start. Information never does.
/// </para>
/// </remarks>
public sealed class FeatureCatalog
{
	private readonly FeatureLog _log;

	/// <summary>Initializes a new instance of the <see cref="FeatureCatalog"/> class over a log.</summary>
	/// <param name="log">The feature log of the service collection.</param>
	/// <exception cref="ArgumentNullException"><paramref name="log"/> is <see langword="null"/>.</exception>
	internal FeatureCatalog(FeatureLog log)
	{
		ArgumentNullException.ThrowIfNull(log);

		_log = log;
	}

	/// <summary>Gets the features that are in force.</summary>
	/// <value>A snapshot, in the order the items were first put in force.</value>
	public IReadOnlyList<FeatureRecord> Effective => _log.Effective();

	/// <summary>Gets every record, in the order the verbs made them.</summary>
	/// <value>A snapshot; nothing is merged, so the history shows replacements, removals and updates as they happened.</value>
	public IReadOnlyList<FeatureRecord> History => _log.History;

	/// <summary>Gets the findings, in the order they were recorded.</summary>
	/// <value>A snapshot.</value>
	public IReadOnlyList<FeatureFinding> Findings => _log.Findings;

	/// <summary>Gets the problems that nothing has settled, which are the findings that fail the validation of the options.</summary>
	/// <value>A snapshot. A problem that the host settled with an update of the item stays in <see cref="Findings"/> and is not in this list.</value>
	public IReadOnlyList<FeatureFinding> OpenProblems => _log.OpenProblems;

	/// <summary>Gets the kind of a seam, which only a well-known seam has.</summary>
	/// <param name="seam">The id of the seam, compared ignoring case.</param>
	/// <returns>The kind of the seam as <see cref="FeatureSeams.KindOf"/> answers it, or <see langword="null"/> for a seam that is not well known, whose items are additive.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="seam"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="seam"/> is empty or whitespace.</exception>
	[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "The catalog is what a host and the contract scenarios read from a container, so the lookup stays a member of it although only the well-known seams have a kind.")]
	public SeamKind? KindOf(string seam) => FeatureSeams.KindOf(seam);

	/// <summary>Gets whether a feature is in force in a credential domain.</summary>
	/// <param name="seam">The id of the seam, compared ignoring case.</param>
	/// <param name="key">The key of the item, compared ignoring case.</param>
	/// <param name="domain">The service key of the credential domain, compared exactly; <see langword="null"/> for the default domain.</param>
	/// <returns><see langword="true"/> when a container feature of that seam and key is in force, or a domain feature of it is in force in <paramref name="domain"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="seam"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="seam"/> or <paramref name="key"/> is empty or whitespace.</exception>
	public bool Has(string seam, string key, string? domain = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(seam);
		ArgumentException.ThrowIfNullOrWhiteSpace(key);

		return _log.Has(seam, key, domain);
	}
}
