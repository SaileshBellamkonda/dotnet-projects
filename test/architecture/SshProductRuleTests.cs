// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces the dependency rules of the <c>ssh</c> product: its projects reference only foundation and each other, its
/// contract projects declare no package, no SSH library of somebody else is used in its source or its tests, and its
/// source takes no third-party cryptography package, the BouncyCastle project excepted.
/// </summary>
/// <remarks>
/// Each rule runs once against the repository and against invented trees that hold a violation and its allowed
/// counterpart, so a rule that stopped matching turns the suite red instead of passing on a tree with nothing to find.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public partial class SshProductRuleTests
{
	private const string PROBE_PATH = "src/ssh/Protocol/Probe.cs";

	/// <summary>Verifies that a project below <c>src/ssh/</c> belongs to the <c>ssh</c> product.</summary>
	[Fact]
	public void Classify_OfAProjectBelowTheSshFolder_ShouldReturnSsh()
	{
		// Act
		string? product = ProductClassifier.Classify("Ssh.Protocol", "src/ssh/Protocol/Ssh.Protocol.csproj");

		// Assert
		Assert.Equal("ssh", product);
	}

	/// <summary>Verifies that no project of the repository crosses the boundary of the <c>ssh</c> product.</summary>
	[Fact]
	public void SshReferences_ShouldStayInsideTheProductAndFoundation()
	{
		// Act
		List<string> violations = SshProductRules.FindReferenceViolations(ProjectReferenceGraph.Instance);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("References across the boundary of the ssh product", violations));
	}

	/// <summary>Verifies that the reference rule reports each crossing of the boundary, in both directions.</summary>
	[Fact]
	public void FindReferenceViolations_WithCrossingReferences_ShouldReportEach()
	{
		// Arrange
		ProjectReferenceGraph graph = Graph(
			Node("src/ssh/Protocol/Ssh.Protocol.csproj", "Workflow", "NetTiller.Protocol.Telnet", "Sample.Helper"),
			Node("src/workflow/Workflow/Workflow.csproj"),
			Node("src/nettiller/Protocol/Telnet/NetTiller.Protocol.Telnet.csproj", "Ssh.Protocol"),
			Node("src/foundation/Utils/Utils.csproj", "Ssh.Protocol"));

		// Act
		List<string> violations = SshProductRules.FindReferenceViolations(graph);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Protocol.Telnet (nettiller) references Ssh.Protocol of the ssh product",
				"Ssh.Protocol (ssh) references NetTiller.Protocol.Telnet, which is not an ssh or foundation project",
				"Ssh.Protocol (ssh) references Sample.Helper, which is not an ssh or foundation project",
				"Ssh.Protocol (ssh) references Workflow, which is not an ssh or foundation project",
				"Utils (foundation) references Ssh.Protocol of the ssh product",
			],
			violations);
	}

	/// <summary>Verifies that references inside the product, to foundation and from an application are accepted.</summary>
	[Fact]
	public void FindReferenceViolations_WithAllowedReferences_ShouldReportNothing()
	{
		// Arrange
		ProjectReferenceGraph graph = Graph(
			Node("src/ssh/Abstractions/Ssh.Abstractions.csproj", "Utils"),
			Node("src/ssh/Protocol/Ssh.Protocol.csproj", "Ssh.Abstractions", "Utils"),
			Node("src/apps/Cli/Ssh/Apps.Cli.Ssh.csproj", "Ssh.Protocol", "Workflow"),
			Node("src/workflow/Workflow/Workflow.csproj", "Utils"),
			Node("src/foundation/Utils/Utils.csproj"));

		// Act
		List<string> violations = SshProductRules.FindReferenceViolations(graph);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>Verifies that of NetTiller only the SSH transport may reference the SSH client.</summary>
	[Fact]
	public void FindReferenceViolations_WithNetTillerReferences_ShouldAcceptOnlyTheSshTransport()
	{
		// Arrange
		ProjectReferenceGraph graph = Graph(
			Node("src/nettiller/Protocol/Ssh/NetTiller.Protocol.Ssh.csproj", "Ssh.Client"),
			Node("src/nettiller/Protocol/Ssh/Workflow/Steps/NetTiller.Protocol.Ssh.Workflow.Steps.csproj", "NetTiller.Protocol.Ssh", "Ssh.Client"),
			Node("src/nettiller/Core/NetTiller.Core.csproj", "Ssh.Client"),
			Node("src/ssh/Client/Ssh.Client.csproj", "Ssh.Protocol"),
			Node("src/ssh/Protocol/Ssh.Protocol.csproj"));

		// Act
		List<string> violations = SshProductRules.FindReferenceViolations(graph);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Core (nettiller) references Ssh.Client of the ssh product",
				"NetTiller.Protocol.Ssh.Workflow.Steps (nettiller) references Ssh.Client of the ssh product",
			],
			violations);
	}

	/// <summary>Verifies that the SSH client is the only project of the product that the SSH transport of NetTiller may reference.</summary>
	/// <param name="projectPath">The referenced project file.</param>
	[Theory]
	[InlineData("src/ssh/Abstractions/Ssh.Abstractions.csproj")]
	[InlineData("src/ssh/Protocol/Ssh.Protocol.csproj")]
	[InlineData("src/ssh/Client/Abstractions/Ssh.Client.Abstractions.csproj")]
	[InlineData("src/ssh/Tunnels/Tcp/Ssh.Tunnels.Tcp.csproj")]
	[InlineData("src/ssh/Algorithms/Legacy/Ssh.Algorithms.Legacy.csproj")]
	[InlineData("src/ssh/Algorithms/BouncyCastle/Ssh.Algorithms.BouncyCastle.csproj")]
	public void FindReferenceViolations_WithTheSshTransportReferencingAnotherSshProject_ShouldReportIt(string projectPath)
	{
		// Arrange
		ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);
		string name = Path.GetFileNameWithoutExtension(projectPath);
		ProjectReferenceGraph graph = Graph(
			Node("src/nettiller/Protocol/Ssh/NetTiller.Protocol.Ssh.csproj", "Ssh.Client", name),
			Node("src/ssh/Client/Ssh.Client.csproj"),
			Node(projectPath));

		// Act
		List<string> violations = SshProductRules.FindReferenceViolations(graph);

		// Assert
		Assert.Equal([$"NetTiller.Protocol.Ssh (nettiller) references {name} of the ssh product"], violations);
	}

	/// <summary>Verifies that a contract project of the product may reference only contracts and foundation.</summary>
	[Fact]
	public void FindReferenceViolations_WithAContractProjectReferencingCode_ShouldReportIt()
	{
		// Arrange
		ProjectReferenceGraph graph = Graph(
			Node("src/ssh/Abstractions/Ssh.Abstractions.csproj", "Utils"),
			Node("src/ssh/Client/Abstractions/Ssh.Client.Abstractions.csproj", "Ssh.Abstractions", "Ssh.Protocol", "Utils"),
			Node("src/ssh/Protocol/Ssh.Protocol.csproj", "Ssh.Abstractions"),
			Node("src/foundation/Utils/Utils.csproj"));

		// Act
		List<string> violations = SshProductRules.FindReferenceViolations(graph);

		// Assert
		Assert.Equal(["Ssh.Client.Abstractions (ssh) references Ssh.Protocol, but a contract project references only ssh contracts and foundation"], violations);
	}

	/// <summary>Verifies that no contract project of the <c>ssh</c> product declares a package.</summary>
	[Fact]
	public void SshAbstractions_ShouldDeclareNoPackageReference()
	{
		// Act
		List<string> violations = SshProductRules.FindAbstractionsPackages(ProjectReferenceGraph.Instance.RepositoryRoot);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Ssh contract projects declaring a PackageReference", violations));
	}

	/// <summary>
	/// Verifies that a package of a contract project is found in the project file, in its own build folder and in a shared
	/// file below <c>src/ssh/</c>, and that packages of implementation projects and of the repository root are left alone.
	/// </summary>
	[Fact]
	public void FindAbstractionsPackages_WithPackagesInEachPlace_ShouldReportOnlyThoseOfContractProjects()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("ssh-contracts-");

		try
		{
			Write(root, "Directory.Build.props", Packages("Some.Analyzers"));
			Write(root, "src/ssh/Directory.Build.props", Packages("From.Shared"));
			Write(root, "src/ssh/Abstractions/Ssh.Abstractions.csproj", Packages("From.Project"));
			Write(root, "src/ssh/Abstractions/build/Project.props", Packages("From.Build"));
			Write(root, "src/ssh/Protocol/Ssh.Protocol.csproj", Packages("Microsoft.Extensions.Options"));

			// Act
			List<string> violations = SshProductRules.FindAbstractionsPackages(root.FullName);

			// Assert
			Assert.Equal(
				[
					"src/ssh/Abstractions/Ssh.Abstractions.csproj -> From.Build",
					"src/ssh/Abstractions/Ssh.Abstractions.csproj -> From.Project",
					"src/ssh/Abstractions/Ssh.Abstractions.csproj -> From.Shared",
				],
				violations);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	private static ProjectNode Node(string relativePath, params IReadOnlyList<string> references)
	{
		string name = Path.GetFileNameWithoutExtension(relativePath);

		return new ProjectNode(
			name,
			relativePath,
			relativePath.StartsWith("src/apps/", StringComparison.Ordinal) ? ProjectTier.App : ProjectTier.Library,
			ProductClassifier.Classify(name, relativePath),
			[.. references.Select(static reference => new ProjectEdge(reference, $"/synthetic/{reference}.csproj"))]);
	}

	private static ProjectReferenceGraph Graph(params IReadOnlyList<ProjectNode> nodes) => ProjectReferenceGraph.Create("/synthetic", nodes);

	private static string Packages(params IReadOnlyList<string> packages) => Items("PackageReference", packages);

	private static string References(params IReadOnlyList<string> projects) => Items("ProjectReference", projects);

	private static string Items(string element, IReadOnlyList<string> includes) =>
		new XElement("Project", new XElement("ItemGroup", includes.Select(include => new XElement(element, new XAttribute("Include", include))))).ToString();

	private static void Write(DirectoryInfo root, string relativePath, string content)
	{
		string file = Path.Combine(root.FullName, relativePath);
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		File.WriteAllText(file, content);
	}
}
