// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The time limits of the test groups and how the lab tier is split between them.
/// </summary>
/// <remarks>
/// A group is one job, so every group has a timeout of at most <see cref="LONGEST_TIMEOUT"/> minutes. The lab tier runs
/// in the groups of <see cref="LabGroups"/> only, one lab family each and one catch-all group per <see cref="LabTiers"/> entry,
/// on Linux only. A family of <see cref="SplitFamilies"/> has a second group, which runs the tests that its first one excludes.
/// </remarks>
internal static partial class CiTimeoutRules
{
	/// <summary>The longest a test job may run, in minutes.</summary>
	public const int LONGEST_TIMEOUT = 45;

	/// <summary>The suffix of the group that runs every lab family of its tier that has no group of its own.</summary>
	public const string CATCH_ALL_SUFFIX = "-other";

	/// <summary>The test option that keeps the lab tier out of a filter.</summary>
	public const string LAB_EXCLUSION = "--filter-not-trait Category=ContainerLab";

	/// <summary>
	/// The lab families that CI never selects, by design, and that therefore have no group: the tier whose images come from a vendor account (trait <c>Lab=Gated</c>) and that a person runs on their own machine. Every
	/// catch-all group excludes each of them, no group selects one, and the selection rule (<see cref="CiTestSelectionRules"/>) rejects any run of a lab project whose filter would still select a class of the family.
	/// </summary>
	public static readonly ImmutableArray<string> NeverSelectedFamilies = ["Gated"];

	private static readonly ImmutableArray<(string Family, string Suffix)> _labFamilies = [("MikroTik", "-mikrotik"), ("Mixed", "-mixed"), ("SrLinux", "-srlinux"), ("VyOS", "-vyos")];

	/// <summary>The lab tiers: the prefix of the ids of their groups, with the families that have a group of their own and the suffix of its id.</summary>
	public static readonly ImmutableArray<(string Prefix, ImmutableArray<(string Family, string Suffix)> Families)> LabTiers =
	[
		("clab", _labFamilies),
		("clab-dtfx", _labFamilies),
		("live", [("MikroTik", "-mikrotik")]),
	];

	/// <summary>The suffix of the second group of a family of <see cref="SplitFamilies"/>.</summary>
	public const string LINK_FAULT_SUFFIX = "-linkfault";

	/// <summary>The family groups that are too long for one job, with the test methods that the second group runs.</summary>
	public static readonly ImmutableArray<(string Id, string Methods)> SplitFamilies =
	[
		("clab-mixed", "*.LinkFault_SrlDisablesAPort* *.LinkFault_FrrShutsAPort* *.LinkFault_LinuxHostDownsItsInterface*"),
		("clab-dtfx-mixed", "*.LinkFault_SrlDisablesAPort* *.LinkFault_FrrShutsAPort* *.LinkFault_LinuxHostDownsItsInterface*"),
	];

	/// <summary>Gets the groups that may select the lab tier.</summary>
	public static readonly ImmutableArray<string> LabGroups =
	[
		.. LabTiers.SelectMany(static tier => tier.Families.Select(family => tier.Prefix + family.Suffix).Append(tier.Prefix + CATCH_ALL_SUFFIX)),
		.. SplitFamilies.Select(static split => split.Id + LINK_FAULT_SUFFIX),
	];

	/// <summary>
	/// The NetTiller integration groups whose filters must exclude the lab tier. Their Docker and hermetic runs pick tests by <c>Category=Docker</c> or by its
	/// absence, and the lab classes of the Workflow and DTFx tiers carry <c>Category=ContainerLab</c> without <c>Category=Docker</c>.
	/// </summary>
	public static readonly ImmutableArray<string> LabExcludingGroups =
	[
		"nettiller-standalone",
		"nettiller-workflow",
		"nettiller-workflow-docker",
		"nettiller-dtfx",
		"nettiller-dtfx-docker",
	];

	/// <summary>Judges the timeouts of the groups, and which groups select the lab tier.</summary>
	/// <param name="config">The config.</param>
	/// <returns>One message per problem, each starting with the id of the group.</returns>
	public static List<string> FindViolations(CiConfig config)
	{
		ArgumentNullException.ThrowIfNull(config);

		List<string> violations =
		[
			.. LabGroups.Where(id => config.Groups.All(group => group.Id != id)).Select(static id => $"{id}: the group is missing"),
		];

		foreach (CiGroup group in config.Groups)
		{
			if (!int.TryParse(group.Timeout, NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) || minutes is < 1 or > LONGEST_TIMEOUT)
			{
				violations.Add($"{group.Id}: the timeout '{group.Timeout}' is not a whole number of 1 to {LONGEST_TIMEOUT} minutes");
			}

			bool labs = group.Runs.Any(static run => LabSelection().IsMatch(run.Filter) || LabTierSelection().IsMatch(run.Filter));
			bool labGroup = LabGroups.Contains(group.Id);
			if (labs && !labGroup)
			{
				violations.Add($"{group.Id}: selects the lab tier but is not one of the lab groups");
			}
			else if (!labs && labGroup)
			{
				violations.Add($"{group.Id}: selects no lab, so this rule checks nothing");
			}

			if (labGroup && !group.Os.SequenceEqual([CiConfig.LINUX]))
			{
				violations.Add($"{group.Id}: a lab group runs on Linux only");
			}
		}

		return violations;
	}

