// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Holds every algorithm name literal of the <c>ssh</c> product to the pinned IANA registries, and proves against invented
/// files that an unknown or forbidden name and a wrong allow-list entry are reported.
/// </summary>
/// <remarks>
/// The rule judges the source of the libraries only. A consumer may register any name it likes.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class SshNameRuleTests
{
	private const string PROBE_PATH = "src/ssh/Protocol/Probe.cs";

	private const string DRAFT = "draft-ietf-sshm-strict-kex-03";

	private static readonly Lazy<ImmutableHashSet<string>> _registered = new(static () => SshNameRules.ReadSnapshot(Snapshot()));

	/// <summary>Verifies that the tracked C# files of the product use listed names only, and that the allow-list is sound.</summary>
	[Fact]
	public void SshSources_ShouldUseOnlyListedNames()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files = [.. SshRepositoryFiles.Sources(repositoryRoot, SshRepositoryFiles.SOURCE_FOLDER)];

		// Act
		List<string> violations = [.. SshNameRules.Find(files, _registered.Value, SshNameRules.Allowances).Select(static violation => violation.ToString())];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Algorithm names of the ssh product that nothing backs", violations));
	}

	/// <summary>Verifies that the snapshot says where it came from and when.</summary>
	[Fact]
	public void Snapshot_ShouldRecordItsSourceAndRetrievalDate()
	{
		// Act
		string[] lines = Snapshot().ReplaceLineEndings("\n").Split('\n');

		// Assert
		Assert.Contains("# Source: https://www.iana.org/assignments/ssh-parameters/ssh-parameters.xhtml", lines);
		Assert.Single(lines, static line => line.StartsWith("# Retrieved: 20", StringComparison.Ordinal));
	}

	/// <summary>Verifies that the snapshot holds names of each kind of registry.</summary>
	/// <param name="name">A registered name.</param>
	[Theory]
	[InlineData("ssh-userauth")]
	[InlineData("publickey")]
	[InlineData("session")]
	[InlineData("tcpip-forward")]
	[InlineData("window-change")]
	[InlineData("curve25519-sha256")]
	[InlineData("aes256-ctr")]
	[InlineData("hmac-sha2-512")]
	[InlineData("rsa-sha2-256")]
	[InlineData("zlib")]
	[InlineData("server-sig-algs")]
	public void Snapshot_ShouldHoldTheRegisteredName(string name)
	{
		// Act
		bool held = _registered.Value.Contains(name);

		// Assert
		Assert.True(held, name);
	}

	/// <summary>Verifies that comments and section titles of a snapshot are not names.</summary>
	[Fact]
	public void ReadSnapshot_ShouldTakeTheFirstColumnOfTheRows()
	{
		// Act
		ImmutableHashSet<string> names = SshNameRules.ReadSnapshot("# Source: x\r\n\r\n[Signal Names]\r\nHUP\tRFC 4254\r\nINT\r\n");

		// Assert
		Assert.Equal(["HUP", "INT"], names.Order(StringComparer.Ordinal));
	}

	/// <summary>Verifies that an invented algorithm name is reported, however it is written.</summary>
	/// <param name="literal">The C# literal.</param>
	[Theory]
	[InlineData("\"aes512-gcm\"")]
	[InlineData("\"hmac-sha3-256\"")]
	[InlineData("\"curve9999-sha256\"")]
	[InlineData("\"mlkem4096-sha512\"u8")]
	[InlineData("\"\"\"ssh-ed9999\"\"\"")]
	[InlineData("\"faster@example.com\"")]
	[InlineData("\"curve25519-sha256,magic-sha256\"")]
	[InlineData("$\"hmac-sha3-{bits}\"")]
	[InlineData("\"ecdsa-sha2-nistp999\"")]
	[InlineData("\"gss-group14-sha256-abc\"")]
	[InlineData("\"AEAD_AES_512_GCM\"")]
	public void Find_WithAnUnknownName_ShouldReportIt(string literal)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshNameRules.Find([Source(literal)], _registered.Value, []);

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies that registered names, and strings that are no algorithm names, pass.</summary>
	/// <param name="literal">The C# literal.</param>
	[Theory]
	[InlineData("\"curve25519-sha256\"")]
	[InlineData("\"curve25519-sha256,ecdh-sha2-nistp256,ext-info-c\"u8")]
	[InlineData("\"ecdsa-sha2-nistp521\"")]
	[InlineData("\"ecdsa-sha2-\"")]
	[InlineData("\"gss-group14-sha256-\"")]
	[InlineData("\"ssh-connection\"")]
	[InlineData("\"Choose aes512-gcm instead.\"")]
	[InlineData("\"AES-GCM\"")]
	[InlineData("\"SHA256\"")]
	[InlineData("\"curve25519\"")]
	[InlineData("\"application/octet-stream\"")]
	[InlineData("\"GoldBull.Ssh\"")]
	[InlineData("0 /* \"aes512-gcm\" */")]
	public void Find_WithoutAnUnknownName_ShouldReportNothing(string literal)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshNameRules.Find([Source(literal)], _registered.Value, []);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>Verifies that RC4 is reported although IANA lists it.</summary>
	/// <param name="literal">The C# literal.</param>
	[Theory]
	[InlineData("\"arcfour\"")]
	[InlineData("\"arcfour128\"")]
	[InlineData("\"arcfour256\"u8")]
	[InlineData("\"aes128-ctr,arcfour\"")]
	public void Find_WithRc4_ShouldReportIt(string literal)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshNameRules.Find([Source(literal)], _registered.Value, []);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("RFC 8758", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a name that IANA does not list passes with its allow-list entry.</summary>
	/// <param name="document">The document of the entry.</param>
	[Theory]
	[InlineData(DRAFT)]
	[InlineData("draft-ietf-sshm-strict-kex-03 section 2")]
	[InlineData("RFC 4819 section 4")]
	[InlineData("none (GoldBull design)")]
	[InlineData("https://csrc.nist.gov/pubs/fips/203/final")]
	public void Find_WithAnAllowedName_ShouldReportNothing(string document)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshNameRules.Find(
			[Source("\"kex-strict-c-v00@openssh.com\"")],
			_registered.Value,
			[new("kex-strict-c-v00@openssh.com", document)]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>Verifies that an entry without a usable document is reported.</summary>
	/// <param name="document">The document of the entry.</param>
	[Theory]
	[InlineData("")]
	[InlineData("the vendor's documentation")]
	[InlineData("draft-ietf-sshm-strict-kex")]
	public void Find_WithAnEntryWithoutADocument_ShouldReportIt(string document)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshNameRules.Find(
			[Source("\"kex-strict-c-v00@openssh.com\"")],
			_registered.Value,
			[new("kex-strict-c-v00@openssh.com", document)]);

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies that an entry nothing uses is reported, but only once the product has code.</summary>
	[Fact]
	public void Find_WithAnUnusedEntry_ShouldReportItOnceCodeExists()
	{
		// Arrange
		SshNameAllowance[] allowances = [new("kex-strict-c-v00@openssh.com", DRAFT)];

		// Act
		IReadOnlyList<SourceViolation> withoutCode = SshNameRules.Find([], _registered.Value, allowances);
		IReadOnlyList<SourceViolation> withCode = SshNameRules.Find([Source("\"session\"")], _registered.Value, allowances);

		// Assert
		Assert.Empty(withoutCode);
		Assert.Single(withCode);
	}

	/// <summary>Verifies that an entry for a registered name, a repeated entry and an entry for RC4 are reported.</summary>
	/// <param name="first">The name of the first entry.</param>
	/// <param name="second">The name of the second entry, if any.</param>
	[Theory]
	[InlineData("session", null)]
	[InlineData("ecdsa-sha2-nistp256", null)]
	[InlineData("fast@example.com", "fast@example.com")]
	[InlineData("arcfour512", null)]
	public void Find_WithASuperfluousOrForbiddenEntry_ShouldReportIt(string first, string? second)
	{
		// Arrange
		SshNameAllowance[] allowances = second is null ? [new(first, DRAFT)] : [new(first, DRAFT), new(second, DRAFT)];

		// Act
		IReadOnlyList<SourceViolation> violations = SshNameRules.Find([], _registered.Value, allowances);

		// Assert
		Assert.Single(violations);
	}

	private static string Snapshot() => File.ReadAllText(Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, SshNameRules.SNAPSHOT_PATH));

	private static CSharpSourceFile Source(string literal) => CSharpSourceFile.Parse(PROBE_PATH, $"class Probe {{ object Name = {literal}; }}");
}
