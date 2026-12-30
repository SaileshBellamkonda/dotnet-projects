// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>One run of a test group of <c>.github/ci/test-groups.json</c>.</summary>
/// <param name="Name">The name of the run: of its TRX report and, with coverage, of its leg.</param>
/// <param name="Title">The title of the run in the log of its job.</param>
/// <param name="Project">The project, or <see langword="null"/> for a script.</param>
/// <param name="Filter">The filter options, empty for none.</param>
/// <param name="WindowsFilter">The filter options added on Windows, empty for none.</param>
/// <param name="Coverage">Whether the run collects coverage.</param>
/// <param name="Os">The operating systems the run is limited to; empty for those of its group.</param>
/// <param name="IsTest">Whether the run is a test run of its project, and not a script or another program of the build output.</param>
internal sealed record CiRun(string Name, string Title, string? Project, string Filter, string WindowsFilter, bool Coverage, ImmutableArray<string> Os, bool IsTest);

/// <summary>One test group: one job of <c>ci-test.yml</c> per operating system.</summary>
/// <param name="Id">The id of the group.</param>
/// <param name="Os">The operating systems the group runs on.</param>
/// <param name="WindowsBuild">Whether the group runs on Windows from the Windows build output.</param>
/// <param name="Timeout">The timeout of the Linux job as the config writes it, or <see langword="null"/>.</param>
/// <param name="Runs">The runs of the group.</param>
/// <param name="Runtimes">The Berth runtimes the group runs on, one job each; empty for an ordinary group.</param>
internal sealed record CiGroup(string Id, ImmutableArray<string> Os, bool WindowsBuild, string? Timeout, ImmutableArray<CiRun> Runs, ImmutableArray<string> Runtimes)
{
	/// <summary>Gets the Berth runtime on which the Windows job of the group runs Linux containers, or <see langword="null"/>.</summary>
	public string? WindowsRuntime { get; init; }

	/// <summary>Gets the operating systems a run of the group runs on.</summary>
	/// <param name="run">The run.</param>
	/// <returns>The operating systems of the group, limited to those of the run.</returns>
	public IEnumerable<string> OsOf(CiRun run) => run.Os.IsEmpty ? Os : Os.Where(os => run.Os.Contains(os));
}

/// <summary>
/// The test groups of CI, read from <c>.github/ci/test-groups.json</c> the way <c>scripts/pwsh/Invoke-CiTestGroup.ps1</c> reads them.
/// </summary>
/// <param name="Groups">The groups.</param>
/// <param name="NotRunOnCi">The test projects that the config declares as not run.</param>
internal sealed record CiConfig(ImmutableArray<CiGroup> Groups, ImmutableArray<string> NotRunOnCi)
{
	/// <summary>The repository-relative path of the config.</summary>
	public const string PATH = ".github/ci/test-groups.json";

	/// <summary>The script that runs a group.</summary>
	public const string SCRIPT_PATH = "scripts/pwsh/Invoke-CiTestGroup.ps1";

	/// <summary>The line of the script that keeps the container tiers out of every test run on Windows.</summary>
	public const string WINDOWS_EXCLUSION_LINE = "$filters += '--filter-not-trait', 'Category=Docker', '--filter-not-trait', 'Category=ContainerLab', '--timeout', '10m'";

	/// <summary>The operating system name of Linux.</summary>
	public const string LINUX = "linux";

	/// <summary>The operating system name of Windows.</summary>
	public const string WINDOWS = "windows";

	/// <summary>The line of the script that keeps the labs out of a Windows run that has a runtime for Linux containers.</summary>
	public const string WINDOWS_RUNTIME_EXCLUSION_LINE = "$filters += '--filter-not-trait', 'Category=ContainerLab'";

	/// <summary>Gets every run with its group.</summary>
	public IEnumerable<(CiGroup Group, CiRun Run)> Runs => Groups.SelectMany(static group => group.Runs.Select(run => (group, run)));

	/// <summary>Gets the options a test run has on an operating system, as the script passes them to the test runner.</summary>
	/// <param name="group">The group of the run.</param>
	/// <param name="run">The run.</param>
	/// <param name="os">The operating system.</param>
	/// <returns>The filter options.</returns>
	public static string OptionsOf(CiGroup group, CiRun run, string os)
	{
		ArgumentNullException.ThrowIfNull(group);
		ArgumentNullException.ThrowIfNull(run);

		if (os != WINDOWS)
		{
			return run.Filter;
		}

		string excluded = group.WindowsRuntime is null
			? "--filter-not-trait Category=Docker --filter-not-trait Category=ContainerLab"
			: "--filter-not-trait Category=ContainerLab";
		return $"{run.Filter} {run.WindowsFilter} {excluded}".Trim();
	}

	/// <summary>Reads the real config.</summary>
	/// <returns>The config of the repository.</returns>
	public static CiConfig Read() => Parse(ReadJson());

	/// <summary>Reads the real config as JSON, for a control that changes it.</summary>
	/// <returns>The root object.</returns>
	public static JsonObject ReadJson() =>
		JsonNode.Parse(RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, PATH) ?? throw new InvalidOperationException($"{PATH} is missing."))!.AsObject();

	/// <summary>Parses a config.</summary>
	/// <param name="json">The text of the config.</param>
	/// <returns>The config.</returns>
	public static CiConfig Parse(string json) => Parse(JsonNode.Parse(json)!.AsObject());

	/// <summary>Parses a config.</summary>
	/// <param name="root">The root object of the config.</param>
	/// <returns>The config.</returns>
	public static CiConfig Parse(JsonObject root)
	{
		ArgumentNullException.ThrowIfNull(root);

		return new CiConfig(
			[.. root["groups"]!.AsArray().Select(static node => ParseGroup(node!.AsObject()))],
			Strings(root["notRunOnCi"]));
	}

	private static CiGroup ParseGroup(JsonObject group) => new(
		group["id"]!.GetValue<string>(),
		Strings(group["os"]),
		group["windowsBuild"]?.GetValue<bool>() == true,
		group["timeout"]?.ToString(),
		[.. group["runs"]!.AsArray().Select(static node => ParseRun(node!.AsObject()))],
		group["runtimes"] is JsonObject runtimes ? [.. runtimes.Select(static pair => pair.Key)] : [])
	{
		WindowsRuntime = group["windowsRuntime"]?.GetValue<string>(),
	};

	private static CiRun ParseRun(JsonObject run)
	{
		string? project = run["project"]?.GetValue<string>();
		return new CiRun(
			run["name"]!.GetValue<string>(),
			run["title"]!.GetValue<string>(),
			project,
			run["filter"]?.GetValue<string>() ?? string.Empty,
			run["windowsFilter"]?.GetValue<string>() ?? string.Empty,
			run["coverage"]?.GetValue<bool>() == true,
			Strings(run["os"]),
			project is not null && run["assembly"] is null && run["script"] is null);
	}

	private static ImmutableArray<string> Strings(JsonNode? node) =>
		node is JsonArray array ? [.. array.Select(static item => item!.GetValue<string>())] : [];
}
