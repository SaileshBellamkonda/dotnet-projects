// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// What the verbs of one container did, found and require.
/// </summary>
/// <remarks>
/// <para>
/// It is written during set-up and read by the running host.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshFeatureLog
{
	private readonly Lock _gate = new();

	private readonly List<SshFeatureRecord> _history = [];

	private readonly List<SshFeatureFinding> _findings = [];

	private readonly List<Requirement> _requirements = [];

	/// <summary>Gets the records in call order.</summary>
	/// <value>A copy.</value>
	public IReadOnlyList<SshFeatureRecord> History
	{
		get
		{
			lock (_gate)
			{
				return [.. _history];
			}
		}
	}

	/// <summary>Gets the findings in call order.</summary>
	/// <value>A copy.</value>
	public IReadOnlyList<SshFeatureFinding> Findings
	{
		get
		{
			lock (_gate)
			{
				return [.. _findings];
			}
		}
	}

	/// <summary>Gets the findings that stop the host.</summary>
	/// <value>A copy.</value>
	public IReadOnlyList<SshFeatureFinding> OpenProblems => [.. Findings.Where(static finding => finding.Severity == SshFeatureSeverity.Problem)];

	/// <summary>Writes a record.</summary>
	/// <param name="record">The record.</param>
	public void Add(SshFeatureRecord record)
	{
		lock (_gate)
		{
			_history.Add(record);
		}
	}

	/// <summary>Writes a finding.</summary>
	/// <param name="finding">The finding.</param>
	public void Add(SshFeatureFinding finding)
	{
		lock (_gate)
		{
			_findings.Add(finding);
		}
	}

	/// <summary>Notes that an item must be in force at start.</summary>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key.</param>
	/// <param name="builderName">The builder that needs it.</param>
	public void Require(string seam, string key, string? builderName)
	{
		lock (_gate)
		{
			_requirements.Add(new Requirement(seam, key, builderName));
		}
	}

	/// <summary>Lists the required items that are not in force.</summary>
	/// <returns>The seam and key of each.</returns>
	public IReadOnlyList<(string Seam, string Key)> Unmet()
	{
		Requirement[] requirements;

		lock (_gate)
		{
			requirements = [.. _requirements];
		}

		return [.. requirements.Where(need => !Has(need.Seam, need.Key, need.BuilderName)).Select(static need => (need.Seam, need.Key)).Distinct()];
	}

	/// <summary>Determines whether an item is in force for a builder.</summary>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key.</param>
	/// <param name="builderName">The builder.</param>
	/// <returns><see langword="true"/> when it is there for that builder or for the whole container.</returns>
	public bool Has(string seam, string key, string? builderName) =>
		Effective().Any(record => record.Seam == seam && record.Key == key && (record.Scope == SshFeatureScope.Container || record.BuilderName == builderName));

	/// <summary>Determines whether a seam ever held an item for a builder.</summary>
	/// <param name="seam">The seam.</param>
	/// <param name="builderName">The builder.</param>
	/// <returns><see langword="true"/> when an item of the seam was added, selected or removed.</returns>
	public bool Held(string seam, string? builderName) =>
		History.Any(record => record.Seam == seam && record.BuilderName == builderName && record.Action != SshFeatureAction.Updated);

	/// <summary>Gets the record that put an item in force.</summary>
	/// <param name="item">A record that names the item.</param>
	/// <returns>The record, or <see langword="null"/> when the item is not in force.</returns>
	public SshFeatureRecord? InForce(SshFeatureRecord item)
	{
		foreach (SshFeatureRecord record in Effective())
		{
			if (SameItem(record, item))
			{
				return record;
			}
		}

		return null;
	}

	/// <summary>Lists what a selection replaces.</summary>
	/// <param name="selection">The selection.</param>
	/// <returns>The records in force that exclude it or are it.</returns>
	public IReadOnlyList<SshFeatureRecord> Superseded(SshFeatureRecord selection) => [.. Effective().Where(record => SamePartition(record, selection))];

	/// <summary>Adds up the records.</summary>
	/// <returns>The items in force.</returns>
	public IReadOnlyList<SshFeatureRecord> Effective()
	{
		List<SshFeatureRecord> effective = [];

		foreach (SshFeatureRecord record in History)
		{
			switch (record.Action)
			{
				case SshFeatureAction.Removed:
					_ = effective.RemoveAll(existing => SameItem(existing, record));
					break;
				case SshFeatureAction.Selected or SshFeatureAction.Replaced:
					_ = effective.RemoveAll(existing => SamePartition(existing, record));
					effective.Add(record);
					break;
				case SshFeatureAction.Added:
					_ = effective.RemoveAll(existing => SameItem(existing, record));
					effective.Add(record);
					break;
				default:
					// An update changes how an item is set up, not which item is in force or who supplied it.
					break;
			}
		}

		return effective;
	}

	// What excludes each other on an exclusive seam: the items of one builder, or of the container for a container item.
	private static bool SamePartition(SshFeatureRecord left, SshFeatureRecord right) =>
		left.Seam == right.Seam && left.Scope == right.Scope && (left.Scope == SshFeatureScope.Container || left.BuilderName == right.BuilderName);

	// SSH names differ by case, so keys do too.
	private static bool SameItem(SshFeatureRecord left, SshFeatureRecord right) => SamePartition(left, right) && left.Key == right.Key;

	private readonly record struct Requirement(string Seam, string Key, string? BuilderName);
}
