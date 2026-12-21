// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// Tests of the project closure of the RESTCONF pack: a host that adds only the package carries no engine, and a host that adds the Durable Task satellite carries the Durable Task engine and no workflow project.
/// </summary>
/// <remarks>
/// The closure is read from the project files by path, with no build. A closure that is read wrongly would pass every absence check below, so each check has a control that reads
/// a closure which does hold what the check looks for, and the reader itself is tested against a graph of project files that this class writes.
/// </remarks>
public sealed class ProjectClosureTests : IDisposable
{
	private static readonly string _root = ProjectClosure.FindRepositoryRoot();

	private readonly string _scratch = Path.Combine(Path.GetTempPath(), "restconf-dtfx-closure-" + Guid.NewGuid().ToString("N"));

	/// <summary>Removes the project files that a test wrote.</summary>
	public void Dispose()
	{
		if (Directory.Exists(_scratch))
		{
			Directory.Delete(_scratch, recursive: true);
		}
	}

	private static ProjectClosure.Closure Read(string relativePath) => ProjectClosure.Of(Path.Combine(_root, relativePath));

	private static string[] DurableTaskPackages(ProjectClosure.Closure closure) => [.. closure.Packages.Where(static name => name.Contains("DurableTask", StringComparison.OrdinalIgnoreCase))];

	/// <summary>
	/// Verifies that a host that references only the RESTCONF package has neither the Durable Task engine nor the workflow engine in its closure: nothing but the package and NetTiller.Core, no project with a <c>DTFx</c> or a <c>Workflow</c> segment, and no Durable Task package.
	/// </summary>
	[Fact]
	public void PackCore_Closure_HoldsNeitherTheDurableTaskNorTheWorkflowEngine()
	{
		// Arrange
		ProjectClosure.Closure closure = Read("src/nettiller/Protocol/RestConf/NetTiller.Protocol.RestConf.csproj");

		// Act
		string[] durableTask = ProjectClosure.WithSegment(closure, "DTFx");
		string[] workflow = ProjectClosure.WithSegment(closure, "Workflow");

		// Assert
		Assert.Equal(["NetTiller.Core", "NetTiller.Protocol.RestConf"], closure.Projects);
		Assert.Empty(durableTask);
		Assert.Empty(workflow);
		Assert.Empty(DurableTaskPackages(closure));
	}

	/// <summary>
	/// Verifies that a host that references the Durable Task satellite restores the projects that the satellite layout names and no others: the satellite, its contracts, the package, NetTiller.Core, the activity facade with what it brings, and the Durable Task
	/// engine; no workflow project, no other protocol package, and no package of its own beyond those that NetTiller.Core and the engine bring.
	/// </summary>
	[Fact]
	public void DurableTaskSatellite_Closure_HoldsTheProjectsOfTheLayoutAndNothingElse()
	{
		// Arrange
		ProjectClosure.Closure closure = Read("src/nettiller/Protocol/RestConf/DTFx/Activities/NetTiller.Protocol.RestConf.DTFx.Activities.csproj");

		// Act
		string[] workflow = ProjectClosure.WithSegment(closure, "Workflow");

		// Assert
		Assert.Equal(
			[
				"DTFx.Core",
				"NetTiller.Core",
				"NetTiller.DTFx.Abstractions",
				"NetTiller.DTFx.Activities",
				"NetTiller.Profiles",
				"NetTiller.Protocol.RestConf",
				"NetTiller.Protocol.RestConf.DTFx.Abstractions",
				"NetTiller.Protocol.RestConf.DTFx.Activities",
				"NetTiller.Templates.TextExtract",
				"TextExtract",
			],
			closure.Projects);
		Assert.Empty(workflow);
		Assert.DoesNotContain(closure.Projects, static name => name.StartsWith("NetTiller.Protocol.", StringComparison.Ordinal) && name != "NetTiller.Protocol.RestConf" && !name.StartsWith("NetTiller.Protocol.RestConf.", StringComparison.Ordinal));
		Assert.Equal(
			[
				"Castle.Core",
				"LLL.DurableTask.Worker",
				"Microsoft.Azure.DurableTask.Core",
				"Microsoft.Extensions.DependencyInjection.Abstractions",
				"Microsoft.Extensions.Logging.Abstractions",
				"Microsoft.Extensions.Options",
				"Microsoft.Extensions.Options.ConfigurationExtensions",
			],
			closure.Packages);
	}

	/// <summary>
	/// Verifies, as the control of the absence checks, that the closure of the Durable Task satellite is read in full: it holds the Durable Task packages that DTFx.Core brings, and the matcher finds them.
	/// </summary>
	[Fact]
	public void DurableTaskSatellite_Closure_HoldsADurableTaskPackageThatTheMatcherFinds()
	{
		// Arrange
		ProjectClosure.Closure closure = Read("src/nettiller/Protocol/RestConf/DTFx/Activities/NetTiller.Protocol.RestConf.DTFx.Activities.csproj");

		// Act
		string[] found = DurableTaskPackages(closure);

		// Assert
		Assert.Equal(["LLL.DurableTask.Worker", "Microsoft.Azure.DurableTask.Core"], found);
	}

