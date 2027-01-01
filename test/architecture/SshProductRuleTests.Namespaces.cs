// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class SshProductRuleTests
{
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
}
