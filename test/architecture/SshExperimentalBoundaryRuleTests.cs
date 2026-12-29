// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Architecture.SshExperimentalBoundaryRules;

namespace GoldBull.Architecture;

/// <summary>
/// Enforces that no stable code of the <c>ssh</c> product depends on, exposes or enables a draft feature unmarked, and
/// proves each check against a planted violation.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class SshExperimentalBoundaryRuleTests
{
	private const string URL = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/sftp" + ".html";

	private const string STABLE_PATH = "src/ssh/Client/Ssh.Client.csproj";

	private const string DRAFT_PATH = "src/ssh/Certificates/Ssh.Certificates.csproj";

	private const string MARKED_PROJECT = $"""
		<Project>
			<ItemGroup>
				<AssemblyAttribute Include="System.Diagnostics.CodeAnalysis.ExperimentalAttribute">
					<_Parameter1>GBSSH005</_Parameter1>
					<UrlFormat>{URL}</UrlFormat>
				</AssemblyAttribute>
			</ItemGroup>
		</Project>
		""";

	private const string TABLE = "| Id | Feature | Projects |\n|---|---|---|\n";

	/// <summary>Verifies that no stable project of the repository references an experimental one.</summary>
	[Fact]
	public void SshProjects_ShouldNotReferenceExperimentalOnesFromStableOnes()
	{
		Repository repository = Repository.Read();

		AssertNone(FindStableReferences(repository.Projects, repository.Marks));
	}

	/// <summary>Verifies that the registry and the marked projects of the repository agree.</summary>
	[Fact]
	public void SshExperimentalRegistry_ShouldMatchTheMarks()
	{
		Repository repository = Repository.Read();
		string registry = File.ReadAllText(Path.Combine(repository.Root, SshExperimentalRules.REGISTRY_PATH));

		AssertNone(FindRegistryDrift(SshExperimentalRules.REGISTRY_PATH, registry, repository.Marks));
	}

	/// <summary>Verifies that each id of the repository links to one existing guide page.</summary>
	[Fact]
	public void SshExperimentalMarks_ShouldLinkToOneGuidePageEach()
	{
		Repository repository = Repository.Read();
		ImmutableHashSet<string> pages = [.. Directory.EnumerateFiles(Path.Combine(repository.Root, "docs/guide/ssh"), "*.md").Select(static page => Path.GetFileName(page))];

		AssertNone(FindLinkFaults(repository.Marks, pages));
	}

	/// <summary>Verifies that no stable public member of the repository exposes a draft type unmarked.</summary>
	[Fact]
	public void SshStableSurface_ShouldMarkEveryExperimentalType()
	{
		Repository repository = Repository.Read();
		ImmutableHashSet<string> experimental = Experimental(repository.Marks);

		AssertNone(FindUnmarkedSurface([.. repository.Sources.Where(source => Owner(repository.Projects, source.RelativePath) is { } owner && !experimental.Contains(owner))]));
	}

	/// <summary>Verifies that no source or build file of the repository suppresses warnings wholesale or enables a draft.</summary>
	[Fact]
	public void Source_ShouldNotSuppressWarningsWholesale()
	{
		Repository repository = Repository.Read();
		ImmutableHashSet<string> experimental = Experimental(repository.Marks);

		AssertNone(
		[
			.. SshRepositoryFiles.Texts(repository.Root, "src", "build", "Directory.Build.props", "Directory.Build.targets")
				.Where(static file => file.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || SshRepositoryFiles.IsBuildFile(file.Path))
				.SelectMany(file =>
				{
					string? owner = Owner(repository.Projects, file.Path);
					bool stable = file.Path.StartsWith("src/ssh/", StringComparison.Ordinal) && owner is not null && !experimental.Contains(owner);
					return FindSuppressions(file.Path, file.Text, owner, stable);
				}),
		]);
	}

	/// <summary>Verifies that a stable project referencing an experimental one is reported.</summary>
	/// <param name="referrer">The path of the referring project.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData(STABLE_PATH, 1)]
	[InlineData("src/apps/Probe/Apps.Probe.csproj", 0)]
	public void FindStableReferences_WithAReference_ShouldJudgeTheReferrer(string referrer, int expected)
	{
		Project[] projects =
		[
			new(referrer, "<Project><ItemGroup><ProjectReference Include=\"..\\Certificates\\Ssh.Certificates.csproj\" /></ItemGroup></Project>"),
			new(DRAFT_PATH, MARKED_PROJECT),
		];

		Assert.Equal(expected, FindStableReferences(projects, ReadMarks(projects, [])).Count);
	}

	/// <summary>Verifies that a listed project that lost its mark, and a mark that is not listed, are reported.</summary>
	/// <param name="row">The row of the registry.</param>
	/// <param name="project">The XML of the project.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("| GBSSH005 | Certificates | `Ssh.Certificates` |\n", MARKED_PROJECT, 0)]
	[InlineData("| GBSSH005 | Certificates | `Ssh.Certificates` |\n", "<Project />", 1)]
	[InlineData("| GBSSH005 | Certificates | `Ssh.Signatures` |\n", MARKED_PROJECT, 2)]
	public void FindRegistryDrift_WithADifference_ShouldReportIt(string row, string project, int expected)
	{
		Project[] projects = [new(DRAFT_PATH, project)];

		Assert.Equal(expected, FindRegistryDrift("ids.md", TABLE + row, ReadMarks(projects, [])).Count);
	}

	/// <summary>Verifies that a stable project of a row needs a marked member, and is satisfied by one.</summary>
	/// <param name="code">The code.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData($"[Experimental(\"GBSSH010\", UrlFormat = \"{URL}\")] public sealed class Probe;", 0)]
	[InlineData("public sealed class Probe;", 1)]
	public void FindRegistryDrift_WithAMixedProject_ShouldNeedAMarkedMember(string code, int expected)
	{
		Project[] projects = [new("src/ssh/Protocol/Ssh.Protocol.csproj", "<Project />")];
		IReadOnlyList<Mark> marks = ReadMarks(projects, [CSharpSourceFile.Parse("src/ssh/Protocol/Probe.cs", code)]);

		Assert.Equal(expected, FindRegistryDrift("ids.md", TABLE + "| GBSSH010 | Draft | `Ssh.Protocol` |\n", marks).Count);
	}

	/// <summary>Verifies that a second feature of a marked assembly needs marked members only.</summary>
	[Fact]
	public void FindRegistryDrift_WithASecondFeatureOfAMarkedAssembly_ShouldAcceptAMarkedMember()
	{
		Project[] projects = [new(DRAFT_PATH, MARKED_PROJECT)];
		IReadOnlyList<Mark> marks = ReadMarks(projects, [CSharpSourceFile.Parse("src/ssh/Certificates/Probe.cs", $"[Experimental(\"GBSSH012\", UrlFormat = \"{URL}\")] public sealed class Probe;")]);
		const string rows = "| GBSSH005 | Certificates | `Ssh.Certificates` |\n| GBSSH012 | Profile | `Ssh.Certificates` |\n";

		Assert.Empty(FindRegistryDrift("ids.md", TABLE + rows, marks));
	}

	/// <summary>Verifies that a missing page and two pages for one id are reported.</summary>
	/// <param name="first">The page of the first mark.</param>
	/// <param name="second">The page of the second mark.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("sftp", "sftp", 0)]
	[InlineData("gone", "gone", 2)]
	[InlineData("sftp", "audit", 1)]
	public void FindLinkFaults_WithAWrongLink_ShouldReportIt(string first, string second, int expected)
	{
		const string root = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/";
		Mark[] marks =
		[
			new("Ssh.A", "a.cs", "GBSSH001", $"{root}{first}.html", false),
			new("Ssh.B", "b.cs", "GBSSH001", $"{root}{second}.html", false),
		];

		Assert.Equal(expected, FindLinkFaults(marks, ["sftp.md", "audit.md"]).Count);
	}

	/// <summary>Verifies that a public member exposing a draft type is reported unless it or its type is marked.</summary>
	/// <param name="member">A type that uses the draft interface.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("public class Probe { public IDraft? Draft { get; set; } }", 1)]
	[InlineData("public class Probe { public void Use(List<IDraft> drafts) { } }", 1)]
	[InlineData("public class Probe { protected Probe(IDraft draft) { } }", 1)]
	[InlineData("public class Probe : IDraft;", 1)]
	[InlineData("public interface IProbe { IDraft Create(); }", 1)]
	[InlineData("public class Probe { [Experimental(\"GBSSH001\")] public IDraft? Draft { get; set; } }", 0)]
	[InlineData("[Experimental(\"GBSSH001\")] public class Probe { public IDraft? Draft { get; set; } }", 0)]
	[InlineData("public class Probe { internal IDraft? Draft { get; set; } private protected IDraft? Other; }", 0)]
	[InlineData("internal class Probe { public IDraft? Draft { get; set; } }", 0)]
	public void FindUnmarkedSurface_WithADraftType_ShouldJudgeTheMember(string member, int expected)
	{
		CSharpSourceFile draft = CSharpSourceFile.Parse("src/ssh/Protocol/IDraft.cs", "[Experimental(\"GBSSH001\")] public interface IDraft;");

		Assert.Equal(expected, FindUnmarkedSurface([draft, CSharpSourceFile.Parse("src/ssh/Protocol/Probe.cs", member)]).Count);
	}

	/// <summary>Verifies that wholesale, uncommented, shared and unlisted suppressions are reported.</summary>
	/// <param name="path">The path of the file.</param>
	/// <param name="text">The text.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("Probe.cs", "#pragma warning disable\n", 1)]
	[InlineData("Probe.cs", "#pragma warning disable // Everything.\n", 1)]
	[InlineData("Probe.cs", "#pragma warning disable GBSSH002\n", 1)]
	[InlineData("Probe.cs", "#pragma warning disable GBSSH003 // A default.\n", 1)]
	[InlineData("Probe.cs", "// The library applies it.\n\n#pragma warning disable GBSSH002\n", 0)]
	[InlineData("Probe.csproj", "<!-- Why. -->\n<NoWarn>$(NoWarn);GBSSH008</NoWarn>\n", 1)]
	[InlineData("Probe.csproj", "<NoWarn>$(NoWarn);GBSSH002</NoWarn>\n", 1)]
	[InlineData("Probe.csproj", "<TreatWarningsAsErrors>false</TreatWarningsAsErrors>\n", 1)]
	[InlineData("Probe.props", "<!-- Why. -->\n<NoWarn>$(NoWarn);GBSSH002</NoWarn>\n", 1)]
	public void FindSuppressions_WithAWrongSuppression_ShouldReportIt(string path, string text, int expected) =>
		Assert.Equal(expected, FindSuppressions(path, text, "Ssh.Protocol", stable: true).Count);

	private static void AssertNone(IReadOnlyList<SourceViolation> violations) =>
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Draft features outside their experimental boundary", [.. violations.Select(static violation => violation.ToString())]));

	private sealed record Repository(string Root, IReadOnlyList<Project> Projects, IReadOnlyList<CSharpSourceFile> Sources, IReadOnlyList<Mark> Marks)
	{
		public static Repository Read()
		{
			string root = ProjectReferenceGraph.Instance.RepositoryRoot;
			Project[] projects =
			[
				.. SshRepositoryFiles.ProjectFiles(root, "src")
					.Select(file => new Project(SshRepositoryFiles.Relative(root, file), File.ReadAllText(file))),
			];
			CSharpSourceFile[] sources = [.. SshRepositoryFiles.Sources(root, SshRepositoryFiles.SOURCE_FOLDER)];
			return new Repository(root, projects, sources, ReadMarks(projects, sources));
		}
	}
}
