// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Tests for <see cref="CoverageReportReader"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CoverageReportReaderTests : IDisposable
{
	private readonly string _folder = Directory.CreateTempSubdirectory("agentdotnet-cov-").FullName;

	public void Dispose() => Directory.Delete(_folder, true);

	[Fact]
	public void ReadCoveredFiles_OnlyFilesWithAHitLine()
	{
		string hit = Path.Join(_folder, "Hit.cs");
		string path = Path.Join(_folder, "report.xml");
		File.WriteAllText(path, $"""
			<coverage><packages><package><classes>
			<class filename="{hit}"><lines><line number="1" hits="2" /></lines></class>
			<class filename="{Path.Join(_folder, "Miss.cs")}"><lines><line number="1" hits="0" /></lines></class>
			</classes></package></packages></coverage>
			""");

		Assert.Equal([hit], CoverageReportReader.ReadCoveredFiles(path));
	}

	[Fact]
	public void ReadTestClasses_EachClassOnce()
	{
		string path = Path.Join(_folder, "report.trx");
		File.WriteAllText(path, """
			<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><TestDefinitions>
			<UnitTest id="1"><TestMethod className="A.B" name="One" /></UnitTest>
			<UnitTest id="2"><TestMethod className="A.B" name="Two" /></UnitTest>
			</TestDefinitions></TestRun>
			""");

		Assert.Equal(["A.B"], CoverageReportReader.ReadTestClasses(path));
	}
}
