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
public class SshProductRuleTests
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

	/// <summary>Verifies that no project of the <c>ssh</c> product or of its tests takes an SSH library package.</summary>
	[Fact]
	public void SshProjects_ShouldTakeNoSshLibraryPackage()
	{
		// Act
		List<string> violations = SshProductRules.FindSshLibraryPackages(ProjectReferenceGraph.Instance.RepositoryRoot);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Ssh projects taking an SSH library package", violations));
	}

	/// <summary>
	/// Verifies that an SSH library package is found whether a source or test project declares it, a shared file injects
	/// it, or a referenced project brings it.
	/// </summary>
	[Fact]
	public void FindSshLibraryPackages_WithLibrariesInEachPlace_ShouldReportEach()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("ssh-packages-");

		try
		{
			Write(root, "src/ssh/Client/Ssh.Client.csproj", Packages("SSH.NET"));
			Write(root, "src/ssh/Server/Directory.Build.props", Packages("Tmds.Ssh"));
			Write(root, "src/ssh/Server/Ssh.Server.csproj", Packages());
			Write(root, "src/ssh/Protocol/Ssh.Protocol.csproj", References(@"..\..\foundation\Helper\Helper.csproj"));
			Write(root, "src/foundation/Helper/Helper.csproj", Packages("Rebex.Sftp"));
			Write(root, "test/ssh/Server/Ssh.Server.Tests.csproj", Packages("FxSsh"));

			// Act
			List<string> violations = SshProductRules.FindSshLibraryPackages(root.FullName);

			// Assert
			Assert.Equal(
				[
					"src/ssh/Client/Ssh.Client.csproj takes SSH.NET through Ssh.Client",
					"src/ssh/Protocol/Ssh.Protocol.csproj takes Rebex.Sftp through Helper",
					"src/ssh/Server/Ssh.Server.csproj takes Tmds.Ssh through Ssh.Server",
					"test/ssh/Server/Ssh.Server.Tests.csproj takes FxSsh through Ssh.Server.Tests",
				],
				violations);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Verifies that ordinary packages of the <c>ssh</c> projects are accepted, and that an SSH library used by another
	/// product or by an application is not a finding.
	/// </summary>
	[Fact]
	public void FindSshLibraryPackages_WithOtherPackagesAndOtherProducts_ShouldReportNothing()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("ssh-packages-");

		try
		{
			Write(root, "src/ssh/Client/Ssh.Client.csproj", Packages("Microsoft.Extensions.Options"));
			Write(root, "test/ssh/Client/Ssh.Client.Tests.csproj", Packages("Testcontainers"));
			Write(root, "src/apps/Cli/Ssh/Apps.Cli.Ssh.csproj", Packages("SSH.NET"));
			Write(root, "src/nettiller/Protocol/Ssh/NetTiller.Protocol.Ssh.csproj", Packages("SSH.NET"));

			// Act
			List<string> violations = SshProductRules.FindSshLibraryPackages(root.FullName);

			// Assert
			Assert.Empty(violations);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>Verifies that no project below <c>src/ssh/</c> takes a third-party cryptography package.</summary>
	[Fact]
	public void SshProjects_ShouldTakeNoThirdPartyCryptographyPackage()
	{
		// Act
		List<string> violations = SshProductRules.FindCryptographyPackages(ProjectReferenceGraph.Instance.RepositoryRoot);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Ssh projects taking a third-party cryptography package", violations));
	}

	/// <summary>
	/// Verifies that a cryptography package is found whether a source project declares it, a shared file or its build
	/// folder injects it, or a referenced project brings it.
	/// </summary>
	[Fact]
	public void FindCryptographyPackages_WithLibrariesInEachPlace_ShouldReportEach()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("ssh-cryptography-");

		try
		{
			Write(root, "src/ssh/Client/Ssh.Client.csproj", Packages("BouncyCastle.Cryptography", "Portable.BouncyCastle", "NaCl.Core"));
			Write(root, "src/ssh/Server/Directory.Build.props", Packages("NSec.Cryptography"));
			Write(root, "src/ssh/Server/Ssh.Server.csproj", Packages("Konscious.Security.Cryptography.Argon2"));
			Write(root, "src/ssh/Server/build/Project.props", Packages("Sodium.Core"));
			Write(root, "src/ssh/Protocol/Ssh.Protocol.csproj", References(@"..\..\foundation\Helper\Helper.csproj"));
			Write(root, "src/foundation/Helper/Helper.csproj", Packages("libsodium", "BCrypt.Net-Next"));

			// Act
			List<string> violations = SshProductRules.FindCryptographyPackages(root.FullName);

			// Assert
			Assert.Equal(
				[
					"src/ssh/Client/Ssh.Client.csproj takes BouncyCastle.Cryptography through Ssh.Client",
					"src/ssh/Client/Ssh.Client.csproj takes NaCl.Core through Ssh.Client",
					"src/ssh/Client/Ssh.Client.csproj takes Portable.BouncyCastle through Ssh.Client",
					"src/ssh/Protocol/Ssh.Protocol.csproj takes BCrypt.Net-Next through Helper",
					"src/ssh/Protocol/Ssh.Protocol.csproj takes libsodium through Helper",
					"src/ssh/Server/Ssh.Server.csproj takes Konscious.Security.Cryptography.Argon2 through Ssh.Server",
					"src/ssh/Server/Ssh.Server.csproj takes NSec.Cryptography through Ssh.Server",
					"src/ssh/Server/Ssh.Server.csproj takes Sodium.Core through Ssh.Server",
				],
				violations);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Verifies that the packages of .NET itself are accepted, and that tests, samples, applications and other products may
	/// use a third-party cryptography package.
	/// </summary>
	[Fact]
	public void FindCryptographyPackages_WithDotNetPackagesAndOtherFolders_ShouldReportNothing()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("ssh-cryptography-");

		try
		{
			Write(
				root,
				"src/ssh/Protocol/Ssh.Protocol.csproj",
				Packages(
					"Microsoft.Bcl.Cryptography",
					"System.Security.Cryptography.ProtectedData",
					"Microsoft.Extensions.DependencyInjection.Abstractions",
					"Microsoft.Extensions.Options"));
			Write(root, "test/ssh/Protocol/Ssh.Protocol.Tests.csproj", Packages("BouncyCastle.Cryptography"));
			Write(root, "samples/Ssh/Sample/Sample.csproj", Packages("BouncyCastle.Cryptography"));
			Write(root, "src/apps/Cli/Ssh/Apps.Cli.Ssh.csproj", Packages("BouncyCastle.Cryptography"));
			Write(root, "src/nettiller/Core/NetTiller.Core.csproj", Packages("BouncyCastle.Cryptography"));

			// Act
			List<string> violations = SshProductRules.FindCryptographyPackages(root.FullName);

			// Assert
			Assert.Empty(violations);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Verifies that the BouncyCastle project and its tests may take <c>BouncyCastle.Cryptography</c>.
	/// </summary>
	[Fact]
	public void FindCryptographyPackages_WithBouncyCastleInItsProject_ShouldReportNothing()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("ssh-cryptography-");

		try
		{
			Write(root, "src/ssh/Algorithms/BouncyCastle/Ssh.Algorithms.BouncyCastle.csproj", Packages("BouncyCastle.Cryptography"));
			Write(root, "test/ssh/Algorithms/BouncyCastle/Ssh.Algorithms.BouncyCastle.Tests.csproj", References(@"..\..\..\..\src\ssh\Algorithms\BouncyCastle\Ssh.Algorithms.BouncyCastle.csproj"));

			// Act
			List<string> violations = SshProductRules.FindCryptographyPackages(root.FullName);

			// Assert
			Assert.Empty(violations);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Verifies that the exception is one package in one project: another cryptography package of that project, another
	/// project that declares or reaches <c>BouncyCastle.Cryptography</c>, and a package that reaches that project through
	/// a reference are still found.
	/// </summary>
	[Fact]
	public void FindCryptographyPackages_WithMoreThanTheException_ShouldReportEach()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("ssh-cryptography-");

		try
		{
			Write(
				root,
				"src/ssh/Algorithms/BouncyCastle/Ssh.Algorithms.BouncyCastle.csproj",
				new XElement(
					"Project",
					XElement.Parse(Packages("BouncyCastle.Cryptography", "NSec.Cryptography")).Elements(),
					XElement.Parse(References(@"..\..\..\foundation\Helper\Helper.csproj")).Elements()).ToString());
			Write(root, "src/foundation/Helper/Helper.csproj", Packages("BouncyCastle.Cryptography"));
			Write(root, "src/ssh/Algorithms/BouncyCastle/Ssh.Other.csproj", Packages("BouncyCastle.Cryptography"));
			Write(root, "src/ssh/Client/Ssh.Algorithms.BouncyCastle.csproj", Packages("BouncyCastle.Cryptography"));
			Write(root, "src/ssh/Server/Ssh.Server.csproj", References(@"..\Algorithms\BouncyCastle\Ssh.Algorithms.BouncyCastle.csproj"));

			// Act
			List<string> violations = SshProductRules.FindCryptographyPackages(root.FullName);

			// Assert
			Assert.Equal(
				[
					"src/ssh/Algorithms/BouncyCastle/Ssh.Algorithms.BouncyCastle.csproj takes BouncyCastle.Cryptography through Helper",
					"src/ssh/Algorithms/BouncyCastle/Ssh.Algorithms.BouncyCastle.csproj takes NSec.Cryptography through Ssh.Algorithms.BouncyCastle",
					"src/ssh/Algorithms/BouncyCastle/Ssh.Other.csproj takes BouncyCastle.Cryptography through Ssh.Other",
					"src/ssh/Client/Ssh.Algorithms.BouncyCastle.csproj takes BouncyCastle.Cryptography through Ssh.Algorithms.BouncyCastle",
					"src/ssh/Server/Ssh.Server.csproj takes BouncyCastle.Cryptography through Helper",
					"src/ssh/Server/Ssh.Server.csproj takes BouncyCastle.Cryptography through Ssh.Algorithms.BouncyCastle",
					"src/ssh/Server/Ssh.Server.csproj takes NSec.Cryptography through Ssh.Algorithms.BouncyCastle",
				],
				violations);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>Verifies that only the BouncyCastle project may use the namespace of BouncyCastle.</summary>
	/// <param name="path">The path of the file.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("src/ssh/Algorithms/BouncyCastle/Probe.cs", 0)]
	[InlineData("src/ssh/Algorithms/BouncyCastle/Ciphers/Probe.cs", 0)]
	[InlineData("src/ssh/Algorithms/BouncyCastleOther/Probe.cs", 1)]
	[InlineData("src/ssh/Algorithms/Legacy/Probe.cs", 1)]
	public void FindCryptographyNamespaces_ByFolder_ShouldAcceptOnlyTheBouncyCastleProject(string path, int expected)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshProductRules.FindCryptographyNamespaces(CSharpSourceFile.Parse(path, "using Org.BouncyCastle.Crypto;"));

		// Assert
		Assert.Equal(expected, violations.Count);
	}

	/// <summary>Verifies that no C# file of the <c>ssh</c> product or of its tests uses the namespace of an SSH library.</summary>
	[Fact]
	public void SshSources_ShouldUseNoSshLibraryNamespace()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<SourceViolation> violations =
		[
			.. SshRepositoryFiles.Sources(repositoryRoot, SshRepositoryFiles.SOURCE_FOLDER, SshRepositoryFiles.TEST_FOLDER)
				.SelectMany(SshProductRules.FindSshLibraryNamespaces),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Ssh sources using an SSH library", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>Verifies that a use of an SSH library namespace in code is reported.</summary>
	/// <param name="code">The code that names the library.</param>
	[Theory]
	[InlineData("using Renci.SshNet;")]
	[InlineData("using Client = Tmds.Ssh.SshClient;")]
	[InlineData("using FxSsh.Services;")]
	[InlineData("using Rebex.Net;")]
	[InlineData("class Probe { object Client = new global::Renci.SshNet.SshClient(); }")]
	[InlineData("using Microsoft.DevTunnels.Ssh;")]
	public void FindSshLibraryNamespaces_WithALibraryInCode_ShouldReportIt(string code)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshProductRules.FindSshLibraryNamespaces(CSharpSourceFile.Parse(PROBE_PATH, code));

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies that prose, strings and our own namespaces are not taken for a library.</summary>
	/// <param name="code">The harmless code.</param>
	[Theory]
	[InlineData("// Not built on Renci.SshNet.")]
	[InlineData("class Probe { string Name = \"FxSsh\"; }")]
	[InlineData("using GoldBull.Ssh.Protocol;")]
	[InlineData("using System.Security.Cryptography;")]
	public void FindSshLibraryNamespaces_WithoutALibraryInCode_ShouldReportNothing(string code)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshProductRules.FindSshLibraryNamespaces(CSharpSourceFile.Parse(PROBE_PATH, code));

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>Verifies that no C# file below <c>src/ssh/</c> uses the namespace of BouncyCastle.</summary>
	[Fact]
	public void SshSources_ShouldUseNoCryptographyLibraryNamespace()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations =
		[
			.. SshRepositoryFiles.Sources(repositoryRoot, SshRepositoryFiles.SOURCE_FOLDER)
				.SelectMany(SshProductRules.FindCryptographyNamespaces)
				.Select(static violation => violation.ToString()),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Ssh sources using a cryptography library", violations));
	}

	/// <summary>Verifies that a use of the BouncyCastle namespace in code is reported.</summary>
	/// <param name="code">The code that names the library.</param>
	[Theory]
	[InlineData("using Org.BouncyCastle.Crypto;")]
	[InlineData("using Engine = Org.BouncyCastle.Crypto.Engines.AesEngine;")]
	[InlineData("class Probe { object Random = new global::Org.BouncyCastle.Security.SecureRandom(); }")]
	public void FindCryptographyNamespaces_WithBouncyCastleInCode_ShouldReportIt(string code)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshProductRules.FindCryptographyNamespaces(CSharpSourceFile.Parse(PROBE_PATH, code));

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies that documentation and strings that mention BouncyCastle are not a use of it.</summary>
	/// <param name="code">The harmless code.</param>
	[Theory]
	[InlineData("/// <summary>Plug in <c>Org.BouncyCastle</c> here.</summary>\npublic sealed class Probe;")]
	[InlineData("class Probe { string Hint = \"Org.BouncyCastle\"; }")]
	[InlineData("using System.Security.Cryptography;")]
	public void FindCryptographyNamespaces_WithoutBouncyCastleInCode_ShouldReportNothing(string code)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshProductRules.FindCryptographyNamespaces(CSharpSourceFile.Parse(PROBE_PATH, code));

		// Assert
		Assert.Empty(violations);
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
