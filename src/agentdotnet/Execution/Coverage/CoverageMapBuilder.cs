// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Xml;

using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Processes;
using GoldBull.AgentDotNet.Execution.Projects;
using GoldBull.AgentDotNet.Execution.Testing;

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Builds the map of one test project: a run that lists the classes, then one coverage run for each class.
/// </summary>
/// <remarks>
/// The runs are one after the other, as a coverage run rewrites assemblies on disk. A class whose run fails, skips a test
/// or can depend on code outside its process is recorded as one that always runs.
/// </remarks>
internal sealed class CoverageMapBuilder(ExecutionSettings settings, ProjectMap map, string root)
{
	/// <summary>
	/// Gets the variables of the test processes; see <see cref="ProcessRunner.Variables"/>.
	/// </summary>
	internal IReadOnlyDictionary<string, string?>? Variables { get; init; }

	/// <summary>
	/// Builds and stores the map, or removes the old one when no new one can be built.
	/// </summary>
	/// <returns>Whether a map was stored, and what to tell about it.</returns>
	public async Task<(bool Stored, string Note)> BuildAsync(string project, string folder, CancellationToken cancellationToken)
	{
		CoverageMapStore store = new(root);
		store.Delete(project, settings.Configuration);
		TestProjectFacts facts = TestProjectFacts.Read(project);
		if (facts.ReportOption != TestProjectFacts.XUNIT_REPORT || !facts.CollectsCoverage)
		{
			return (false, "needs xUnit v3 and Microsoft.Testing.Extensions.CodeCoverage");
		}

		if (map.AlwaysRuns(project))
		{
			return (false, "always runs, so it is never narrowed");
		}

		Dictionary<string, CoverageInput> inputs = CoverageInputs.Read(map, root, project, settings.IrrelevantFiles);

		string full = Path.Join(folder, "full");
		ProcessResult listed = await RunAsync(project, full, [], cancellationToken).ConfigureAwait(false);
		if (listed.ExitCode is not (0 or 2))
		{
			return (false, "the full run did not run its tests; see the log in " + full);
		}

		IReadOnlyList<string> classes = [.. Read(full, "*.trx", CoverageReportReader.ReadTestClasses).Order(StringComparer.Ordinal)];
		if (classes.Count == 0)
		{
			return (false, "the full run reported no test class");
		}

		Dictionary<string, List<string>> files = new(StringComparer.Ordinal);
		List<string> opaque = [];
		Dictionary<string, bool> marked = new(PathResolver.Comparer);
		string[] own = [.. inputs.Keys.Where(name => map.FindOwners(CoverageInputs.Full(root, name)).Contains(project, PathResolver.Comparer))];
		for (int index = 0; index < classes.Count; index++)
		{
			string name = classes[index];
			string results = Path.Join(folder, index.ToString(CultureInfo.InvariantCulture));
			ProcessResult run = await RunAsync(
				project,
				results,
				["--no-build", "--filter-class", name, "--coverage", "--coverage-output-format", "cobertura"],
				cancellationToken).ConfigureAwait(false);

			string[] reports = Directory.Exists(results) ? Directory.GetFiles(results, "*.cobertura.xml", SearchOption.AllDirectories) : [];
			string[] covered =
			[
				.. Read(results, "*.cobertura.xml", CoverageReportReader.ReadCoveredFiles)
					.Select(file => CoverageInputs.Relative(root, Resolve(file)))
					.OfType<string>()
					.Where(inputs.ContainsKey),
			];
			foreach (string file in covered)
			{
				if (!files.TryGetValue(file, out List<string>? covering))
				{
					files.Add(file, covering = []);
				}

				covering.Add(name);
			}

			// The test assembly is not always part of a report; then all of its sources are looked at.
			IEnumerable<string> looked = covered.Intersect(own, PathResolver.Comparer).Any() ? covered : covered.Concat(own);
			if (run.ExitCode != 0
				|| reports.Length < facts.Frameworks
				|| !Passed(results, facts.Frameworks)
				|| !covered.Except(own, PathResolver.Comparer).Any()
				|| looked.Any(IsMarked))
			{
				opaque.Add(name);
			}
		}

		Dictionary<string, CoverageInput> after = CoverageInputs.Read(map, root, project, settings.IrrelevantFiles);
		if (after.Count != inputs.Count || after.Any(pair => !inputs.TryGetValue(pair.Key, out CoverageInput? before) || before.Hash != pair.Value.Hash))
		{
			return (false, "files changed while the map was built");
		}

		store.Save(project, settings.Configuration, new CoverageMap
		{
			Version = CoverageMap.CURRENT_VERSION,
			Inputs = inputs,
			Files = files.ToDictionary(static pair => pair.Key, static pair => pair.Value.ToArray(), StringComparer.Ordinal),
			Classes = [.. classes],
			Opaque = [.. opaque],
		});
		return (true, string.Create(CultureInfo.InvariantCulture, $"mapped {classes.Count} test classes, {opaque.Count} of them always run"));

		bool IsMarked(string name)
		{
			if (!marked.TryGetValue(name, out bool found))
			{
				string file = CoverageInputs.Full(root, name);
				IReadOnlyList<string> owners = map.FindOwners(file);
				found = name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
					&& !(owners.Count > 0 && owners.All(map.TrustsChildren))
					&& OpaqueCodeMarkers.IsFound(File.ReadAllText(file));
				marked.Add(name, found);
			}

			return found;
		}
	}

	private async Task<ProcessResult> RunAsync(string project, string results, string[] more, CancellationToken cancellationToken)
	{
		Directory.CreateDirectory(results);
		List<string> arguments =
		[
			"test", "--project", project, "-c", settings.Configuration, "--results-directory", results, TestProjectFacts.XUNIT_REPORT, .. more,
		];
		return await new ProcessRunner(settings) { Variables = Variables }
			.RunDotnetAsync(arguments, Path.GetDirectoryName(project)!, Path.Join(results, "test.log"), cancellationToken: cancellationToken)
			.ConfigureAwait(false);
	}

	// A test that was skipped, as one whose container engine is missing, executed nothing of what it needs.
	private static bool Passed(string folder, int frameworks)
	{
		try
		{
			TrxSummary[] summaries = [.. Directory.EnumerateFiles(folder, "*.trx", SearchOption.AllDirectories).Select(TrxReader.Read)];
			return summaries.Length >= frameworks && summaries.All(static summary => summary is { Passed: > 0, Failed: 0, Skipped: 0 });
		}
		catch (Exception exception) when (exception is XmlException or IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	// A report that cannot be read counts as none.
	private static IEnumerable<string> Read(string folder, string pattern, Func<string, IReadOnlyList<string>> read)
	{
		try
		{
			return [.. Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories).SelectMany(read).Distinct(StringComparer.Ordinal)];
		}
		catch (Exception exception) when (exception is XmlException or IOException or UnauthorizedAccessException or ArgumentException)
		{
			return [];
		}
	}

	private static string Resolve(string file)
		=> Path.GetDirectoryName(file) is string folder ? Path.Join(WorkspacePath.Resolve(folder, folder), Path.GetFileName(file)) : file;
}
