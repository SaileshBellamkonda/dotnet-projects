// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces that the <c>ssh</c> product holds no mutable static state and opens its internals to no other production
/// project, and proves against invented files that each is reported.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class SshSourceRuleTests
{
	private const string PROBE_PATH = "src/ssh/Protocol/Probe.cs";

	private const string PROJECT_PATH = "src/ssh/Protocol/Ssh.Protocol.csproj";

	/// <summary>Verifies that no tracked C# file of the <c>ssh</c> product declares mutable static state.</summary>
	[Fact]
	public void SshSources_ShouldHoldNoMutableStaticState()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations =
		[
			.. SshRepositoryFiles.Sources(repositoryRoot, SshRepositoryFiles.SOURCE_FOLDER)
				.SelectMany(SshSourceRules.FindMutableStaticState)
				.Select(static violation => violation.ToString()),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Mutable static state in the ssh product", violations));
	}

	/// <summary>Verifies that no project of the <c>ssh</c> product opens its internals to a production project.</summary>
	[Fact]
	public void SshProjects_ShouldOpenInternalsOnlyToTests()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations =
		[
			.. SshRepositoryFiles.Sources(repositoryRoot, SshRepositoryFiles.SOURCE_FOLDER)
				.SelectMany(SshSourceRules.FindInternalsGrants)
				.Concat(SshRepositoryFiles.Texts(repositoryRoot, SshRepositoryFiles.SOURCE_FOLDER)
					.Where(static file => SshRepositoryFiles.IsBuildFile(file.Path))
					.SelectMany(static file => SshSourceRules.FindInternalsGrantsInBuildFile(file.Path, file.Text)))
				.Select(static violation => violation.ToString()),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Internals of the ssh product opened to production projects", violations));
	}

	/// <summary>Verifies that each kind of mutable static state is reported.</summary>
	/// <param name="member">The member declaration.</param>
	[Theory]
	[InlineData("private static int _count;")]
	[InlineData("public static int Count;")]
	[InlineData("public static int Count { get; set; }")]
	[InlineData("public static event System.EventHandler? Changed;")]
	[InlineData("private static readonly List<int> _items = [];")]
	[InlineData("private static readonly System.Collections.Generic.Dictionary<string, int>? _byName = new();")]
	[InlineData("private static readonly ConcurrentDictionary<string, int> _cache = new();")]
	[InlineData("private static readonly byte[] _magic = [1];")]
	[InlineData("public static IList<int> Items { get; } = [];")]
	public void FindMutableStaticState_WithMutableState_ShouldReportIt(string member)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(PROBE_PATH, $"class Probe {{ {member} }}");

		// Act
		IReadOnlyList<SourceViolation> violations = SshSourceRules.FindMutableStaticState(file);

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies that constants, immutable statics and instance state pass.</summary>
	/// <param name="member">The member declaration.</param>
	[Theory]
	[InlineData("private const int MAX = 1;")]
	[InlineData("private static readonly string _name = \"x\";")]
	[InlineData("private static readonly FrozenSet<string> _names = FrozenSet<string>.Empty;")]
	[InlineData("private static readonly ImmutableArray<byte> _magic = [1];")]
	[InlineData("private static ReadOnlySpan<byte> Magic => [1];")]
	[InlineData("public static Probe Instance { get; } = new();")]
	[InlineData("public static int Sum(int[] values) => 0;")]
	[InlineData("private readonly List<int> _items = [];")]
	[InlineData("private int _count;")]
	public void FindMutableStaticState_WithoutMutableState_ShouldReportNothing(string member)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(PROBE_PATH, $"class Probe {{ {member} }}");

		// Act
		IReadOnlyList<SourceViolation> violations = SshSourceRules.FindMutableStaticState(file);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>Verifies which grants in code are accepted.</summary>
	/// <param name="assembly">The assembly that receives the grant.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("GoldBull.Ssh.Client", 1)]
	[InlineData("GoldBull.Ssh.Client, PublicKey=0024", 1)]
	[InlineData("GoldBull.Ssh.Protocol.Tests", 0)]
	[InlineData("GoldBull.Ssh.Protocol.Benchmarks", 0)]
	[InlineData("GoldBull.Ssh.TestKit, PublicKey=0024", 0)]
	public void FindInternalsGrants_ShouldAcceptOnlyTestAssemblies(string assembly, int expected)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(PROBE_PATH, $"[assembly: InternalsVisibleTo(\"{assembly}\")]");

		// Act
		IReadOnlyList<SourceViolation> violations = SshSourceRules.FindInternalsGrants(file);

		// Assert
		Assert.Equal(expected, violations.Count);
	}

	/// <summary>Verifies which grants of a project file are accepted, in both of the forms MSBuild offers.</summary>
	/// <param name="item">The item.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("<InternalsVisibleTo Include=\"$(AssemblyNamePrefix)Ssh.Client$(AssemblyNameSuffix)\" />", 1)]
	[InlineData("<AssemblyAttribute Include=\"System.Runtime.CompilerServices.InternalsVisibleToAttribute\"><_Parameter1>GoldBull.Ssh.Client</_Parameter1></AssemblyAttribute>", 1)]
	[InlineData("<InternalsVisibleTo Include=\"$(AssemblyNamePrefix)Ssh.Protocol.Tests$(AssemblyNameSuffix)\" />", 0)]
	public void FindInternalsGrantsInBuildFile_ShouldAcceptOnlyTestAssemblies(string item, int expected)
	{
		// Act
		IReadOnlyList<SourceViolation> violations =
			SshSourceRules.FindInternalsGrantsInBuildFile(PROJECT_PATH, $"<Project><ItemGroup>{item}</ItemGroup></Project>");

		// Assert
		Assert.Equal(expected, violations.Count);
	}
}
