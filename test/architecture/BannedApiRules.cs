// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The banned-API rule of the read engine and the drivers of <c>NetTiller.Core</c>, of the umbrella package and the vendor projects of the device drivers (<c>src/nettiller/Drivers</c>), of the profiles package, of the management packages (<c>src/nettiller/Management</c>) and of the step and activity layers of the
/// workflow and DTFx products: no sleeping, and time only from <see cref="TimeProvider"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every wait in <c>Engine/</c> and <c>Drivers/</c> is <c>WaitForDataAsync(remaining)</c> on the transport, and every reading
/// of the clock goes through the injected <see cref="TimeProvider"/>. That keeps the engine deterministic under a fake clock
/// and stops a driver from reintroducing fixed quiet periods. Banned in those folders: <c>Task.Delay</c>,
/// <c>Thread.Sleep</c>, <c>DateTime.Now/UtcNow/Today</c>, <c>DateTimeOffset.Now/UtcNow</c>, <c>Environment.TickCount(64)</c>,
/// <c>new Timer(</c> (also <c>System.Threading.Timer</c> and <c>System.Timers.Timer</c>), <c>PeriodicTimer</c> and
/// <c>Stopwatch.StartNew/GetTimestamp/GetElapsedTime</c> or <c>new Stopwatch</c>.
/// </para>
/// <para>
/// The step layer (<c>Workflow/Steps</c>) and the activity layer (<c>DTFx/Activities</c>) read time only from the
/// <see cref="TimeProvider"/> of their executor, so the durations they report and record follow a fake clock like the deadlines
/// do. <c>Stopwatch.GetElapsedTime</c> is banned in both forms: the two-argument form turns two <c>Stopwatch</c> timestamps into
/// a time span, and fed with the timestamps of another <see cref="TimeProvider"/> it would scale them by the wrong frequency.
/// </para>
/// <para>
/// To scan more code, add its repository-relative folder to <see cref="ScannedPaths"/>. A folder covers everything below it,
/// so <c>Drivers/Platforms</c> is scanned through <c>Drivers</c>. A <c>**</c> segment stands for any number of folders (none included), so the step and activity
/// layers of every pack, at any depth below <c>src/nettiller</c>, are scanned without an entry of their own. Not covered, because it needs type information: a
/// <c>lock</c> on a plain <c>object</c> where <c>System.Threading.Lock</c> is required.
/// </para>
/// <para>
/// A listed folder must exist or lie below another listed folder (<see cref="FindMissingPaths"/>), except the <see cref="OptionalPaths"/>: the folder of the drivers (<see cref="DRIVERS_PATH"/>) is scanned whenever it exists and is required, because
/// the first vendor driver project is in it: <c>DRIVERS_PATH_REQUIRED</c> is <see langword="true"/>, so a moved or emptied folder cannot make the rule pass on an empty set.
/// </para>
/// <para>
/// <see cref="ExcludedPaths"/> lists the folders below a scanned folder that are not scanned, with everything below them: the folder of the contract scenario sets (<c>src/nettiller/Testing/Contracts</c>), whose scenarios measure the real elapsed time of implementations that run on real time (a transport that must answer within a bound, a lease that expires).
/// </para>
/// </remarks>
internal static partial class BannedApiRules
{
	/// <summary>
	/// The name that findings of this rule start with; the id of the pattern that matched follows it.
	/// </summary>
	public const string RULE = "banned API";

	/// <summary>
	/// The folders that the rule scans, each covering everything below it; a <c>**</c> segment stands for any number of folders, none included. Extend this list when new code must follow the
	/// same rules.
	/// </summary>
	public static readonly ImmutableArray<string> ScannedPaths =
	[
		"src/nettiller/Core/Engine",
		"src/nettiller/Core/Drivers",
		DRIVERS_PATH,
		"src/nettiller/Governance/Approval",
		"src/nettiller/Governance/AuditChain",
		"src/nettiller/Governance/DenyLists",
		"src/nettiller/Governance/PolicyEngine",
		"src/nettiller/Inventory",
		"src/nettiller/Management",
		"src/nettiller/Profiles",
		"src/nettiller/Resilience",
		"src/nettiller/Testing",
		"src/nettiller/**/Workflow/Steps",
		"src/nettiller/**/DTFx/Activities",
	];

