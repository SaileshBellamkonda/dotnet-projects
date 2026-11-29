// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces the "no sleeping, time only from <see cref="TimeProvider"/>" rule in the read engine and the drivers of
/// <c>NetTiller.Core</c> and in the step and activity layers of the workflow and DTFx products. See <see cref="BannedApiRules"/>
/// for the banned calls and for how to extend the scanned folders.
/// </summary>
/// <remarks>
/// <para>
/// The scan reads code only: a banned call named in a comment, a documentation comment or a string is not a finding. The
/// controls below feed samples to the same rule function, so a pattern that stopped matching turns the suite red.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class BannedApiScanTests
{
	/// <summary>
	/// The path that the samples of the controls claim to have; it lies in a scanned folder.
	/// </summary>
	private const string SAMPLE_PATH = "src/nettiller/Core/Engine/Sample.cs";

	/// <summary>
	/// Verifies that no file in the scanned folders sleeps or reads the system clock.
	/// </summary>
	[Fact]
	public void ScannedFolders_ShouldNotSleepOrReadTheSystemClock()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files = LoadScannedFiles(root);

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan(files, BannedApiRules.ScannedPaths);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Sleeps and system-clock reads in the scanned folders (time comes only from TimeProvider)", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the scan sees the engine, driver (the umbrella package of the drivers included), profile, test-support, step and activity sources, so that a moved folder or a dropped list entry
	/// cannot make the rule pass on an empty set, and that every listed folder exists or lies below another listed folder.
	/// </summary>
	[Fact]
	public void ScannedPaths_ShouldHoldSourcesAndEachExistOrLieBelowAnother()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> files = [.. LoadScannedFiles(root).Select(static file => file.RelativePath)];
		IReadOnlyList<string> missing = BannedApiRules.FindMissingPaths(
			BannedApiRules.ScannedPaths,
			BannedApiRules.OptionalPaths,
			files,
			path => Directory.Exists(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar))));

		// Assert
		Assert.Contains("src/nettiller/Core/Engine/ReadSpec.cs", files);
		Assert.Contains("src/nettiller/Core/Drivers/DeviceDriver.cs", files);
		Assert.Contains(files, static path => path.StartsWith("src/nettiller/Core/Drivers/Platforms/", StringComparison.Ordinal));
		Assert.Contains("src/nettiller/Drivers/UmbrellaDriverExtensions.cs", files);
		Assert.Contains("src/nettiller/Governance/Approval/ApprovalBuilderExtensions.cs", files);
		Assert.Contains("src/nettiller/Governance/AuditChain/AuditChainBuilderExtensions.cs", files);
		Assert.Contains("src/nettiller/Governance/DenyLists/DenyListsBuilderExtensions.cs", files);
		Assert.Contains("src/nettiller/Governance/PolicyEngine/PolicyEngineBuilderExtensions.cs", files);
		Assert.Contains("src/nettiller/Profiles/Port/PortStateExtensions.cs", files);
		Assert.Contains("src/nettiller/Testing/TestProtocolBuilderExtensions.cs", files);
		Assert.Contains("src/nettiller/Workflow/Steps/Internal/NetTillerStepExecutor.cs", files);
		Assert.Contains("src/nettiller/DTFx/Activities/Internal/NetTillerActivityExecutor.cs", files);
		Assert.Contains(BannedApiRules.ScannedPaths, static path => path.Contains("**/Workflow/Steps", StringComparison.Ordinal));
		Assert.Contains(BannedApiRules.ScannedPaths, static path => path.Contains("**/DTFx/Activities", StringComparison.Ordinal));
		Assert.True(files.Count >= 20, $"The scan found only {files.Count} files in the scanned folders.");
		Assert.True(missing.Count == 0, ViolationMessage.Describe("Scanned folders that do not exist and are not below another scanned folder", missing));
	}

	/// <summary>
	/// Verifies that the scan holds a source of every vendor driver project that the tree holds (the vendors are found by name, and their number, eleven, is pinned), so a vendor project that moved out of the scanned folder of the drivers cannot escape the rule.
	/// </summary>
	[Fact]
	public void ScannedFolders_ShouldHoldASourceOfEveryVendorDriverProject()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		List<string> files = [.. LoadScannedFiles(graph.RepositoryRoot).Select(static file => file.RelativePath)];
		List<ProjectNode> vendors = VendorDriverRules.FindVendors(graph);

		// Act
		IReadOnlyList<string> unscanned = BannedApiRules.FindVendorsWithoutScannedSource(vendors, files);

		// Assert
		Assert.Equal(11, vendors.Count);
		Assert.True(unscanned.Count == 0, ViolationMessage.Describe("Vendor driver projects without a scanned source", unscanned));
	}

	/// <summary>
	/// Control: a vendor project whose folder holds no scanned file is a finding, whether its project moved out of the folder of the drivers or the only files near it lie in a folder that just starts like its own, while a vendor with a scanned file at any depth below its
	/// folder is not, and no vendor is no finding.
	/// </summary>
	[Fact]
	public void FindVendorsWithoutScannedSource_ShouldFlagAVendorWithoutAScannedFileAndAcceptTheOthers()
	{
		// Arrange
		ProjectNode acme = Vendor("NetTiller.Drivers.Acme", "src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj");
		ProjectNode beta = Vendor("NetTiller.Drivers.Beta", "src/nettiller/Drivers/Beta/NetTiller.Drivers.Beta.csproj");
		ProjectNode moved = Vendor("NetTiller.Drivers.Zed", "src/nettiller/Elsewhere/Zed/NetTiller.Drivers.Zed.csproj");
		string[] files = ["src/nettiller/Drivers/UmbrellaDriverExtensions.cs", "src/nettiller/Drivers/Acme/Internal/Detection/AcmeSignatures.cs", "src/nettiller/Drivers/BetaLike/BetaDriver.cs"];

		// Act
		IReadOnlyList<string> forMoved = BannedApiRules.FindVendorsWithoutScannedSource([acme, moved], files);
		IReadOnlyList<string> forLookAlike = BannedApiRules.FindVendorsWithoutScannedSource([acme, beta], files);
		IReadOnlyList<string> forBoth = BannedApiRules.FindVendorsWithoutScannedSource([moved, acme, beta], files);
		IReadOnlyList<string> forClean = BannedApiRules.FindVendorsWithoutScannedSource([acme], files);
		IReadOnlyList<string> forNone = BannedApiRules.FindVendorsWithoutScannedSource([], files);

		// Assert
		Assert.Multiple(
			() => Assert.Equal(["NetTiller.Drivers.Zed"], forMoved),
			() => Assert.Equal(["NetTiller.Drivers.Beta"], forLookAlike),
			() => Assert.Equal(["NetTiller.Drivers.Zed", "NetTiller.Drivers.Beta"], forBoth),
			() => Assert.Empty(forClean),
			() => Assert.Empty(forNone));
	}

	/// <summary>
	/// Control: every banned call is found, with the file, the line and the pattern that matched.
	/// </summary>
	/// <param name="code">A line of code holding the call.</param>
	/// <param name="pattern">The id of the pattern expected to match.</param>
	[Theory]
	[InlineData("await Task.Delay(100, cancellationToken);", "task-delay")]
	[InlineData("await System.Threading.Tasks.Task.Delay(timeout, timeProvider, cancellationToken);", "task-delay")]
	[InlineData("Thread.Sleep(10);", "thread-sleep")]
	[InlineData("DateTime started = DateTime.Now;", "datetime-now")]
	[InlineData("DateTime started = DateTime.UtcNow;", "datetime-now")]
	[InlineData("DateTime today = DateTime.Today;", "datetime-now")]
	[InlineData("DateTimeOffset started = DateTimeOffset.UtcNow;", "datetimeoffset-now")]
	[InlineData("DateTimeOffset started = DateTimeOffset.Now;", "datetimeoffset-now")]
	[InlineData("long ticks = Environment.TickCount64;", "tick-count")]
	[InlineData("int ticks = Environment.TickCount;", "tick-count")]
	[InlineData("using Timer timer = new Timer(callback);", "timer")]
	[InlineData("using System.Threading.Timer timer = new(callback, null, 0, 10);", "timer")]
	[InlineData("using PeriodicTimer timer = new(TimeSpan.FromSeconds(1));", "periodic-timer")]
	[InlineData("Stopwatch watch = Stopwatch.StartNew();", "stopwatch")]
	[InlineData("long now = Stopwatch.GetTimestamp();", "stopwatch")]
	[InlineData("TimeSpan elapsed = Stopwatch.GetElapsedTime(started);", "stopwatch")]
	[InlineData("TimeSpan elapsed = Stopwatch.GetElapsedTime(started, ended);", "stopwatch")]
	[InlineData("TimeSpan elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started, Stopwatch.GetTimestamp());", "stopwatch")]
	[InlineData("Stopwatch watch = new Stopwatch();", "stopwatch")]
	public void Rule_ShouldFlagEveryBannedCall(string code, string pattern)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(SAMPLE_PATH, $"namespace GoldBull.NetTiller.Engine;\r\n\r\ninternal static class Sample\r\n{{\r\n\tprivate static void Run()\r\n\t{{\r\n\t\t{code}\r\n\t}}\r\n}}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		Assert.Contains(violations, violation => violation.Rule.EndsWith(pattern, StringComparison.Ordinal) && violation.Line == 7);
		Assert.All(violations, static violation => Assert.Equal(SAMPLE_PATH, violation.File));
	}

	/// <summary>
	/// Control: a finding names the file, the line and the rule.
	/// </summary>
	[Fact]
	public void Rule_ShouldNameFileLineAndRule()
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse("src/nettiller/Core/Drivers/Platforms/Sample.cs", "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static Task Run() => Task.Delay(1);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(5, violation.Line);
		Assert.Equal("banned API task-delay", violation.Rule);
		Assert.Contains("src/nettiller/Core/Drivers/Platforms/Sample.cs(5)", violation.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: the folder of the drivers is scanned, so a sleep seeded in a file of the umbrella package or of a vendor project is a finding with the file, the line and the rule, while the same call in a folder that only starts like it, or in
	/// a file named like it, is not.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	[Theory]
	[InlineData("src/nettiller/Drivers/UmbrellaDriverExtensions.cs")]
	[InlineData("src/nettiller/Drivers/Acme/AcmeDriver.cs")]
	[InlineData("src/nettiller/Drivers/Acme/Internal/Detection/AcmeSignatures.cs")]
	public void Rule_ShouldScanTheUmbrellaAndTheVendorProjectsOfTheDrivers(string path)
	{
		// Arrange
		const string SOURCE = "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static Task Run() => Task.Delay(1);\r\n}\r\n";
		CSharpSourceFile seeded = CSharpSourceFile.Parse(path, SOURCE);
		CSharpSourceFile lookAlike = CSharpSourceFile.Parse("src/nettiller/DriversLike/Sample.cs", SOURCE);
		CSharpSourceFile namedLikeIt = CSharpSourceFile.Parse("src/nettiller/Drivers", SOURCE);

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([seeded, lookAlike, namedLikeIt], BannedApiRules.ScannedPaths);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(path, violation.File);
		Assert.Equal(5, violation.Line);
		Assert.Equal("banned API task-delay", violation.Rule);
	}

	/// <summary>
	/// Control: a sleep seeded in the test-support package is a finding, and the same call in the folder of the contract scenario sets below it (whose scenarios time real implementations), at any depth, is not; a folder that
	/// only starts like it, a file named like it and a folder of that name below another scanned folder stay scanned.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	/// <param name="scanned">Whether the rule scans the path.</param>
	[Theory]
	[InlineData("src/nettiller/Testing/Sample.cs", true)]
	[InlineData("src/nettiller/Testing/Internal/Sample.cs", true)]
	[InlineData("src/nettiller/Testing/ContractsLike/Sample.cs", true)]
	[InlineData("src/nettiller/Testing/Contracts", true)]
	[InlineData("src/nettiller/Core/Drivers/Testing/Contracts/Sample.cs", true)]
	[InlineData("src/nettiller/Testing/Contracts/Sample.cs", false)]
	[InlineData("src/nettiller/Testing/Contracts/Deep/Inner/Sample.cs", false)]
	public void Rule_ShouldScanTheTestSupportPackageButNotTheContractScenariosBelowIt(string path, bool scanned)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static Task Run() => Task.Delay(1);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);
		bool listed = BannedApiRules.IsScanned(path, BannedApiRules.ScannedPaths);

		// Assert
		Assert.Equal(scanned, listed);
		Assert.Equal(scanned ? 1 : 0, violations.Count);
		Assert.All(violations, violation => Assert.Equal(path, violation.File));
	}

	/// <summary>
	/// Control: the only folder left out of the scan is the folder of the contract scenario sets, written out, and it is a folder that exists on disk below a scanned folder, so a rename of the folder cannot
	/// leave an entry that excludes nothing.
	/// </summary>
	[Fact]
	public void ExcludedPaths_ShouldBeTheContractScenarioFolderBelowAScannedFolder()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		ImmutableArray<string> excluded = BannedApiRules.ExcludedPaths;

		// Assert
		Assert.Equal(["src/nettiller/Testing/Contracts"], excluded);
		Assert.All(excluded, folder => Assert.True(Directory.Exists(Path.Combine(root, folder.Replace('/', Path.DirectorySeparatorChar))), $"The excluded folder '{folder}' does not exist."));
		Assert.All(excluded, static folder => Assert.Contains(BannedApiRules.ScannedPaths, scanned => folder.StartsWith(scanned + "/", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Control: the folder of the drivers is an optional folder while no vendor project has moved in (an absent folder is not a finding) and a required one from then on (an absent folder is a finding); a folder that exists satisfies it either way.
	/// A listed folder that is missing, that is not optional and that lies below no other listed folder is a finding in both states, and so is a <c>**</c> entry that matches no file, while a folder below another listed folder is not. The
	/// shipped lists hold the folder as a scanned folder in either state.
	/// </summary>
	[Fact]
	public void FindMissingPaths_OnTheDriversFolder_ShouldFlagItOnlyWhenItIsRequired()
	{
		// Arrange
		string[] listed = ["src/nettiller/Core/Engine", "src/nettiller/Drivers"];
		string[] files = ["src/nettiller/Core/Engine/ReadSpec.cs"];
		static bool OnlyEngineExists(string path) => string.Equals(path, "src/nettiller/Core/Engine", StringComparison.Ordinal);

		// Act
		IReadOnlyList<string> optionalAndAbsent = BannedApiRules.FindMissingPaths(listed, BannedApiRules.OptionalPathsFor(driversPathRequired: false), files, OnlyEngineExists);
		IReadOnlyList<string> requiredAndAbsent = BannedApiRules.FindMissingPaths(listed, BannedApiRules.OptionalPathsFor(driversPathRequired: true), files, OnlyEngineExists);
		IReadOnlyList<string> requiredAndPresent = BannedApiRules.FindMissingPaths(listed, BannedApiRules.OptionalPathsFor(driversPathRequired: true), files, static _ => true);
		IReadOnlyList<string> otherMissing = BannedApiRules.FindMissingPaths(["src/nettiller/Gone", "src/nettiller/Drivers"], BannedApiRules.OptionalPathsFor(driversPathRequired: false), [], static _ => false);
		IReadOnlyList<string> belowAnother = BannedApiRules.FindMissingPaths(["src/nettiller/Core", "src/nettiller/Core/Gone"], [], [], static path => string.Equals(path, "src/nettiller/Core", StringComparison.Ordinal));
		IReadOnlyList<string> starWithoutFiles = BannedApiRules.FindMissingPaths(["src/nettiller/**/Workflow/Steps"], [], [], static _ => false);
		IReadOnlyList<string> starWithFiles = BannedApiRules.FindMissingPaths(["src/nettiller/**/Workflow/Steps"], [], ["src/nettiller/Workflow/Steps/A.cs"], static _ => false);

		// Assert
		Assert.Empty(optionalAndAbsent);
		Assert.Equal(["src/nettiller/Drivers"], requiredAndAbsent);
		Assert.Empty(requiredAndPresent);
		Assert.Equal(["src/nettiller/Gone"], otherMissing);
		Assert.Empty(belowAnother);
		Assert.Equal(["src/nettiller/**/Workflow/Steps"], starWithoutFiles);
		Assert.Empty(starWithFiles);
		Assert.Equal(["src/nettiller/Drivers"], BannedApiRules.OptionalPathsFor(driversPathRequired: false));
		Assert.Empty(BannedApiRules.OptionalPathsFor(driversPathRequired: true));
		Assert.Contains("src/nettiller/Drivers", BannedApiRules.ScannedPaths);
	}

	/// <summary>
	/// Control: the step layer and the activity layer are scanned, so a clock read there is a finding.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	[Theory]
	[InlineData("src/nettiller/Workflow/Steps/Internal/Sample.cs")]
	[InlineData("src/nettiller/Workflow/Steps/Sample.cs")]
	[InlineData("src/nettiller/DTFx/Activities/Internal/Sample.cs")]
	[InlineData("src/nettiller/DTFx/Activities/Sample.cs")]
	public void Rule_ShouldScanTheStepAndActivityLayers(string path)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(path, violation.File);
		Assert.Equal(5, violation.Line);
		Assert.Equal("banned API stopwatch", violation.Rule);
	}

	/// <summary>
	/// Control: the folder of the approval project is scanned with everything below it, so a clock read there is a finding, while a folder that only starts like it and the folder that holds the governance projects are not.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	/// <param name="scanned">Whether the path lies in a scanned folder.</param>
	[Theory]
	[InlineData("src/nettiller/Governance/Approval/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/Approval/Internal/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/ApprovalLike/Sample.cs", false)]
	[InlineData("src/nettiller/GovernanceLike/Approval/Sample.cs", false)]
	[InlineData("src/nettiller/Governance/Sample.cs", false)]
	public void Rule_ShouldScanTheFolderOfTheApprovalProjectAndNotALookAlike(string path, bool scanned)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		Assert.Equal(scanned, violations.Count == 1);
		Assert.All(violations, violation => Assert.Equal(path, violation.File));
	}

	/// <summary>
	/// Control: the folder of the audit chain project is scanned with everything below it, so a clock read there is a finding, while a folder that only starts like it and the folder that holds the governance projects are not.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	/// <param name="scanned">Whether the path lies in a scanned folder.</param>
	[Theory]
	[InlineData("src/nettiller/Governance/AuditChain/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/AuditChain/Internal/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/AuditChainLike/Sample.cs", false)]
	[InlineData("src/nettiller/GovernanceLike/AuditChain/Sample.cs", false)]
	[InlineData("src/nettiller/Governance/Sample.cs", false)]
	public void Rule_ShouldScanTheFolderOfTheAuditChainProjectAndNotALookAlike(string path, bool scanned)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		Assert.Equal(scanned, violations.Count == 1);
		Assert.All(violations, violation => Assert.Equal(path, violation.File));
	}

	/// <summary>
	/// Control: the folder of the deny lists project is scanned with everything below it, so a clock read there is a finding, while a folder that only starts like it and the folder that holds the governance projects are not.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	/// <param name="scanned">Whether the path lies in a scanned folder.</param>
	[Theory]
	[InlineData("src/nettiller/Governance/DenyLists/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/DenyLists/Internal/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/DenyListsLike/Sample.cs", false)]
	[InlineData("src/nettiller/GovernanceLike/DenyLists/Sample.cs", false)]
	[InlineData("src/nettiller/Governance/Sample.cs", false)]
	public void Rule_ShouldScanTheFolderOfTheDenyListsProjectAndNotALookAlike(string path, bool scanned)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		Assert.Equal(scanned, violations.Count == 1);
		Assert.All(violations, violation => Assert.Equal(path, violation.File));
	}

	/// <summary>
	/// Control: the folder of the policy engine project is scanned with everything below it, so a clock read there is a finding, while a folder that only starts like it and the folder that holds the governance projects are not.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	/// <param name="scanned">Whether the path lies in a scanned folder.</param>
	[Theory]
	[InlineData("src/nettiller/Governance/PolicyEngine/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/PolicyEngine/Internal/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/PolicyEngineLike/Sample.cs", false)]
	[InlineData("src/nettiller/GovernanceLike/PolicyEngine/Sample.cs", false)]
	[InlineData("src/nettiller/Governance/Sample.cs", false)]
	public void Rule_ShouldScanTheFolderOfThePolicyEngineProjectAndNotALookAlike(string path, bool scanned)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		Assert.Equal(scanned, violations.Count == 1);
		Assert.All(violations, violation => Assert.Equal(path, violation.File));
	}

	/// <summary>
	/// Control: the step layer and the activity layer of a pack that is not the built-in one are scanned too, whatever the depth of the pack folder, so a clock read in a new satellite is a finding
	/// without anybody extending the list.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	[Theory]
	[InlineData("src/nettiller/Governance/Workflow/Steps/Sample.cs")]
	[InlineData("src/nettiller/Governance/Workflow/Steps/Internal/Sample.cs")]
	[InlineData("src/nettiller/Management/State/Workflow/Steps/Sample.cs")]
	[InlineData("src/nettiller/Governance/DTFx/Activities/Sample.cs")]
	[InlineData("src/nettiller/Management/State/DTFx/Activities/Internal/Sample.cs")]
	public void Rule_ShouldScanTheStepAndActivityLayersOfAnyPack(string path)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(path, violation.File);
		Assert.Equal("banned API stopwatch", violation.Rule);
	}

	/// <summary>
	/// Control: the other layers of a satellite, a folder whose name only starts like a layer, and a folder outside the product are not scanned, so the pattern does not reach further than the two layers.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	[Theory]
	[InlineData("src/nettiller/Governance/Workflow/Abstractions/Sample.cs")]
	[InlineData("src/nettiller/Governance/Workflow/Sample.cs")]
	[InlineData("src/nettiller/Governance/DTFx/Sample.cs")]
	[InlineData("src/nettiller/Governance/Sample.cs")]
	[InlineData("src/nettiller/Governance/Workflows/Steps/Sample.cs")]
	[InlineData("src/nettiller/Governance/Workflow/StepsLike/Sample.cs")]
	[InlineData("src/nettiller/Governance/DTFx/ActivitiesLike/Sample.cs")]
	[InlineData("src/servicenow/Governance/Workflow/Steps/Sample.cs")]
	public void Rule_ShouldNotScanTheOtherLayersOfASatellite(string path)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\n\r\ninternal static class Sample\r\n{\r\n\tprivate static TimeSpan Run(long start) => Stopwatch.GetElapsedTime(start);\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = BannedApiRules.Scan([file], BannedApiRules.ScannedPaths);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a <c>**</c> segment of a scanned-folder entry stands for any number of folders, none included, and for nothing else: the folder behind it must follow at a segment border, a file named like the
	/// folder does not count, and a plain entry still covers everything below it.
	/// </summary>
	[Fact]
	public void IsScanned_WithAGlobEntry_ShouldMatchZeroOrMoreFoldersAtSegmentBorders()
	{
		// Arrange
		string[] entry = ["src/a/**/Layer"];

		// Act
		bool zero = BannedApiRules.IsScanned("src/a/Layer/X.cs", entry);
		bool one = BannedApiRules.IsScanned("src/a/Pack/Layer/X.cs", entry);
		bool two = BannedApiRules.IsScanned("src/a/Pack/Sub/Layer/Deep/X.cs", entry);
		bool prefixOnly = BannedApiRules.IsScanned("src/a/Pack/LayerLike/X.cs", entry);
		bool otherCase = BannedApiRules.IsScanned("src/a/Pack/layer/X.cs", entry);
		bool fileNamedLikeTheFolder = BannedApiRules.IsScanned("src/a/Layer", entry);
		bool otherRoot = BannedApiRules.IsScanned("src/b/Pack/Layer/X.cs", entry);
		bool plain = BannedApiRules.IsScanned("src/a/Pack/X.cs", ["src/a/Pack"]);
		bool plainSibling = BannedApiRules.IsScanned("src/a/PackLike/X.cs", ["src/a/Pack"]);
		string root = BannedApiRules.LiteralRoot("src/a/**/Layer");

		// Assert
		Assert.True(zero);
		Assert.True(one);
		Assert.True(two);
		Assert.False(prefixOnly);
		Assert.False(otherCase);
		Assert.False(fileNamedLikeTheFolder);
		Assert.False(otherRoot);
		Assert.True(plain);
		Assert.False(plainSibling);
		Assert.Equal("src/a", root);
		Assert.Equal("src/a/Pack", BannedApiRules.LiteralRoot("src/a/Pack/"));
	}

	/// <summary>
	/// Control: the listing of the scanned files holds the files of the scanned folders and nothing else (the literal root of a glob entry covers more than the entry), and lists each file once however many
	/// entries cover it (an entry and a folder below it).
	/// </summary>
	[Fact]
	public void EnumerateScanned_ShouldListEachFileOfTheScannedFoldersOnceAndNothingElse()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		string[] overlapping = ["src/nettiller/Workflow", "src/nettiller/Workflow/Steps", "src/nettiller/**/DTFx/Activities"];

		// Act
		IReadOnlyList<string> files = BannedApiRules.EnumerateScanned(root, overlapping);

		// Assert
		Assert.Single(files, static path => string.Equals(path, "src/nettiller/Workflow/Steps/NetTillerStepOptions.cs", StringComparison.Ordinal));
		Assert.Contains("src/nettiller/Workflow/NetTiller.Workflow.csproj", files);
		Assert.Contains("src/nettiller/DTFx/Activities/NetTillerActivityOptions.cs", files);
		Assert.DoesNotContain(files, static path => path.StartsWith("src/nettiller/Core/", StringComparison.Ordinal));
		Assert.DoesNotContain(files, static path => path.StartsWith("src/nettiller/DTFx/Abstractions/", StringComparison.Ordinal));
		Assert.DoesNotContain(files, static path => path.StartsWith("src/nettiller/Profiles/", StringComparison.Ordinal));
		Assert.Equal(files.Count, files.Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>
	/// Control: time through <see cref="TimeProvider"/>, names in comments and strings, and files outside the scanned folders
	/// are not findings, and a folder added to the list is scanned.
	/// </summary>
	[Fact]
	public void Rule_ShouldAcceptTimeProviderCodeAndScanOnlyTheListedFolders()
	{
		// Arrange
		const string CLEAN = """
			namespace X;

			internal static class Sample
			{
				// Task.Delay and DateTime.UtcNow appear only in this comment.
				private const string TEXT = "Thread.Sleep(1) and Stopwatch.StartNew()";

				private static long Run(TimeProvider time, long started) => time.GetUtcNow().Ticks + time.GetTimestamp() + (long)time.GetElapsedTime(started).TotalMilliseconds;
			}
			""";
		const string DIRTY = "namespace X;\r\ninternal static class S { static DateTime N() => DateTime.UtcNow; }\r\n";
		CSharpSourceFile clean = CSharpSourceFile.Parse("src/nettiller/Core/Engine/Clean.cs", CLEAN);
		CSharpSourceFile outside = CSharpSourceFile.Parse("src/nettiller/Core/Sessions/Outside.cs", DIRTY);
		CSharpSourceFile later = CSharpSourceFile.Parse("src/nettiller/Core/Connections/Later.cs", DIRTY);

		// Act
		IReadOnlyList<SourceViolation> forClean = BannedApiRules.Scan([clean, outside, later], BannedApiRules.ScannedPaths);
		IReadOnlyList<SourceViolation> forExtended = BannedApiRules.Scan([clean, outside, later], [.. BannedApiRules.ScannedPaths, "src/nettiller/Core/Connections"]);

		// Assert
		Assert.Empty(forClean);
		SourceViolation violation = Assert.Single(forExtended);
		Assert.Equal("src/nettiller/Core/Connections/Later.cs", violation.File);
	}

	private static ProjectNode Vendor(string name, string relativePath) => new(name, relativePath, ProjectTier.Library, null, []);

	/// <summary>
	/// Reads and parses every C# file of the scanned folders.
	/// </summary>
	/// <param name="root">The absolute path of the repository root.</param>
	/// <returns>The parsed files, each once, in path order per folder.</returns>
	private static List<CSharpSourceFile> LoadScannedFiles(string root) =>
	[
		.. BannedApiRules.EnumerateScanned(root, BannedApiRules.ScannedPaths)
			.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(path => CSharpSourceFile.Load(root, path)),
	];
}
