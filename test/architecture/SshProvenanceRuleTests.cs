// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Scans the SSH projects for names of other implementations and for copyright notices of others, and proves against
/// invented files what the scan reports and what it leaves alone.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class SshProvenanceRuleTests
{
	private const string SOURCE_PATH = "src/ssh/Protocol/Probe.cs";

	/// <summary>Verifies that the tracked files of the SSH projects carry no such name or notice.</summary>
	[Fact]
	public void SshFiles_ShouldNameNoImplementationAndNoForeignCopyright()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations =
		[
			.. SshRepositoryFiles.Texts(repositoryRoot, [.. SshProvenanceRules.ScannedFolders])
				.SelectMany(static file => SshProvenanceRules.Find(file.Path, file.Text))
				.Select(static violation => violation.ToString()),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Implementation names or foreign notices in the ssh projects", violations));
	}

	/// <summary>Verifies that the name of an implementation or a notice of somebody else is reported.</summary>
	/// <param name="line">A line of a source file.</param>
	[Theory]
	[InlineData("// Behaves as OpenSSH does.")]
	[InlineData("// Ported from Dropbear.")]
	[InlineData("// The PuTTY order.")]
	[InlineData("var name = \"libssh2\";")]
	[InlineData("// See SSH.NET for this.")]
	[InlineData("// golang.org/x/crypto/ssh")]
	[InlineData("// Apache MINA")]
	[InlineData("// Copyright (c) 2010 Somebody Else")]
	[InlineData("// Copyright 2019 The Authors")]
	[InlineData("// SPDX-License-Identifier: MIT")]
	[InlineData("// Licensed under the Apache License, Version 2.0")]
	[InlineData("// Redistribution and use in source and binary forms")]
	public void Find_WithAnObviousTrace_ShouldReportTheLine(string line)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshProvenanceRules.Find(SOURCE_PATH, "namespace N;\n" + line + "\n");

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(2, violation.Line);
	}

	/// <summary>Verifies that the manual page of the key file line format is accepted in the file that reads it only.</summary>
	/// <param name="path">The file.</param>
	/// <param name="more">What follows the address.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData(SshProvenanceRules.KEY_LINE_READER, "", 0)]
	[InlineData(SshProvenanceRules.KEY_LINE_READER, " as OpenSSH does", 1)]
	[InlineData(SOURCE_PATH, "", 1)]
	public void Find_WithTheCitedManualPage_ShouldAcceptItInItsFileOnly(string path, string more, int expected)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshProvenanceRules.Find(path, "// " + SshProvenanceRules.KEY_LINE_PAGE + more);

		// Assert
		Assert.Equal(expected, violations.Count);
	}

	/// <summary>Verifies that our own header, protocol names of others and look-alike identifiers pass.</summary>
	/// <param name="line">A line of a source file.</param>
	[Theory]
	[InlineData("// Copyright (c) 2026 Sailesh Bellamkonda.\n// Licensed under the MIT License.")]
	[InlineData("var name = \"kex-strict-c-v00@openssh.com\";")]
	[InlineData("Task OpenSshConnectionAsync();")]
	[InlineData("<OutputType>Library</OutputType>")]
	[InlineData("// The differencing step.")]
	[InlineData("namespace GoldBull.Ssh.Networking;")]
	[InlineData("// Copyright (c) 2008 IETF Trust and the persons identified as authors of the code.\n// Redistribution and use in source and binary forms")]
	public void Find_WithoutATrace_ShouldReportNothing(string line)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshProvenanceRules.Find(SOURCE_PATH, line);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that <c>BouncyCastle</c>, which a consumer can plug in, may be named by samples, tests, Markdown and XML
	/// documentation.
	/// </summary>
	/// <param name="path">The path of the file.</param>
	/// <param name="line">A line of the file.</param>
	[Theory]
	[InlineData(SOURCE_PATH, "/// <remarks>A consumer can plug in BouncyCastle.Cryptography.</remarks>")]
	[InlineData(SOURCE_PATH, "\t\t/// Plug in <c>BouncyCastle.Cryptography</c> for curve25519.")]
	[InlineData("src/ssh/Protocol/README.md", "A consumer can plug in BouncyCastle.Cryptography.")]
	[InlineData("samples/Ssh/BouncyCastleAlgorithms/X25519KeyExchange.cs", "using Org.BouncyCastle.Crypto;")]
	[InlineData("samples/Ssh/BouncyCastleAlgorithms/BouncyCastleAlgorithms.csproj", "<PackageReference Include=\"BouncyCastle.Cryptography\" />")]
	[InlineData("test/ssh/Client/PluggedAlgorithmTests.cs", "// Uses the BouncyCastle sample.")]
	[InlineData("src/ssh/Algorithms/BouncyCastle/BouncyCastleCiphers.cs", "namespace GoldBull.Ssh.Algorithms.BouncyCastle;")]
	[InlineData("src/ssh/Algorithms/BouncyCastle/Ssh.Algorithms.BouncyCastle.csproj", "<PackageReference Include=\"BouncyCastle.Cryptography\" />")]
	public void Find_WithBouncyCastleWhereItMayBeNamed_ShouldReportNothing(string path, string line)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshProvenanceRules.Find(path, line);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that <c>BouncyCastle</c> is reported in the code and ordinary comments of the product, and that the places
	/// that may name it may not name other implementations.
	/// </summary>
	/// <param name="path">The path of the file.</param>
	/// <param name="line">A line of the file.</param>
	[Theory]
	[InlineData(SOURCE_PATH, "// As BouncyCastle does it.")]
	[InlineData(SOURCE_PATH, "var name = \"BouncyCastle\";")]
	[InlineData(SOURCE_PATH, "using Org.BouncyCastle.Crypto;")]
	[InlineData("src/apps/Cli/Ssh/Program.cs", "// BouncyCastle")]
	[InlineData(SOURCE_PATH, "/// <remarks>Like BouncyCastle and OpenSSH.</remarks>")]
	[InlineData("samples/Ssh/BouncyCastleAlgorithms/X25519KeyExchange.cs", "// BouncyCastle, as OpenSSH.")]
	[InlineData("src/ssh/Algorithms/BouncyCastle/BouncyCastleCiphers.cs", "// BouncyCastle, as OpenSSH.")]
	[InlineData("src/ssh/Algorithms/BouncyCastleOther/Probe.cs", "using Org.BouncyCastle.Crypto;")]
	public void Find_WithBouncyCastleWhereItMayNotBeNamed_ShouldReportTheLine(string path, string line)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshProvenanceRules.Find(path, line);

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies that only test-project interop files and vector data are excepted.</summary>
	/// <param name="path">The path of the file.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("test/ssh/Client/Interop/ContainerFixture.cs", 0)]
	[InlineData("test/ssh/Client/OpenSshInteropTests.cs", 0)]
	[InlineData("test/ssh/Protocol/Vectors/LICENSE", 0)]
	[InlineData("test/ssh/Protocol/Vectors/Loader.cs", 1)]
	[InlineData("test/ssh/Client/ClientTests.cs", 1)]
	[InlineData("src/ssh/Client/Interop/Client.cs", 1)]
	public void Find_WithAnExceptedFile_ShouldReportNothing(string path, int expected)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshProvenanceRules.Find(path, "OpenSSH\n");

		// Assert
		Assert.Equal(expected, violations.Count);
	}
}