	/// <summary>
	/// The folders below a scanned folder that the rule does not scan, with everything below them: the folder of the contract scenario sets, whose scenarios wait on and time the real implementations under test with <c>Task.Delay</c>, <c>Stopwatch</c> and <c>DateTime.UtcNow</c>. A folder is matched as a whole folder from
	/// the repository root, so <c>src/nettiller/Testing/ContractsLike</c> and <c>src/nettiller/Core/Drivers/Testing/Contracts</c> stay scanned.
	/// </summary>
	public static readonly ImmutableArray<string> ExcludedPaths = ["src/nettiller/Testing/Contracts"];

	/// <summary>
	/// The folder of the umbrella package of the device drivers and of the vendor driver projects, which is one of the <see cref="ScannedPaths"/>.
	/// </summary>
	public const string DRIVERS_PATH = "src/nettiller/Drivers";

	/// <summary>
	/// Whether <see cref="DRIVERS_PATH"/> must exist. It is <see langword="true"/> now that a vendor driver project is in the folder; <see langword="false"/> would make the folder an optional path again.
	/// </summary>
	private const bool DRIVERS_PATH_REQUIRED = true;

	/// <summary>
	/// The scanned folders that may be absent: <see cref="FindMissingPaths"/> does not report them. A folder that exists is scanned either way.
	/// </summary>
	public static readonly ImmutableArray<string> OptionalPaths = OptionalPathsFor(DRIVERS_PATH_REQUIRED);

	/// <summary>
	/// Gets the optional scanned folders for one state of the drivers folder.
	/// </summary>
	/// <param name="driversPathRequired">Whether <see cref="DRIVERS_PATH"/> must exist.</param>
	/// <returns><see cref="DRIVERS_PATH"/> when <paramref name="driversPathRequired"/> is <see langword="false"/>; none when it is <see langword="true"/>.</returns>
	public static ImmutableArray<string> OptionalPathsFor(bool driversPathRequired) => driversPathRequired ? [] : [DRIVERS_PATH];

	/// <summary>
	/// Finds the listed folders that name nothing: a folder that does not exist (a <c>**</c> entry: that matches none of the files) and does not lie below another listed folder, unless it is optional.
	/// </summary>
	/// <param name="scannedPaths">The listed folders, from <see cref="ScannedPaths"/>.</param>
	/// <param name="optionalPaths">The folders that may be absent, from <see cref="OptionalPaths"/>.</param>
	/// <param name="files">The repository-relative paths of the files that the scan found.</param>
	/// <param name="folderExists">Tells whether a listed folder (repository-relative, forward slashes) exists on disk.</param>
	/// <returns>The listed folders that are missing, in list order; empty when every one exists, lies below another or is optional.</returns>
	public static IReadOnlyList<string> FindMissingPaths(
		IReadOnlyList<string> scannedPaths,
		IReadOnlyCollection<string> optionalPaths,
		IReadOnlyCollection<string> files,
		Func<string, bool> folderExists)
	{
		ArgumentNullException.ThrowIfNull(scannedPaths);
		ArgumentNullException.ThrowIfNull(optionalPaths);
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(folderExists);

		return
		[
			.. scannedPaths
				.Where(path => (path.Contains("**", StringComparison.Ordinal)
						? !files.Any(file => IsScanned(file, [path]))
						: !folderExists(path))
					&& !optionalPaths.Contains(path, StringComparer.Ordinal)
					&& !scannedPaths.Any(other => !string.Equals(other, path, StringComparison.Ordinal) && path.StartsWith(other + "/", StringComparison.Ordinal))),
		];
	}