	/// <summary>
	/// Verifies that the contract project of the satellite reaches the Durable Task contracts of NetTiller and nothing of the implementation: neither NetTiller.Core, nor the RESTCONF package, nor the facade project, and no workflow project.
	/// </summary>
	[Fact]
	public void DurableTaskAbstractions_Closure_HoldsNeitherCoreNorThePackageNorTheFacade()
	{
		// Arrange
		ProjectClosure.Closure closure = Read("src/nettiller/Protocol/RestConf/DTFx/Abstractions/NetTiller.Protocol.RestConf.DTFx.Abstractions.csproj");

		// Act
		string[] projects = [.. closure.Projects];

		// Assert
		Assert.Equal(["DTFx.Core", "NetTiller.DTFx.Abstractions", "NetTiller.Protocol.RestConf.DTFx.Abstractions"], projects);
		Assert.DoesNotContain("NetTiller.Core", projects);
		Assert.DoesNotContain("NetTiller.Protocol.RestConf", projects);
		Assert.DoesNotContain("NetTiller.DTFx.Activities", projects);
		Assert.Empty(ProjectClosure.WithSegment(closure, "Workflow"));
	}

	/// <summary>
	/// Verifies that the reader follows a reference through another project and not only the references of the start project (C is reachable only through B and D, and Pkg.Three is declared only by C), lists each project and each package once whatever the number of
	/// ways that reach it, ends on a cycle, and refuses a reference to a file that does not exist.
	/// </summary>
	[Fact]
	public void Of_FollowsReferencesThroughProjectsEndsOnACycleAndRefusesAMissingFile()
	{
		// Arrange
		_ = Directory.CreateDirectory(Path.Combine(_scratch, "a"));
		_ = Directory.CreateDirectory(Path.Combine(_scratch, "b"));
		_ = Directory.CreateDirectory(Path.Combine(_scratch, "c"));
		_ = Directory.CreateDirectory(Path.Combine(_scratch, "d"));
		File.WriteAllText(Path.Combine(_scratch, "a", "A.csproj"), "<Project><ItemGroup><ProjectReference Include=\"..\\b\\B.csproj\" /><ProjectReference Include=\"..\\d\\D.csproj\" /><PackageReference Include=\"Pkg.One\" /></ItemGroup></Project>");
		File.WriteAllText(Path.Combine(_scratch, "b", "B.csproj"), "<Project><ItemGroup><ProjectReference Include=\"..\\c\\C.csproj\" /><ProjectReference Include=\"..\\a\\A.csproj\" /><PackageReference Include=\"Pkg.Two\" /></ItemGroup></Project>");
		File.WriteAllText(Path.Combine(_scratch, "c", "C.csproj"), "<Project><ItemGroup><PackageReference Include=\"Pkg.One\" /><PackageReference Include=\"Pkg.Three\" /></ItemGroup></Project>");
		File.WriteAllText(Path.Combine(_scratch, "d", "D.csproj"), "<Project><ItemGroup><ProjectReference Include=\"..\\c\\C.csproj\" /></ItemGroup></Project>");
		File.WriteAllText(Path.Combine(_scratch, "a", "Broken.csproj"), "<Project><ItemGroup><ProjectReference Include=\"..\\missing\\Missing.csproj\" /></ItemGroup></Project>");

		// Act
		ProjectClosure.Closure closure = ProjectClosure.Of(Path.Combine(_scratch, "a", "A.csproj"));
		FileNotFoundException missing = Assert.Throws<FileNotFoundException>(() => ProjectClosure.Of(Path.Combine(_scratch, "a", "Broken.csproj")));

		// Assert
		Assert.Equal(["A", "B", "C", "D"], closure.Projects);
		Assert.Equal(["Pkg.One", "Pkg.Three", "Pkg.Two"], closure.Packages);
		Assert.Equal(Path.GetFullPath(Path.Combine(_scratch, "missing", "Missing.csproj")), missing.FileName);
	}

	/// <summary>
	/// Verifies, as the positive case of the checks for a Durable Task package, that the matcher returns the packages of the Durable Task engine from a closure that holds them, without regard to case, and leaves the other packages out; without it a matcher that
	/// matches nothing would pass every absence check above.
	/// </summary>
	[Fact]
	public void DurableTaskPackages_ForAClosureThatHoldsDurableTaskPackages_ReturnsThemAndNothingElse()
	{
		// Arrange
		ProjectClosure.Closure closure = new(["Any"], ["LLL.DurableTask.Worker", "Newtonsoft.Json", "durabletask.core", "Pkg.Other"]);

		// Act
		string[] found = DurableTaskPackages(closure);

		// Assert
		Assert.Equal(["LLL.DurableTask.Worker", "durabletask.core"], found);
	}

	/// <summary>
	/// Verifies that a segment is matched as a whole segment of the dotted name without regard to case: <c>Workflow</c> matches <c>NetTiller.Workflow.Steps</c>, <c>WORKFLOW</c> and a bare <c>Workflow</c>, and does not match <c>WorkflowKit</c> or <c>Workflows</c>.
	/// </summary>
	[Fact]
	public void WithSegment_MatchesWholeSegmentsOnly()
	{
		// Arrange
		ProjectClosure.Closure closure = new(["NetTiller.Workflow.Steps", "WORKFLOW", "Workflow", "WorkflowKit", "NetTiller.Workflows", "Other"], []);

		// Act
		string[] matched = ProjectClosure.WithSegment(closure, "Workflow");

		// Assert
		Assert.Equal(["NetTiller.Workflow.Steps", "WORKFLOW", "Workflow"], matched);
	}
}
