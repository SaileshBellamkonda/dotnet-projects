// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Tests for <see cref="BuildLogReader"/>.
/// </summary>
/// <remarks>
/// The <c>.txt</c> files in <c>TestData</c> are the output of <c>dotnet build</c> of .NET SDK 10.0.405 with English output,
/// for sample projects under a folder that was replaced by <c>/workspace/Sample</c>: a package that does not exist, an
/// import that does not exist, a compile error in two target frameworks, a target with <c>Warning</c> and <c>Error</c> tasks
/// without a code, and a project file that does not exist.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BuildLogReaderTests
{
	[Fact]
	public void Read_MissingPackage_ReturnsTheRestoreErrorOnce()
	{
		CheckResult result = ReadFile("missing-package.txt", 1);

		BuildDiagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal("NU1101", diagnostic.Id);
		Assert.Equal(BuildSeverity.Error, diagnostic.Severity);
		Assert.Equal("/workspace/Sample/Missing/Missing.csproj", diagnostic.File);
		Assert.Equal("/workspace/Sample/Missing/Missing.csproj", diagnostic.Project);
		Assert.Null(diagnostic.Line);
		Assert.StartsWith("Unable to find package Sample.Package.That.Does.Not.Exist.", diagnostic.Message, StringComparison.Ordinal);
		Assert.Equal(CheckOutcome.Findings, result.Outcome);
		Assert.Null(result.Detail);
	}

	[Fact]
	public void Read_BadImport_ReturnsTheLocation()
	{
		CheckResult result = ReadFile("bad-import.txt", 1);

		BuildDiagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal("MSB4019", diagnostic.Id);
		Assert.Equal("/workspace/Sample/Import/Import.csproj", diagnostic.File);
		Assert.Equal(3, diagnostic.Line);
		Assert.Equal(3, diagnostic.Column);
		Assert.Equal("/workspace/Sample/Import/Import.csproj", diagnostic.Project);
		Assert.EndsWith("the file exists on disk.", diagnostic.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Read_CompileError_ReturnsEachTargetFramework()
	{
		CheckResult result = ReadFile("compile-error.txt", 1);

		Assert.Equal(["CS0029", "CS0168", "CS8370"], result.Diagnostics.Select(d => d.Id));
		Assert.Equal(
			new BuildDiagnostic
			{
				Id = "CS0029",
				Severity = BuildSeverity.Error,
				Message = "Cannot implicitly convert type 'string' to 'int'",
				File = "/workspace/Sample/Compile/Sample.cs",
				Line = 8,
				Column = 16,
				Project = "/workspace/Sample/Compile/Compile.csproj",
				TargetFramework = "net10.0",
			},
			result.Diagnostics[0]);
		Assert.Equal("netstandard2.0", result.Diagnostics[2].TargetFramework);
		Assert.Equal(BuildSeverity.Warning, result.Diagnostics[1].Severity);
	}

	[Fact]
	public void Read_ErrorWithoutCode_IsKept()
	{
		CheckResult result = ReadFile("custom-error.txt", 1);

		Assert.Equal([BuildLogReader.NO_CODE, BuildLogReader.NO_CODE], result.Diagnostics.Select(d => d.Id));
		Assert.Equal(["No code here.", "The sample stops the build."], result.Diagnostics.Select(d => d.Message));
		Assert.Equal([BuildSeverity.Warning, BuildSeverity.Error], result.Diagnostics.Select(d => d.Severity));
	}

	[Fact]
	public void Read_MissingProject_NamesTheTool()
	{
		CheckResult result = ReadFile("missing-project.txt", 1);

		BuildDiagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal("MSB1009", diagnostic.Id);
		Assert.Equal("MSBUILD", diagnostic.Origin);
		Assert.Null(diagnostic.File);
		Assert.Null(diagnostic.Project);
		Assert.Equal("Project file does not exist.", diagnostic.Message);
	}

	[Theory]
	[InlineData("  1>/src/A.cs(4): error CS1002: ; expected", "/src/A.cs", 4, null, null)]
	[InlineData("/src/A.cs(4,7,4,9): error CS1002: ; expected", "/src/A.cs", 4, 7, null)]
	[InlineData("/src/A.cs(4,7-9): error CS1002: ; expected", "/src/A.cs", 4, 7, null)]
	[InlineData(@"C:\src (x86)\A.cs(4,7): error CS1002: ; expected [C:\src (x86)\A.csproj]", @"C:\src (x86)\A.cs", 4, 7, @"C:\src (x86)\A.csproj")]
	[InlineData("error NU1301: Unable to load the service index.", null, null, null, null)]
	[InlineData("CSC : error CS2001: Source file could not be found. [/src/A.csproj]", null, null, null, "/src/A.csproj")]
	[InlineData("/src/A.csproj : error NU1102: Version not found [/src/All.slnx]", "/src/A.csproj", null, null, "/src/A.csproj")]
	[InlineData("/src/sdk/Common.targets(9,5): error NETSDK1045: Too old. [/src/All.slnx]", "/src/sdk/Common.targets", 9, 5, null)]
	[InlineData("/src/A.cs(1,2): fatal error LNK1104: cannot open file", "/src/A.cs", 1, 2, null)]
	public void Read_LineShape_IsParsed(string line, string? file, int? number, int? column, string? project)
	{
		CheckResult result = BuildLogReader.Read([line], 1);

		BuildDiagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(BuildSeverity.Error, diagnostic.Severity);
		Assert.Equal(file, diagnostic.File);
		Assert.Equal(number, diagnostic.Line);
		Assert.Equal(column, diagnostic.Column);
		Assert.Equal(project, diagnostic.Project);
	}

	[Fact]
	public void Read_BracketsInTheMessage_AreNotAProject()
	{
		CheckResult result = BuildLogReader.Read(["/src/A.cs(1,2): error CS0029: Cannot convert 'int' to 'int[]' [x]"], 1);

		BuildDiagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal("Cannot convert 'int' to 'int[]' [x]", diagnostic.Message);
		Assert.Null(diagnostic.Project);
	}

	[Theory]
	[InlineData("    0 Warning(s)")]
	[InlineData("    2 Error(s)")]
	[InlineData("Build succeeded.")]
	[InlineData("error handling: done")]
	[InlineData("  Warning about errors: none")]
	public void Read_OtherLine_IsIgnored(string line)
	{
		CheckResult result = BuildLogReader.Read([line], 0);

		Assert.Empty(result.Diagnostics);
		Assert.Equal(CheckOutcome.Clean, result.Outcome);
	}

	[Fact]
	public void Read_FailedBuildWithoutError_IsUnknownWithTheLastLines()
	{
		string[] lines = [.. Enumerable.Range(1, 30).Select(i => "line " + i.ToString(CultureInfo.InvariantCulture)), ""];

		CheckResult result = BuildLogReader.Read(lines, 134);

		Assert.Equal(CheckOutcome.Unknown, result.Outcome);
		Assert.Contains("134", result.Detail, StringComparison.Ordinal);
		Assert.Contains("line 11\n", result.Detail, StringComparison.Ordinal);
		Assert.EndsWith("line 30", result.Detail, StringComparison.Ordinal);
		Assert.DoesNotContain("line 10\n", result.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public void Read_FailedBuildWithOnlyAWarning_HasAnUnknownStatus()
	{
		CheckResult result = BuildLogReader.Read(["/src/A.cs(1,2): warning CS0168: Unused."], 1);

		Assert.Equal(CheckOutcome.Unknown, result.Status);
		Assert.Equal(CheckOutcome.Findings, result.Outcome);
		Assert.NotNull(result.Detail);
	}

	[Fact]
	public void Read_SecretThatTheCutWouldSplit_IsRedactedInTheDetail()
	{
		// The cut falls between the password and the '@' that marks it.
		string line = new string('a', 470) + " https://user:Zx9-invented" + new string('q', 40) + "@feed.example";

		CheckResult result = BuildLogReader.Read([line], 1);

		Assert.DoesNotContain("Zx9-invented", result.Detail, StringComparison.Ordinal);
		Assert.Contains(SecretRedactor.MARK, result.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public void Read_LongLines_AreCutInTheDetail()
	{
		CheckResult result = BuildLogReader.Read([new string('x', 5000)], 1);

		Assert.True(result.Detail!.Length < 700);
	}

	private static CheckResult ReadFile(string name, int exitCode) =>
		BuildLogReader.Read(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Diagnostics", "TestData", name)), exitCode);
}
