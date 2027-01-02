// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Projects;

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Tests for <see cref="CoverageNarrower"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CoverageNarrowerTests : IDisposable
{
	private const string CONFIGURATION = "Debug";

	private readonly SampleSolution _sample = new();

	public CoverageNarrowerTests()
	{
		_sample.WriteProject("Tests", SampleSolution.Reference("App") + "<PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup>");
		_sample.Write("class LibType { int One() => 1; }", "Lib", "Code.cs");
		_sample.Write("class Unused { int Two() => 2; }", "Lib", "Unused.cs");
	}

	public void Dispose() => _sample.Dispose();

	[Fact]
	public void Narrow_BodyChange_LeavesOutTheClassesThatDoNotCoverTheFile()
	{
		Save();
		_sample.Write("class LibType { int One() => 3; }", "Lib", "Code.cs");

		Narrowing narrowing = Narrow(_sample.File("Lib", "Code.cs"));

		Assert.Equal(["Unrelated"], narrowing.Excluded);
		Assert.Contains("leaves out 1 of 3", narrowing.Note, StringComparison.Ordinal);
	}

	[Fact]
	public void Narrow_NoMap_RunsEverythingWithoutANote()
	{
		Narrowing narrowing = Narrow(_sample.File("Lib", "Code.cs"));

		Assert.Empty(narrowing.Excluded);
		Assert.Null(narrowing.Note);
	}

	[Theory]
	[InlineData("Lib", "Code.cs", "class LibType { long One() => 1; }", "more than member bodies")]
	[InlineData("Lib", "Unused.cs", "class Unused { int Two() => 4; }", "not covered")]
	[InlineData("Lib", "New.cs", "class New { }", "not covered")]
	[InlineData("Tests", "Code.cs", "class TestsType { int Added() => 0; }", "of the test project")]
	public void Narrow_ChangeInDoubt_RunsEverything(string project, string file, string content, string why)
	{
		Save();
		_sample.Write(content, project, file);

		Narrowing narrowing = Narrow(_sample.File(project, file));

		Assert.Empty(narrowing.Excluded);
		Assert.Contains(why, narrowing.Note, StringComparison.Ordinal);
	}

	[Fact]
	public void Narrow_AnotherFileChangedSinceTheMap_IsStale()
	{
		Save();
		_sample.Write("class LibType { int One() => 3; }", "Lib", "Code.cs");
		_sample.Write("class Unused { int Two() => 4; }", "Lib", "Unused.cs");

		Narrowing narrowing = Narrow(_sample.File("Lib", "Code.cs"));

		Assert.Empty(narrowing.Excluded);
		Assert.Contains("stale, Lib/Unused.cs", narrowing.Note, StringComparison.Ordinal);
	}

	private ProjectMap Load() => ProjectMap.Load(_sample.Solution, _sample.Root, TestContext.Current.CancellationToken);

	private void Save()
	{
		ProjectMap map = Load();
		new CoverageMapStore(_sample.Root).Save(_sample.Project("Tests"), CONFIGURATION, new CoverageMap
		{
			Version = CoverageMap.CURRENT_VERSION,
			Inputs = CoverageInputs.Read(map, _sample.Root, _sample.Project("Tests"), []),
			Files = new Dictionary<string, string[]> { ["Lib/Code.cs"] = ["Related"] },
			Classes = ["Opaque", "Related", "Unrelated"],
			Opaque = ["Opaque"],
		});
	}

	private Narrowing Narrow(string changed)
		=> CoverageNarrower.Narrow(Load(), _sample.Root, _sample.Project("Tests"), CONFIGURATION, [changed], [], []);
}
