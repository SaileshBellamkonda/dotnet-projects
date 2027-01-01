// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample.DTFx.Activities;

/// <summary>
/// Tests of the project closure of the sample pack: a host that adds only the pack core carries no engine, and a host that adds the Durable Task satellite carries the Durable Task engine and no workflow project.
/// </summary>
/// <remarks>
/// The closure is read from the project files by path, because the samples are outside the project graph of the architecture suite. A closure that is read wrongly would pass every absence check below, so each check has a control that reads
/// a closure which does hold what the check looks for.
/// </remarks>
public sealed class ProjectClosureTests : IDisposable
{
	private static readonly string _root = ProjectClosure.FindRepositoryRoot();

	private readonly string _scratch = Path.Combine(Path.GetTempPath(), "sample-closure-" + Guid.NewGuid().ToString("N"));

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
	/// Verifies that a host that references only the pack core has neither the Durable Task engine nor the workflow engine in its closure: no project with a <c>DTFx</c> or a <c>Workflow</c> segment, and no Durable Task package.
	/// </summary>
	[Fact]
	public void SampleCore_Closure_HoldsNeitherTheDurableTaskNorTheWorkflowEngine()
	{
		// Arrange
		ProjectClosure.Closure closure = Read("samples/NetTiller/ThirdPartyExtension/NetTiller.Sample.csproj");

		// Act
		string[] durableTask = ProjectClosure.WithSegment(closure, "DTFx");
		string[] workflow = ProjectClosure.WithSegment(closure, "Workflow");

		// Assert
		Assert.Contains("NetTiller.Sample", closure.Projects);
		Assert.Contains("NetTiller.Core", closure.Projects);
		Assert.Empty(durableTask);
		Assert.Empty(workflow);
		Assert.Empty(DurableTaskPackages(closure));
	}

	/// <summary>
	/// Verifies that a host that references the Durable Task satellite restores no workflow project: the closure holds no project with a <c>Workflow</c> segment.
	/// </summary>
	[Fact]
	public void DurableTaskSatellite_Closure_HoldsNoWorkflowProject()
	{
		// Arrange
		ProjectClosure.Closure closure = Read("samples/NetTiller/DTFx/ThirdPartyExtension/Activities/NetTiller.Sample.DTFx.Activities.csproj");

		// Act
		string[] workflow = ProjectClosure.WithSegment(closure, "Workflow");

		// Assert
		Assert.Empty(workflow);
		Assert.DoesNotContain("Workflow", closure.Projects);
	}

	/// <summary>
	/// Verifies, as the control of the absence checks, that the closure of the Durable Task satellite is read in full: it holds the satellite, its contracts, the pack core, the facade project, the Durable Task contracts of NetTiller and DTFx.Core, and the
	/// Durable Task package that DTFx.Core brings.
	/// </summary>
	[Fact]
	public void DurableTaskSatellite_Closure_HoldsTheContractsThePackCoreTheFacadeAndTheEngine()
	{
		// Arrange
		ProjectClosure.Closure closure = Read("samples/NetTiller/DTFx/ThirdPartyExtension/Activities/NetTiller.Sample.DTFx.Activities.csproj");

		// Act
		string[] withTheDurableTaskSegment = ProjectClosure.WithSegment(closure, "DTFx");

		// Assert
		Assert.Equal(
			[
				"DTFx.Core",
				"NetTiller.DTFx.Abstractions",
				"NetTiller.DTFx.Activities",
				"NetTiller.Sample.DTFx.Abstractions",
				"NetTiller.Sample.DTFx.Activities",
			],
			withTheDurableTaskSegment);
		Assert.Contains("NetTiller.Sample", closure.Projects);
		Assert.Contains("NetTiller.Core", closure.Projects);
		Assert.Contains("LLL.DurableTask.Worker", closure.Packages);
	}

	/// <summary>
	/// Verifies, on the closure of the Durable Task satellite, that the matcher finds the Durable Task packages that DTFx.Core brings: the closure that the absence checks of the other tests are measured against does hold one.
	/// </summary>
	[Fact]
	public void DurableTaskSatellite_Closure_HoldsADurableTaskPackageThatTheMatcherFinds()
	{
		// Arrange
		ProjectClosure.Closure closure = Read("samples/NetTiller/DTFx/ThirdPartyExtension/Activities/NetTiller.Sample.DTFx.Activities.csproj");

		// Act
		string[] found = DurableTaskPackages(closure);

		// Assert
		Assert.Equal(["LLL.DurableTask.Worker", "Microsoft.Azure.DurableTask.Core"], found);
	}

	/// <summary>
	/// Verifies that the contract project of the satellite reaches the Durable Task contracts of NetTiller and nothing of the implementation: neither NetTiller.Core, nor the pack core, nor the facade project.
	/// </summary>
	[Fact]
	public void DurableTaskAbstractions_Closure_HoldsNeitherCoreNorThePackCoreNorTheFacade()
	{
		// Arrange
		ProjectClosure.Closure closure = Read("samples/NetTiller/DTFx/ThirdPartyExtension/Abstractions/NetTiller.Sample.DTFx.Abstractions.csproj");

		// Act
		string[] projects = [.. closure.Projects];

		// Assert
		Assert.Contains("NetTiller.DTFx.Abstractions", projects);
		Assert.DoesNotContain("NetTiller.Core", projects);
		Assert.DoesNotContain("NetTiller.Sample", projects);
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
