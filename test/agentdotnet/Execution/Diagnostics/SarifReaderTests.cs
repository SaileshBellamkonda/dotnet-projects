// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Tests for <see cref="SarifReader"/>.
/// </summary>
/// <remarks>
/// The files in <c>TestData</c> were written by the C# compiler 5.9 of .NET SDK 10.0.405 with analyzers off, and only their
/// folder was replaced by <c>/workspace/Sample</c>. <c>findings.sarif</c> comes from a file with a <c>#warning</c>, an unused
/// local, a second one inside <c>#pragma warning disable CS0168</c> and a method that returns a string as an
/// <see cref="int"/>. <c>clean.sarif</c> comes from an empty class, and <c>version1.sarif</c> from the same class built
/// without <c>version=2.1</c>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SarifReaderTests : IDisposable
{
	private const string PROJECT = "src/Sample/Sample.csproj";

	private readonly string _folder = Directory.CreateTempSubdirectory("agentdotnet-").FullName;

	/// <inheritdoc/>
	public void Dispose() => Directory.Delete(_folder, recursive: true);

	[Fact]
	public async Task ReadAsync_CompilerFindings_ReturnsThemWithoutTheSuppressedOne()
	{
		ProjectDiagnostics result = await SarifReader.ReadAsync(TestData("findings.sarif"), PROJECT, "net10.0", TestContext.Current.CancellationToken);

		Assert.Equal(CheckOutcome.Clean, result.Status);
		Assert.Equal(CheckOutcome.Findings, result.Outcome);
		Assert.Equal(PROJECT, result.Project);
		Assert.Equal("net10.0", result.TargetFramework);
		Assert.Equal(["CS1030", "CS0168", "CS0029"], result.Diagnostics.Select(d => d.Id));
		Assert.Equal(
			new BuildDiagnostic
			{
				Id = "CS0029",
				Severity = BuildSeverity.Error,
				Message = "Cannot implicitly convert type 'string' to 'int'",
				File = new Uri("file:///workspace/Sample/Sample.cs").LocalPath,
				Line = 20,
				Column = 16,
				Project = PROJECT,
				TargetFramework = "net10.0",
				HelpLink = new Uri("https://msdn.microsoft.com/query/roslyn.query?appId=roslyn&k=k(CS0029)"),
			},
			result.Diagnostics[2]);
	}

	[Fact]
	public async Task ReadAsync_NoResults_IsClean()
	{
		ProjectDiagnostics result = await SarifReader.ReadAsync(TestData("clean.sarif"), PROJECT, targetFramework: null, TestContext.Current.CancellationToken);

		Assert.Equal(CheckOutcome.Clean, result.Outcome);
		Assert.Empty(result.Diagnostics);
	}

	[Fact]
	public async Task ReadAsync_Version1File_IsUnknown()
	{
		ProjectDiagnostics result = await SarifReader.ReadAsync(TestData("version1.sarif"), PROJECT, targetFramework: null, TestContext.Current.CancellationToken);

		Assert.Equal(CheckOutcome.Unknown, result.Outcome);
	}

	[Fact]
	public async Task ReadAsync_MissingFile_IsUnknown()
	{
		ProjectDiagnostics result = await SarifReader.ReadAsync(Path.Combine(_folder, "none.sarif"), PROJECT, targetFramework: null, TestContext.Current.CancellationToken);

		Assert.Equal(CheckOutcome.Unknown, result.Outcome);
	}

	[Theory]
	[InlineData("")]
	[InlineData("""{"version":"2.1.0","runs":[{"results":[""")]
	[InlineData("[]")]
	[InlineData("""{"runs":[{"results":[]}]}""")]
	[InlineData("""{"version":2.1,"runs":[{"results":[]}]}""")]
	[InlineData("""{"version":"2.1.0"}""")]
	[InlineData("""{"version":"2.1.0","runs":{}}""")]
	[InlineData("""{"version":"2.1.0","runs":[]}""")]
	[InlineData("""{"version":"2.1.0","runs":[{}]}""")]
	[InlineData("""{"version":"2.1.0","runs":[{"results":null}]}""")]
	[InlineData("""{"version":"2.1.0","runs":[{"results":[1]}]}""")]
	[InlineData("""{"version":"2.1.0","runs":[{"results":[{"message":{"text":"m"}}]}]}""")]
	[InlineData("""{"version":"2.1.0","runs":[{"results":[{"ruleId":"X1"}]}]}""")]
	[InlineData("""{"version":"2.1.0","runs":[{"results":[{"ruleId":"X1","message":{"text":"m"},"locations":[{"physicalLocation":{"region":{"startLine":"7"}}}]}]}]}""")]
	public async Task ReadAsync_BrokenFile_IsUnknownWithoutDiagnostics(string content)
	{
		ProjectDiagnostics result = await ReadContentAsync(content);

		Assert.Equal(CheckOutcome.Unknown, result.Outcome);
		Assert.Empty(result.Diagnostics);
	}

	[Theory]
	[InlineData("", BuildSeverity.Warning)]
	[InlineData("\"level\":\"error\",", BuildSeverity.Error)]
	[InlineData("\"level\":\"warning\",", BuildSeverity.Warning)]
	[InlineData("\"level\":\"note\",", BuildSeverity.Info)]
	[InlineData("\"level\":\"none\",", BuildSeverity.Info)]
	public async Task ReadAsync_Level_GivesTheSeverity(string level, BuildSeverity expected)
	{
		ProjectDiagnostics result = await ReadContentAsync(Log("""{"ruleId":"X1",""" + level + "\"message\":{\"text\":\"m\"}}"));

		BuildDiagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(expected, diagnostic.Severity);
		Assert.Null(diagnostic.File);
		Assert.Null(diagnostic.Line);
		Assert.Null(diagnostic.HelpLink);
	}

	[Theory]
	[InlineData("[]", 1)]
	[InlineData("""[{"kind":"inSource"}]""", 0)]
	[InlineData("""[{"kind":"external","status":"accepted"}]""", 0)]
	[InlineData("""[{"kind":"external","status":"rejected"}]""", 1)]
	[InlineData("""[{"kind":"external","status":"underReview"}]""", 1)]
	public async Task ReadAsync_Suppressions_SkipOnlyAcceptedOnes(string suppressions, int expected)
	{
		ProjectDiagnostics result = await ReadContentAsync(Log("""{"ruleId":"X1","message":{"text":"m"},"suppressions":""" + suppressions + "}"));

		Assert.Equal(expected, result.Diagnostics.Count);
	}

	[Theory]
	[InlineData("src/a%20b.cs", "src/a b.cs")]
	[InlineData("a.cs", "a.cs")]
	public async Task ReadAsync_RelativeUri_IsUnescaped(string relative, string expected)
	{
		ProjectDiagnostics result = await ReadContentAsync(Log(
			"{\"ruleId\":\"X1\",\"message\":{\"text\":\"m\"},\"locations\":[{\"physicalLocation\":{\"artifactLocation\":{\"uri\":\"" + relative + "\"}}}]}"));

		Assert.Equal(expected, Assert.Single(result.Diagnostics).File);
	}

	private static string Log(string result) => """{"version":"2.1.0","runs":[{"results":[""" + result + "]}]}";

	private static string TestData(string name) => Path.Combine(AppContext.BaseDirectory, "Diagnostics", "TestData", name);

	private async Task<ProjectDiagnostics> ReadContentAsync(string content)
	{
		string path = Path.Combine(_folder, "log.sarif");
		await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken).ConfigureAwait(false);
		return await SarifReader.ReadAsync(path, PROJECT, targetFramework: null, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}
}