	/// <summary>Judges the filters of the groups of <see cref="LabExcludingGroups"/>: each run excludes the lab tier.</summary>
	/// <param name="config">The config.</param>
	/// <returns>One message per problem, each starting with the id of the group.</returns>
	public static List<string> FindLabExclusionViolations(CiConfig config)
	{
		ArgumentNullException.ThrowIfNull(config);

		List<string> violations = [];
		foreach (string id in LabExcludingGroups)
		{
			CiGroup? group = config.Groups.FirstOrDefault(group => group.Id == id);
			if (group is null || group.Runs.IsEmpty)
			{
				violations.Add($"{id}: the group is missing or has no run, so this rule checks nothing");
				continue;
			}

			violations.AddRange(group.Runs
				.Where(static run => !run.Filter.Contains(LAB_EXCLUSION, StringComparison.Ordinal))
				.Select(run => $"{id}: the filter '{run.Filter}' does not contain {LAB_EXCLUSION}, so a lab could run in a group that is not a lab group"));
		}

		return violations;
	}

	/// <summary>
	/// Judges how each lab tier is split by family: a family group selects its family alone, the catch-all group selects the
	/// whole tier and excludes exactly the families that have a group and those CI never runs, so that every other family
	/// runs once.
	/// </summary>
	/// <param name="config">The config.</param>
	/// <returns>One message per problem, each starting with the id of the group.</returns>
	public static List<string> FindLabSplitViolations(CiConfig config)
	{
		ArgumentNullException.ThrowIfNull(config);

		List<string> violations = [];
		foreach ((string prefix, ImmutableArray<(string Family, string Suffix)> families) in LabTiers)
		{
			foreach ((string family, string suffix) in families)
			{
				string id = prefix + suffix;
				string expected = $"--filter-trait Lab={family}";
				string? methods = SplitFamilies.Where(split => split.Id == id).Select(static split => split.Methods).FirstOrDefault();
				if (methods is null)
				{
					violations.AddRange(MismatchesOf(config, id, expected));
					continue;
				}

				violations.AddRange(MismatchesOf(config, id, $"{expected} --filter-not-method {methods}"));
				violations.AddRange(MismatchesOf(config, id + LINK_FAULT_SUFFIX, $"{expected} --filter-method {methods}"));
			}

			string catchAll = prefix + CATCH_ALL_SUFFIX;
			string whole = "--filter-trait Category=ContainerLab";
			string[] excluded = [.. families.Select(static family => family.Family).Concat(NeverSelectedFamilies).Order(StringComparer.Ordinal)];
			foreach (string filter in FiltersOf(config, catchAll))
			{
				string[] actual = [.. LabExclusionFilter().Matches(filter).Select(static match => match.Groups["lab"].Value).Order(StringComparer.Ordinal)];
				if (!filter.StartsWith(whole, StringComparison.Ordinal) || LabSelection().IsMatch(filter) || !actual.SequenceEqual(excluded, StringComparer.Ordinal))
				{
					violations.Add($"{catchAll}: the filter '{filter}' must be '{whole}' with --filter-not-trait Lab= for exactly {string.Join(", ", excluded)}");
				}
			}
		}

		return violations;
	}

	private static IEnumerable<string> MismatchesOf(CiConfig config, string id, string expected)
		=> FiltersOf(config, id)
			.Where(filter => filter != expected)
			.Select(filter => $"{id}: the filter '{filter}' is not '{expected}'");

	private static IEnumerable<string> FiltersOf(CiConfig config, string id)
		=> config.Groups.Where(group => group.Id == id).SelectMany(static group => group.Runs).Select(static run => run.Filter);

	[GeneratedRegex(@"--filter-not-trait\s+Lab=(?<lab>[A-Za-z0-9_-]+)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex LabExclusionFilter();

	[GeneratedRegex(@"--filter-trait\s+[""']?Lab=", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex LabSelection();

	[GeneratedRegex(@"--filter-trait\s+[""']?Category=ContainerLab", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex LabTierSelection();
}
