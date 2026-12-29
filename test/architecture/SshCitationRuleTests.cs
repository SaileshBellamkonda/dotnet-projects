// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces that every C# file under <c>src/ssh/</c> names the specification it implements, and proves against invented
/// files that a missing or incomplete statement is reported.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class SshCitationRuleTests
{
	private const string PROBE_PATH = "src/ssh/Protocol/Probe.cs";

	/// <summary>Verifies that the tracked C# files of the <c>ssh</c> product name their specifications.</summary>
	[Fact]
	public void SshSources_ShouldNameTheirSpecifications()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations =
		[
			.. SshRepositoryFiles.Sources(repositoryRoot, SshRepositoryFiles.SOURCE_FOLDER)
				.SelectMany(SshCitationRules.Find)
				.Select(static violation => violation.ToString()),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Ssh files without a usable Specification statement", violations));
	}

	/// <summary>Verifies that a file that names no specification where it has to is reported.</summary>
	/// <param name="code">The file.</param>
	[Theory]
	[InlineData("namespace N; public sealed class Probe;")]
	[InlineData("/// <summary>Probe.</summary>\npublic sealed class Probe;")]
	[InlineData("/// <summary>Specification: RFC 4253 section 6.</summary>\npublic sealed class Probe;")]
	[InlineData("// Specification: RFC 4253 section 6.\n/// <summary>Probe.</summary>\npublic sealed class Probe;")]
	[InlineData("/// <summary>Probe.</summary>\npublic sealed class Probe\n{\n\t/// <remarks>Specification: RFC 4253 section 6.</remarks>\n\tpublic void Run() { }\n}")]
	[InlineData("global using System;")]
	public void Find_WithNoStatementInTheRequiredPlace_ShouldReportTheFile(string code)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshCitationRules.Find(CSharpSourceFile.Parse(PROBE_PATH, code));

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies that a statement that does not say which document and section is reported.</summary>
	/// <param name="statement">The text of the remarks.</param>
	[Theory]
	[InlineData("Specification: RFC 4253.")]
	[InlineData("Specification: RFC 4253 section 6; RFC 4344.")]
	[InlineData("Specification: draft-ietf-sshm-strict-kex section 2.")]
	[InlineData("Specification: draft-ietf-sshm-strict-kex-03.")]
	[InlineData("Specification: the usual packet format.")]
	[InlineData("Specification: none (our design).")]
	[InlineData("Specification: none (GoldBull design); see RFC 4253.")]
	[InlineData("Specification: none (GoldBull design), draft-ietf-sshm-strict-kex-03 section 2.")]
	[InlineData("Specification: none (GoldBull design) (RFC 4253 section 6).")]
	[InlineData("Specification: none (GoldBull design); docs/dev/architecture.md and RFC 4253 section 6.")]
	[InlineData("Specification: none (GoldBull design), <see href=\"https://www.rfc-editor.org/rfc/rfc4253\"/>.")]
	[InlineData("Specification: NIST SP 800-38D section 5.")]
	public void Find_WithAnIncompleteStatement_ShouldReportIt(string statement)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(PROBE_PATH, TypeWithRemarks(statement));

		// Act
		IReadOnlyList<SourceViolation> violations = SshCitationRules.Find(file);

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies that an incomplete statement of a member is reported although the type has a complete one.</summary>
	[Fact]
	public void Find_WithAnIncompleteStatementOfAMember_ShouldReportIt()
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(
			PROBE_PATH,
			"/// <remarks>Specification: RFC 4253 section 6.</remarks>\npublic sealed class Probe\n{\n\t/// <remarks>Specification: RFC 4344.</remarks>\n\tpublic void Run() { }\n}");

		// Act
		IReadOnlyList<SourceViolation> violations = SshCitationRules.Find(file);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(4, violation.Line);
	}

	/// <summary>Verifies that each accepted shape of a statement passes.</summary>
	/// <param name="statement">The text of the remarks.</param>
	[Theory]
	[InlineData("Specification: RFC 4253 section 7.1; draft-ietf-sshm-strict-kex-03 section 2.")]
	[InlineData("Specification: RFC 4253, sections 6 and 6.1.")]
	[InlineData("Specification: none (GoldBull design).")]
	[InlineData("Specification: none (GoldBull design); see docs/dev/architecture.md.")]
	[InlineData("Specification: none (GoldBull design), <c>docs/dev/architecture.md</c>.")]
	[InlineData("Specification: NIST SP 800-38D section 5.2, <see href=\"https://csrc.nist.gov/pubs/sp/800/38/d/final\"/>.")]
	[InlineData("<para>\n/// Specification: RFC 4252\n/// section 7.\n/// </para>\n/// <para>\n/// The request of RFC 4252 is sent once.\n/// </para>")]
	[InlineData("Specification: RFC 4253 section 6. Padding follows RFC 4251 too.")]
	public void Find_WithACompleteStatement_ShouldReportNothing(string statement)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(PROBE_PATH, TypeWithRemarks(statement));

		// Act
		IReadOnlyList<SourceViolation> violations = SshCitationRules.Find(file);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>Verifies that a file without a documented type may state its specification in a comment.</summary>
	/// <param name="code">The file.</param>
	[Theory]
	[InlineData("// Specification: none (GoldBull design)\nglobal using System;")]
	[InlineData("// Specification: RFC 4253\n// section 6.\npublic sealed partial class Probe;")]
	[InlineData("public sealed partial class Probe\n{\n\t/// <remarks>Specification: RFC 4253 section 6.</remarks>\n\tpublic void Run() { }\n}")]
	public void Find_WithNoDocumentedTypeAndAComment_ShouldReportNothing(string code)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshCitationRules.Find(CSharpSourceFile.Parse(PROBE_PATH, code));

		// Assert
		Assert.Empty(violations);
	}

	private static string TypeWithRemarks(string statement) =>
		$"/// <summary>Probe.</summary>\n/// <remarks>\n/// {statement}\n/// </remarks>\npublic sealed class Probe;";
}
