// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class SshProductRuleTests
{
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
}
