// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces that every experimental mark of the <c>ssh</c> product carries a registered id and a link to its guide page,
/// and proves against invented files that a wrong mark or registry is reported.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class SshExperimentalRuleTests
{
	private const string PROBE_PATH = "src/ssh/Sftp/Client/Probe.cs";

	private const string URL = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/sftp" + ".html";

	private const string TABLE = "# Ids\n\n| Id | Feature | Projects |\n|---|---|---|\n";

	private static readonly ImmutableHashSet<string> _registered = ["GBSSH001"];

	/// <summary>Verifies that the registry and every mark of the <c>ssh</c> product agree.</summary>
	[Fact]
	public void SshExperimentalMarks_ShouldUseRegisteredIds()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		string registry = File.ReadAllText(Path.Combine(repositoryRoot, SshExperimentalRules.REGISTRY_PATH));

		// Act
		(ImmutableHashSet<string> ids, IReadOnlyList<SourceViolation> violations) = SshExperimentalRules.ReadRegistry(SshExperimentalRules.REGISTRY_PATH, registry);
		List<string> findings =
		[
			.. violations
				.Concat(SshRepositoryFiles.Sources(repositoryRoot, SshRepositoryFiles.SOURCE_FOLDER).SelectMany(file => SshExperimentalRules.Find(file, ids)))
				.Concat(SshRepositoryFiles.Texts(repositoryRoot, SshRepositoryFiles.SOURCE_FOLDER)
					.Where(static file => SshRepositoryFiles.IsBuildFile(file.Path))
					.SelectMany(file => SshExperimentalRules.FindInBuildFile(file.Path, file.Text, ids)))
				.Select(static violation => violation.ToString()),
		];

		// Assert
		Assert.True(findings.Count == 0, ViolationMessage.Describe("Wrong experimental marks or registry rows of the ssh product", findings));
	}

	/// <summary>Verifies that the registry yields its ids.</summary>
	[Fact]
	public void ReadRegistry_WithValidRows_ShouldReturnTheIds()
	{
		// Act
		(ImmutableHashSet<string> ids, IReadOnlyList<SourceViolation> violations) =
			SshExperimentalRules.ReadRegistry("ids.md", TABLE + "| GBSSH001 | SFTP | Ssh.Sftp.Client |\n| `GBSSH002` | Strict key exchange | Ssh.Protocol |\n");

		// Assert
		Assert.Empty(violations);
		Assert.Equal(["GBSSH001", "GBSSH002"], ids.Order(StringComparer.Ordinal));
	}

	/// <summary>Verifies that a wrong row, a repeated id and a missing table are reported.</summary>
	/// <param name="text">The registry.</param>
	[Theory]
	[InlineData(TABLE + "| GBSSH001 | SFTP | x |\n| GBSSH001 | Signatures | y |\n")]
	[InlineData(TABLE + "| GBSSH1 | SFTP | x |\n")]
	[InlineData(TABLE + "| GBNP0001 | SFTP | x |\n")]
	[InlineData(TABLE + "| GBSSH001 |  | x |\n")]
	[InlineData("# Ids\n\nNo table.\n")]
	public void ReadRegistry_WithAFault_ShouldReportIt(string text)
	{
		// Act
		(_, IReadOnlyList<SourceViolation> violations) = SshExperimentalRules.ReadRegistry("ids.md", text);

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies that a mark with an unusable id or link is reported.</summary>
	/// <param name="attribute">The attribute list.</param>
	[Theory]
	[InlineData($"[assembly: Experimental(\"GBSSH002\", UrlFormat = \"{URL}\")]")]
	[InlineData($"[assembly: Experimental(\"GBNP0001\", UrlFormat = \"{URL}\")]")]
	[InlineData($"[assembly: Experimental(Ids.Sftp, UrlFormat = \"{URL}\")]")]
	[InlineData("[assembly: Experimental(\"GBSSH001\")]")]
	[InlineData("[assembly: Experimental(\"GBSSH001\", UrlFormat = \"https://example.org/sftp\")]")]
	[InlineData("[System.Diagnostics.CodeAnalysis.ExperimentalAttribute(\"GBSSH001\")] public sealed class Probe;")]
	public void Find_WithAWrongMark_ShouldReportIt(string attribute)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshExperimentalRules.Find(CSharpSourceFile.Parse(PROBE_PATH, attribute), _registered);

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies that registered marks with a guide link, and other attributes, pass.</summary>
	/// <param name="code">The code.</param>
	[Theory]
	[InlineData($"[assembly: Experimental(\"GBSSH001\", UrlFormat = \"{URL}\")]")]
	[InlineData($"public sealed class Probe {{ [Experimental(\"GBSSH001\", Message = \"Draft.\", UrlFormat = \"{URL}\")] public void Run() {{ }} }}")]
	[InlineData("[Obsolete(\"No.\")] public sealed class Probe;")]
	public void Find_WithARightMark_ShouldReportNothing(string code)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshExperimentalRules.Find(CSharpSourceFile.Parse(PROBE_PATH, code), _registered);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>Verifies that a mark given to the whole assembly by a project file is judged like one in code.</summary>
	/// <param name="id">The id of the mark.</param>
	/// <param name="link">The link of the mark.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("GBSSH001", URL, 0)]
	[InlineData("GBSSH002", URL, 1)]
	[InlineData("GBSSH001", "", 1)]
	public void FindInBuildFile_WithAnAssemblyAttribute_ShouldJudgeIt(string id, string link, int expected)
	{
		// Arrange
		string project = $"""
			<Project>
				<ItemGroup>
					<AssemblyAttribute Include="System.Diagnostics.CodeAnalysis.ExperimentalAttribute">
						<_Parameter1>{id}</_Parameter1>
						<UrlFormat>{link}</UrlFormat>
					</AssemblyAttribute>
				</ItemGroup>
			</Project>
			""";

		// Act
		IReadOnlyList<SourceViolation> violations = SshExperimentalRules.FindInBuildFile("src/ssh/Sftp/Client/Ssh.Sftp.Client.csproj", project, _registered);

		// Assert
		Assert.Equal(expected, violations.Count);
	}
}
