// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Holds the MACs of the <c>ssh</c> product to a constant-time tag comparison, and proves against invented files that
/// another comparison is reported.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class SshTagComparisonRuleTests
{
	private const string PROBE_PATH = "src/ssh/Protocol/Probe.cs";

	/// <summary>Verifies the MACs of the product, of which there is at least one.</summary>
	[Fact]
	[Trait("Case", "TC-MAC-015")]
	public void SshMacs_ShouldCompareTagsWithFixedTimeEquals()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files = [.. SshRepositoryFiles.Sources(repositoryRoot, SshRepositoryFiles.SOURCE_FOLDER)];

		// Act
		List<string> violations = [.. SshTagComparisonRules.Find(files).Select(static violation => violation.ToString())];

		// Assert
		Assert.NotEmpty(SshTagComparisonRules.Macs(files));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("MAC tag comparisons that are not constant time", violations));
	}

	/// <summary>Verifies that a comparison that can stop early, or that is missing, is reported.</summary>
	/// <param name="verify">The members of an invented MAC.</param>
	/// <param name="findings">How many findings they give.</param>
	[Theory]
	[InlineData("public bool Verify(byte[] a, byte[] b) => CryptographicOperations.FixedTimeEquals(a, b);", 0)]
	[InlineData("bool ISshMac.Verify(byte[] a, byte[] b) { return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(a, b); }", 0)]
	[InlineData("public bool Verify(byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b);", 2)]
	[InlineData("public bool Verify(byte[] a, byte[] b) => CryptographicOperations.FixedTimeEquals(a, b) || a.SequenceEqual(b);", 1)]
	[InlineData("// CryptographicOperations.FixedTimeEquals\r\n public bool Verify(byte[] a, byte[] b) => a == b;", 1)]
	[InlineData("public bool Verify(byte[] a, byte[] b) => Other.FixedTimeEquals(a, b);", 1)]
	[InlineData("public void Compute() { }", 1)]
	public void Find_ShouldJudgeTheVerifyOfAMac(string verify, int findings)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(PROBE_PATH, $"class Outer {{ private sealed class Mac : IDisposable, ISshMac\r\n {{ {verify} }} }}");

		// Act
		List<SourceViolation> violations = [.. SshTagComparisonRules.Find([file])];

		// Assert
		Assert.Equal(findings, violations.Count);
	}

	/// <summary>Verifies that a type that is no MAC may compare as it likes, a signature check for one.</summary>
	[Fact]
	public void Find_ShouldLeaveOtherTypesAlone()
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(PROBE_PATH, "class Check : ISshMacAlgorithm { public bool Verify(byte[] a, byte[] b) => a.SequenceEqual(b); }");

		// Act and assert
		Assert.Empty(SshTagComparisonRules.Find([file]));
	}
}
