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
	private readonly Dictionary<string, string> _base = new(PathResolver.Comparer);

	public CoverageNarrowerTests()
	{
		_sample.WriteProject("Tests", SampleSolution.Reference("App") + "<PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup>");
		_sample.Write("class LibType { int One() => 1; }", "Lib", "Code.cs");
		_sample.Write("class Unused { int Two() => 2; }", "Lib", "Unused.cs");
		foreach (string file in (string[])[_sample.File("Lib", "Code.cs"), _sample.File("Lib", "Unused.cs")])
		{
			_base[file] = DeclarationSurface.Hash(File.ReadAllText(file))!;
		}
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

	[Fact]
	public void Narrow_MapBuiltWithTheChangeInPlace_ComparesWithTheBase()
	{
		_sample.Write("class LibType { const int Limit = 2; int One() => 1; }", "Lib", "Code.cs");
		Save();
		_base[_sample.File("Lib", "Code.cs")] = DeclarationSurface.Hash("class LibType { const int Limit = 1; int One() => 1; }")!;

		Narrowing narrowing = Narrow(_sample.File("Lib", "Code.cs"));

		Assert.Empty(narrowing.Excluded);
		Assert.Contains("more than member bodies", narrowing.Note, StringComparison.Ordinal);
	}

	[Fact]
	public void Narrow_FileThatTheBaseDoesNotHave_RunsEverything()
	{
		Save();
		_base.Clear();

		Narrowing narrowing = Narrow(_sample.File("Lib", "Code.cs"));

		Assert.Empty(narrowing.Excluded);
		Assert.Contains("compared with the base", narrowing.Note, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("OutputItemType=\"Analyzer\" ReferenceOutputAssembly=\"false\"")]
	[InlineData("ReferenceOutputAssembly=\"false\"")]
	public void Narrow_ChangeOfAProjectThatRunsAtBuildTime_RunsEverything(string reference)
	{
		_sample.WriteProject("App", SampleSolution.Reference("Lib", reference));
		Save();
		_sample.Write("class LibType { int One() => 3; }", "Lib", "Code.cs");

		Narrowing narrowing = Narrow(_sample.File("Lib", "Code.cs"));

		Assert.Empty(narrowing.Excluded);
		Assert.Contains("runs at build time", narrowing.Note, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage] partial class Other { }")]
	[InlineData("[assembly: System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]")]
	[InlineData("global using Hidden = System.Diagnostics.DebuggerStepThroughAttribute;")]
	public void Narrow_MembersKeptOutByAnotherFile_RunsEverything(string other)
	{
		_sample.Write(other, "Lib", "Other.cs");
		Save();
		_sample.Write("class LibType { int One() => 3; }", "Lib", "Code.cs");

		Narrowing narrowing = Narrow(_sample.File("Lib", "Code.cs"));

		Assert.Empty(narrowing.Excluded);
		Assert.Contains("out of coverage", narrowing.Note, StringComparison.Ordinal);
	}

	private Narrowing Narrow(string changed)
		=> CoverageNarrower.Narrow(Load(), _sample.Root, _sample.Project("Tests"), CONFIGURATION, [changed], _base, [], []);
}
