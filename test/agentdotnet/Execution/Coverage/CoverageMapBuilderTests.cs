// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Build;
using GoldBull.AgentDotNet.Execution.Projects;
using GoldBull.AgentDotNet.Execution.Testing;

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Tests for <see cref="CoverageMapBuilder"/>, with a script in place of the test runs.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CoverageMapBuilderTests : IDisposable
{
	// Writes the prepared reports of the class it is filtered to, or of the full run.
	private const string SCRIPT = """
		data=$(dirname "$0")
		folder=
		class=full
		while [ $# -gt 0 ]; do
		case "$1" in
		--results-directory) folder="$2"; shift ;;
		--filter-class) class="$2"; shift ;;
		esac
		shift
		done
		mkdir -p "$folder"
		cp "$data/$class.trx" "$folder/run.trx"
		if [ -f "$data/$class.xml" ]; then cp "$data/$class.xml" "$folder/run.cobertura.xml"; fi
		""";

	private readonly SampleSolution _sample = new();
	private readonly FakeProgram _fake = new();

	public CoverageMapBuilderTests()
	{
		_sample.WriteProject(
			"Tests",
			SampleSolution.Reference("App")
				+ """<ItemGroup><PackageReference Include="xunit.v3" Version="3.0.0" /><PackageReference Include="Microsoft.Testing.Extensions.CodeCoverage" Version="18.0.0" /></ItemGroup>""");
		_sample.Write("class Child { void Run() => System.Diagnostics.Process.Start(\"x\"); }", "Lib", "Child.cs");
	}

	public void Dispose()
	{
		_sample.Dispose();
		_fake.Dispose();
	}

	[Fact]
	public async Task BuildAsync_RecordsTheFilesOfEachClassAndTheClassesThatAlwaysRun()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in for the test runs is a shell script.");
		Prepare("full", Definitions("A.Plain", "A.Skips", "A.Starts", "A.Nothing"), null);
		Prepare("A.Plain", SampleTrx.Create(SampleTrx.Passed("t")), "Code.cs");
		Prepare("A.Skips", SampleTrx.Create(SampleTrx.Passed("t"), SampleTrx.Skipped("s")), "Code.cs");
		Prepare("A.Starts", SampleTrx.Create(SampleTrx.Passed("t")), "Child.cs");
		Prepare("A.Nothing", SampleTrx.Create(SampleTrx.Passed("t")), null);
		CoverageMapBuilder builder = new(
			new ExecutionSettings { CommandPrefix = _fake.Write(SCRIPT, "exit /b 1") },
			ProjectMap.Load(_sample.Solution, _sample.Root, TestContext.Current.CancellationToken),
			_sample.Root);

		(bool stored, string note) = await builder.BuildAsync(_sample.Project("Tests"), _fake.File("results"), TestContext.Current.CancellationToken);

		Assert.True(stored, note);
		CoverageMap map = new CoverageMapStore(_sample.Root).Load(_sample.Project("Tests"), "Debug")!;
		Assert.Equal(["A.Plain", "A.Skips"], map.Files["Lib/Code.cs"].Order(StringComparer.Ordinal));
		Assert.Equal(["A.Nothing", "A.Skips", "A.Starts"], map.Opaque.Order(StringComparer.Ordinal));
	}

	private static string Definitions(params string[] classes)
		=> $"""<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><TestDefinitions>{string.Concat(classes.Select(static name => $"""<UnitTest id="{name}"><TestMethod className="{name}" name="t" /></UnitTest>"""))}</TestDefinitions></TestRun>""";

	private void Prepare(string name, string trx, string? covered)
	{
		File.WriteAllText(_fake.File(name + ".trx"), trx);
		if (covered is not null)
		{
			File.WriteAllText(
				_fake.File(name + ".xml"),
				$"""<coverage><class filename="{_sample.File("Lib", covered)}"><line hits="1" /></class></coverage>""");
		}
	}
}
