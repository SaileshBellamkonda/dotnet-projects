// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.AgentDotNet.Execution.Projects;

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Represents which test classes of one project a change is known not to reach.
/// </summary>
/// <param name="Excluded">The classes to leave out; empty to run the whole project.</param>
/// <param name="Note">What the map decided, or <see langword="null"/> when there is no map.</param>
internal sealed record Narrowing(IReadOnlyList<string> Excluded, string? Note);

/// <summary>
/// Decides from a stored map which classes of a selected test project need not run.
/// </summary>
/// <remarks>
/// <para>
/// Only classes that the map proves unrelated are left out, so a class it does not know always runs. The whole project
/// runs when anything is in doubt: the map is stale, a changed file is of the test project, a declared input, of a
/// project that runs at build time, not covered, or changed more than member bodies since the base of the change.
/// </para>
/// </remarks>
internal static class CoverageNarrower
{
	/// <summary>
	/// Decides for one test project.
	/// </summary>
	/// <param name="map">The project map of the selection.</param>
	/// <param name="root">The workspace root.</param>
	/// <param name="project">The selected test project.</param>
	/// <param name="configuration">The configuration of the run.</param>
	/// <param name="changed">The changed files that reach the project, with full paths.</param>
	/// <param name="baseline">
	/// The declarations of the changed C# files as they are at the base of the change, by full path; see
	/// <see cref="BaselineSurfaces"/>. A file that is not in it cannot be narrowed.
	/// </param>
	/// <param name="irrelevantFiles">The globs of the files that select nothing.</param>
	/// <param name="known">Files read for another project of the same selection.</param>
	public static Narrowing Narrow(
		ProjectMap map,
		string root,
		string project,
		string configuration,
		IReadOnlyCollection<string> changed,
		IReadOnlyDictionary<string, string> baseline,
		IEnumerable<string> irrelevantFiles,
		Dictionary<string, CoverageInput> known)
	{
		if (new CoverageMapStore(root).Load(project, configuration) is not CoverageMap coverage)
		{
			return new Narrowing([], null);
		}

		if (map.AlwaysRuns(project))
		{
			return Whole("the project declares that it always runs");
		}

		if (changed.Count == 0 || changed.Any(file => map.FindOwners(file).Contains(project, PathResolver.Comparer) || map.FindDeclaring(file).Count > 0))
		{
			return Whole("a file of the test project or a declared input changed");
		}

		// A generator or analyzer changes code that no test of it executes, and no map links that code back to it.
		HashSet<string> buildTime = map.BuildTimeClosure(project);
		if (changed.Any(file => map.FindOwners(file).Any(buildTime.Contains)))
		{
			return Whole("a file of a project that runs at build time changed");
		}

		Dictionary<string, CoverageInput> recorded = new(coverage.Inputs, PathResolver.Comparer);
		Dictionary<string, string[]> files = new(coverage.Files, PathResolver.Comparer);
		Dictionary<string, CoverageInput> current = CoverageInputs.Read(map, root, project, irrelevantFiles, known);
		HashSet<string> hiding = new(
			current.Where(static pair => pair.Value.Hides).SelectMany(pair => map.FindOwners(CoverageInputs.Full(root, pair.Key))),
			PathResolver.Comparer);
		HashSet<string> reaching = new(PathResolver.Comparer);
		HashSet<string> covering = new(StringComparer.Ordinal);
		foreach (string file in changed)
		{
			if (CoverageInputs.Relative(root, file) is not string name
				|| !current.TryGetValue(name, out CoverageInput? now)
				|| !recorded.TryGetValue(name, out CoverageInput? then)
				|| !files.TryGetValue(name, out string[]? classes))
			{
				return Whole($"{Text(root, file)} is not covered by the map");
			}

			// The map can have been built with the change in place, so the base of the change is compared too.
			if (now.Surface is null || now.Surface != then.Surface || !baseline.TryGetValue(file, out string? before) || before != now.Surface)
			{
				return Whole($"{Text(root, file)} changed more than member bodies, or cannot be compared with the base");
			}

			if (map.FindOwners(file).Any(hiding.Contains))
			{
				return Whole($"the project of {Text(root, file)} keeps members out of coverage from another file");
			}

			reaching.Add(name);
			covering.UnionWith(classes);
		}

		// A change that the map has not seen and that is not part of this one can lead a class to new code.
		string? stale = current
			.Where(pair => !recorded.TryGetValue(pair.Key, out CoverageInput? then) || then.Hash != pair.Value.Hash)
			.Select(static pair => pair.Key)
			.Concat(recorded.Keys.Where(name => !current.ContainsKey(name)))
			.Where(name => !reaching.Contains(name))
			.Order(StringComparer.Ordinal)
			.FirstOrDefault();
		if (stale is not null)
		{
			return Whole($"the map is stale, {Text(root, CoverageInputs.Full(root, stale))} changed since it was built");
		}

		string[] excluded = [.. coverage.Classes.Except(coverage.Opaque, StringComparer.Ordinal).Where(name => !covering.Contains(name))];
		return excluded.Length == 0
			? Whole("every mapped class may be reached")
			: new Narrowing(excluded, string.Create(
				CultureInfo.InvariantCulture,
				$"the coverage map leaves out {excluded.Length} of {coverage.Classes.Length} test classes"));
	}

	private static Narrowing Whole(string why) => new([], "every test class runs: " + why);

	// A line break in a file name would forge lines of the output.
	private static string Text(string root, string file)
		=> Diagnostics.SecretRedactor.Redact(Path.GetRelativePath(root, file).Replace('\\', '/').ReplaceLineEndings(" "));
}