	/// <summary>
	/// Finds the vendor driver projects that no scanned file lies in: a vendor whose project folder holds no file that the scan found, so a vendor project that moved out of the scanned folders cannot escape the rule.
	/// </summary>
	/// <param name="vendors">The vendor driver projects, from <see cref="VendorDriverRules.FindVendors"/>.</param>
	/// <param name="scannedFiles">The repository-relative paths of the files that the scan found.</param>
	/// <returns>The names of the vendors without a scanned file, in the order of <paramref name="vendors"/>; empty when every vendor has one.</returns>
	/// <remarks>
	/// The folder of a vendor is the folder of its project file, matched as a whole folder, so a folder that only starts like it does not count.
	/// </remarks>
	public static IReadOnlyList<string> FindVendorsWithoutScannedSource(IEnumerable<ProjectNode> vendors, IReadOnlyCollection<string> scannedFiles)
	{
		ArgumentNullException.ThrowIfNull(vendors);
		ArgumentNullException.ThrowIfNull(scannedFiles);

		return
		[
			.. vendors
				.Where(vendor => !scannedFiles.Any(file => file.StartsWith(vendor.RelativePath[..(vendor.RelativePath.LastIndexOf('/') + 1)], StringComparison.Ordinal)))
				.Select(static vendor => vendor.Name),
		];
	}

	/// <summary>
	/// Gets the forbidden constructs.
	/// </summary>
	public static IReadOnlyList<BannedPattern> Patterns { get; } =
	[
		new("task-delay", TaskDelay(), "a sleep; wait on the transport with WaitForDataAsync(remaining) or Task.WaitAsync(timeout, TimeProvider, ct)"),
		new("thread-sleep", ThreadSleep(), "a blocking sleep"),
		new("datetime-now", DateTimeNow(), "reads the system clock; use the injected TimeProvider"),
		new("datetimeoffset-now", DateTimeOffsetNow(), "reads the system clock; use the injected TimeProvider"),
		new("tick-count", TickCount(), "reads the system clock; use TimeProvider.GetTimestamp"),
		new("timer", Timers(), "a timer that ignores the injected TimeProvider; use TimeProvider.CreateTimer"),
		new("periodic-timer", Periodic(), "a timer that ignores the injected TimeProvider; use TimeProvider.CreateTimer"),
		new("stopwatch", StopwatchUse(), "reads the system clock; use TimeProvider.GetTimestamp and GetElapsedTime"),
	];

	/// <summary>
	/// Determines whether a repository-relative path lies in a scanned folder.
	/// </summary>
	/// <param name="path">The file path.</param>
	/// <param name="scannedPaths">The scanned folders; a <c>**</c> segment stands for any number of folders, none included.</param>
	/// <returns><see langword="true"/> when the file is below one of the folders and below none of the <see cref="ExcludedPaths"/>.</returns>
	/// <remarks>
	/// Segments are compared whole, so <c>Workflows</c> is not <c>Workflow</c>. A path that ends at the folder itself (a file named like it) is not below it. A path below one of the <see cref="ExcludedPaths"/> is not in a scanned folder, whatever <paramref name="scannedPaths"/> holds.
	/// </remarks>
	public static bool IsScanned(string path, IReadOnlyList<string> scannedPaths)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentNullException.ThrowIfNull(scannedPaths);

		string[] segments = path.Split('/');

