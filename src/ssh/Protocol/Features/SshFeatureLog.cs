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

	// A record with the side whose item it names: the two sides of one name hold their handlers apart.
	private readonly List<(SshFeatureRecord Record, SshBuilderRole Role)> _history = [];

	private readonly List<SshFeatureFinding> _findings = [];

	// What was registered under each record and its side, to tell a second registration from the first.
	private readonly Dictionary<(SshFeatureRecord Record, SshBuilderRole Role), object> _items = [];

	private readonly List<Requirement> _requirements = [];

	/// <summary>Gets the records in call order.</summary>
	/// <value>A copy.</value>
	public IReadOnlyList<SshFeatureRecord> History
	{
		get
		{
			lock (_gate)
			{
				return [.. _history.Select(static entry => entry.Record)];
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
	/// <param name="role">The side whose item it names.</param>
	public void Add(SshFeatureRecord record, SshBuilderRole role = SshBuilderRole.Shared)
	{
		lock (_gate)
		{
			_history.Add((record, role));
		}
	}

	/// <summary>Notes what was registered under a record.</summary>
	/// <param name="entry">The record and its side, as <see cref="Find"/> gives them.</param>
	/// <param name="item">The item, or the factory that makes it.</param>
	public void Keep((SshFeatureRecord Record, SshBuilderRole Role) entry, object item)
	{
		lock (_gate)
		{
			_items[entry] = item;
		}
	}

	/// <summary>Gets what was registered under a record.</summary>
	/// <param name="entry">The record and its side, as <see cref="Find"/> gives them.</param>
	/// <returns>It, or <see langword="null"/> when the verb did not say.</returns>
	public object? ItemOf((SshFeatureRecord Record, SshBuilderRole Role) entry)
	{
		lock (_gate)
		{
			return _items.GetValueOrDefault(entry);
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
	/// <param name="role">The side that needs it.</param>
	public void Require(string seam, string key, string? builderName, SshBuilderRole role = SshBuilderRole.Shared)
	{
		lock (_gate)
		{
			_requirements.Add(new Requirement(seam, key, builderName, role));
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

		return [.. requirements.Where(need => !Has(need.Seam, need.Key, need.BuilderName, need.Role)).Select(static need => (need.Seam, need.Key)).Distinct()];
	}

	/// <summary>Determines whether an item is in force for a builder.</summary>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key.</param>
	/// <param name="builderName">The builder.</param>
	/// <param name="role">The side that asks.</param>
	/// <returns><see langword="true"/> when it is there for that builder or for the whole container.</returns>
	public bool Has(string seam, string key, string? builderName, SshBuilderRole role = SshBuilderRole.Shared) =>
		Entries().Any(entry => entry.Record.Seam == seam
			&& entry.Record.Key == key
			&& (entry.Record.Scope == SshFeatureScope.Container || entry.Record.BuilderName == builderName)
			&& SshFeatureRoles.Overlap(entry.Role, role));

	/// <summary>Determines whether a seam ever held an item for a builder.</summary>
	/// <param name="seam">The seam.</param>
	/// <param name="builderName">The builder.</param>
	/// <returns><see langword="true"/> when an item of the seam was added, selected or removed.</returns>
	public bool Held(string seam, string? builderName) =>
		History.Any(record => record.Seam == seam && record.BuilderName == builderName && record.Action != SshFeatureAction.Updated);

	/// <summary>Gets the record that put an item in force.</summary>
	/// <param name="item">A record that names the item.</param>
	/// <returns>The record, or <see langword="null"/> when the item is not in force.</returns>
	public SshFeatureRecord? InForce(SshFeatureRecord item) => Find(item, SshBuilderRole.Shared)?.Record;

	/// <summary>Gets the record that put an item in force, with the side it was recorded for.</summary>
	/// <param name="item">A record that names the item.</param>
	/// <param name="role">The side that asks.</param>
	/// <returns>The record and its side, or <see langword="null"/> when the item is not in force for that side.</returns>
	public (SshFeatureRecord Record, SshBuilderRole Role)? Find(SshFeatureRecord item, SshBuilderRole role)
	{
		foreach ((SshFeatureRecord Record, SshBuilderRole Role) entry in Entries())
		{
			if (SameItem(entry, (item, role)))
			{
				return entry;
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
	public IReadOnlyList<SshFeatureRecord> Effective() => [.. Entries().Select(static entry => entry.Record)];

	private List<(SshFeatureRecord Record, SshBuilderRole Role)> Entries()
	{
		(SshFeatureRecord Record, SshBuilderRole Role)[] history;

		lock (_gate)
		{
			history = [.. _history];
		}

		List<(SshFeatureRecord Record, SshBuilderRole Role)> effective = [];

		foreach ((SshFeatureRecord Record, SshBuilderRole Role) entry in history)
		{
			switch (entry.Record.Action)
			{
				case SshFeatureAction.Removed:
					_ = effective.RemoveAll(existing => SameItem(existing, entry));
					break;
				case SshFeatureAction.Selected or SshFeatureAction.Replaced:
					_ = effective.RemoveAll(existing => SamePartition(existing.Record, entry.Record));
					effective.Add(entry);
					break;
				case SshFeatureAction.Added:
					_ = effective.RemoveAll(existing => SameItem(existing, entry));
					effective.Add(entry);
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
	private static bool SameItem((SshFeatureRecord Record, SshBuilderRole Role) left, (SshFeatureRecord Record, SshBuilderRole Role) right) =>
		SamePartition(left.Record, right.Record) && left.Record.Key == right.Record.Key && SshFeatureRoles.Overlap(left.Role, right.Role);

	private readonly record struct Requirement(string Seam, string Key, string? BuilderName, SshBuilderRole Role);
}