		return !ExcludedPaths.Any(folder => IsBelow(segments, 0, folder.Trim('/').Split('/'), 0))
			&& scannedPaths.Any(folder => IsBelow(segments, 0, folder.Trim('/').Split('/'), 0));
	}

	private static bool IsBelow(string[] path, int pathIndex, string[] folder, int folderIndex)
	{
		if (folderIndex == folder.Length)
		{
			return pathIndex < path.Length;
		}

		if (string.Equals(folder[folderIndex], "**", StringComparison.Ordinal))
		{
			for (int next = pathIndex; next <= path.Length; next++)
			{
				if (IsBelow(path, next, folder, folderIndex + 1))
				{
					return true;
				}
			}

			return false;
		}

		return pathIndex < path.Length
			&& string.Equals(path[pathIndex], folder[folderIndex], StringComparison.Ordinal)
			&& IsBelow(path, pathIndex + 1, folder, folderIndex + 1);
	}

	/// <summary>
	/// Gets the literal folder that a scanned-folder entry starts from: the entry up to its first <c>**</c> segment.
	/// </summary>
	/// <param name="folder">The scanned-folder entry.</param>
	/// <returns>The folder below which every file that the entry can match lies.</returns>
	public static string LiteralRoot(string folder)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(folder);

		return string.Join('/', folder.Trim('/').Split('/').TakeWhile(static segment => !string.Equals(segment, "**", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Lists the tracked files that lie in the scanned folders.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <param name="scannedPaths">The scanned folders.</param>
	/// <returns>The repository-relative paths of the matching files, each once.</returns>
	public static IReadOnlyList<string> EnumerateScanned(string repositoryRoot, IReadOnlyList<string> scannedPaths)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
		ArgumentNullException.ThrowIfNull(scannedPaths);

		return
		[
			.. scannedPaths
				.Select(LiteralRoot)
				.Distinct(StringComparer.Ordinal)
				.SelectMany(root => RepositoryFiles.Enumerate(repositoryRoot, root))
				.Where(path => IsScanned(path, scannedPaths))
				.Distinct(StringComparer.Ordinal),
		];
	}

	/// <summary>
	/// Scans the files that lie in the scanned folders and ignores the others.
	/// </summary>
	/// <param name="files">The parsed files.</param>
	/// <param name="scannedPaths">The scanned folders.</param>
	/// <returns>One finding per occurrence.</returns>
	public static IReadOnlyList<SourceViolation> Scan(IEnumerable<CSharpSourceFile> files, IReadOnlyList<string> scannedPaths)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(scannedPaths);

		return
		[
			.. files
				.Where(file => IsScanned(file.RelativePath, scannedPaths))
				.SelectMany(file => SourcePatternRules.Scan(file, Patterns, RULE)),
		];
	}

	/// <summary>
	/// Matches a call of <c>Task.Delay</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bTask\s*\.\s*Delay\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex TaskDelay();

	/// <summary>
	/// Matches a call of <c>Thread.Sleep</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bThread\s*\.\s*Sleep\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ThreadSleep();

	/// <summary>
	/// Matches a read of <c>DateTime.Now</c>, <c>DateTime.UtcNow</c> or <c>DateTime.Today</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bDateTime\s*\.\s*(?:Now|UtcNow|Today)\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex DateTimeNow();

	/// <summary>
	/// Matches a read of <c>DateTimeOffset.Now</c> or <c>DateTimeOffset.UtcNow</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bDateTimeOffset\s*\.\s*(?:Now|UtcNow)\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex DateTimeOffsetNow();

	/// <summary>
	/// Matches a read of <c>Environment.TickCount</c> or <c>Environment.TickCount64</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bEnvironment\s*\.\s*TickCount(?:64)?\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex TickCount();

	/// <summary>
	/// Matches the creation of a <c>System.Threading.Timer</c> or <c>System.Timers.Timer</c>, and any qualified mention of them.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bnew\s+(?:System\s*\.\s*(?:Threading|Timers)\s*\.\s*)?Timer\s*\(|\bSystem\s*\.\s*(?:Threading|Timers)\s*\.\s*Timer\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex Timers();

	/// <summary>
	/// Matches any mention of <c>PeriodicTimer</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bPeriodicTimer\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex Periodic();

	/// <summary>
	/// Matches <c>Stopwatch.StartNew</c>, <c>Stopwatch.GetTimestamp</c>, <c>Stopwatch.GetElapsedTime</c> (both overloads) and the creation of a <c>Stopwatch</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bStopwatch\s*\.\s*(?:StartNew|GetTimestamp|GetElapsedTime)\b|\bnew\s+(?:System\s*\.\s*Diagnostics\s*\.\s*)?Stopwatch\b", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex StopwatchUse();
}
