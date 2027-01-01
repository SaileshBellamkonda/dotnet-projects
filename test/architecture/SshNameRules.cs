// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// A name that IANA does not list and that the libraries may write, with the document that defines it.
/// </summary>
/// <param name="Name">The name, for example <c>aes128-gcm@openssh.com</c>.</param>
/// <param name="Document">
/// An RFC, a draft with its revision or a link, each optionally with a section; or <c>none (GoldBull design)</c>.
/// </param>
internal sealed record SshNameAllowance(string Name, string Document);

/// <summary>
/// The rule that every algorithm name literal of the <c>ssh</c> product is a registered name or has an allow-list entry.
/// </summary>
/// <remarks>
/// <para>
/// A literal is read as a comma-separated name list. An item is taken for an algorithm name when it is a
/// <c>name@domain</c>, starts like the names of a known family (<c>aes256-</c>, <c>ecdh-</c>, <c>ssh-</c> and so on) or
/// ends like one (<c>-sha256</c>, <c>-ctr</c>). A part of a name that ends in <c>-</c> passes when a known name starts
/// with it. A name of a new family that looks like none of these is not recognised.
/// </para>
/// <para>
/// RC4 (<c>arcfour</c>) is refused although IANA lists it, as RFC 8758 requires. An allow-list entry is refused when its
/// name is registered or repeated or has no document, and, once the product has C# files, when no literal uses it.
/// </para>
/// </remarks>
internal static partial class SshNameRules
{
	/// <summary>The pinned snapshot of the IANA registries of names.</summary>
	public const string SNAPSHOT_PATH = "test/architecture/Data/ssh-iana-parameters.txt";

	private const string RULE = "algorithm name";

	private const string PRIVATE_DOMAIN = "SshPrivateNames.DOMAIN";

	private const string ALLOW_LIST_PATH = "test/architecture/SshNameRules.cs";

	/// <summary>
	/// The names that IANA does not list and that a literal of the product uses. Add an entry together with its first
	/// literal.
	/// </summary>
	public static readonly ImmutableArray<SshNameAllowance> Allowances =
	[
		new("publickey@p6r.com", "RFC 7076 section 3"),
		new("curve25519-sha256@libssh.org", "RFC 8731 section 1"),
		new("auth-agent-req@openssh.com", "RFC 9987 section 7.2"),
		new("auth-agent@openssh.com", "RFC 9987 section 7.3"),
		new("aes128-gcm", "draft-miller-sshm-aes-gcm-01"),
		new("aes256-gcm", "draft-miller-sshm-aes-gcm-01"),
		new("aes128-gcm@openssh.com", "draft-miller-sshm-aes-gcm-01"),
		new("aes256-gcm@openssh.com", "draft-miller-sshm-aes-gcm-01"),
		new("zlib@openssh.com", "draft-miller-secsh-compression-delayed-00"),
		new("kex-strict-c", "draft-ietf-sshm-strict-kex-03"),
		new("kex-strict-s", "draft-ietf-sshm-strict-kex-03"),
		new("kex-strict-c-v00@openssh.com", "draft-ietf-sshm-strict-kex-03"),
		new("kex-strict-s-v00@openssh.com", "draft-ietf-sshm-strict-kex-03"),
		new("hostkeys-00@openssh.com", "draft-ietf-sshm-hostkey-update-02"),
		new("hostkeys-prove-00@openssh.com", "draft-ietf-sshm-hostkey-update-02"),
		new("resume@gold-bull.in", "none (GoldBull design)"),
		new("keepalive@gold-bull.in", "none (GoldBull design)"),
		new("pty@gold-bull.in", "none (GoldBull design)"),
		new("command-override-subsystem@gold-bull.in", "none (GoldBull design)"),
		new("expires@gold-bull.in", "none (GoldBull design)"),
		new("permit-open@gold-bull.in", "none (GoldBull design)"),
		new("permit-listen@gold-bull.in", "none (GoldBull design)"),
		new("ssh-rsa-cert", "draft-ietf-sshm-cert-03"),
		new("rsa-sha2-256-cert", "draft-ietf-sshm-cert-03"),
		new("rsa-sha2-512-cert", "draft-ietf-sshm-cert-03"),
		new("ssh-dss-cert", "draft-ietf-sshm-cert-03"),
		new("ecdsa-sha2-nistp256-cert", "draft-ietf-sshm-cert-03"),
		new("ecdsa-sha2-nistp384-cert", "draft-ietf-sshm-cert-03"),
		new("ecdsa-sha2-nistp521-cert", "draft-ietf-sshm-cert-03"),
		new("ssh-rsa-cert-v01@openssh.com", "draft-ietf-sshm-cert-03"),
		new("rsa-sha2-256-cert-v01@openssh.com", "draft-ietf-sshm-cert-03"),
		new("rsa-sha2-512-cert-v01@openssh.com", "draft-ietf-sshm-cert-03"),
		new("ssh-dss-cert-v01@openssh.com", "draft-ietf-sshm-cert-03"),
		new("ecdsa-sha2-nistp256-cert-v01@openssh.com", "draft-ietf-sshm-cert-03"),
		new("ecdsa-sha2-nistp384-cert-v01@openssh.com", "draft-ietf-sshm-cert-03"),
		new("ecdsa-sha2-nistp521-cert-v01@openssh.com", "draft-ietf-sshm-cert-03"),
		new("ssh-mldsa87-p384-cert", "draft-ietf-sshm-composite-sigs-01"),
		new("publickey-kem", "draft-liu-sshm-kem-userauth-00"),
		new("ssh-mlkem-512-hmac-sha256", "draft-liu-sshm-kem-userauth-00"),
		new("ssh-mlkem-768-hmac-sha256", "draft-liu-sshm-kem-userauth-00"),
		new("ssh-mlkem-1024-hmac-sha256", "draft-liu-sshm-kem-userauth-00"),
		new("ssh-mlkem-512", "draft-liu-sshm-kem-userauth-00"),
		new("ssh-mlkem-768", "draft-liu-sshm-kem-userauth-00"),
		new("ssh-mlkem-1024", "draft-liu-sshm-kem-userauth-00"),
		new("ssh-publickey-kem-client-auth", "draft-liu-sshm-kem-userauth-00"),
	];

	/// <summary>
	/// Reads the names of the snapshot: the first column of each line that is neither a comment nor a section title.
	/// </summary>
	/// <param name="text">The snapshot.</param>
	/// <returns>The names, families written with a trailing <c>*</c>.</returns>
	public static ImmutableHashSet<string> ReadSnapshot(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return
		[
			.. text.ReplaceLineEndings("\n")
				.Split('\n')
				.Where(static line => line.Length > 0 && line[0] is not ('#' or '['))
				.Select(static line => line.Split('\t')[0]),
		];
	}

	/// <summary>
	/// Finds the unknown and forbidden names of the files and the faults of the allow-list.
	/// </summary>
	/// <param name="files">The C# files of the product.</param>
	/// <param name="registered">The names of the snapshot.</param>
	/// <param name="allowances">The allow-list.</param>
	/// <returns>The findings.</returns>
	public static IReadOnlyList<SourceViolation> Find(IReadOnlyList<CSharpSourceFile> files, ImmutableHashSet<string> registered, IReadOnlyList<SshNameAllowance> allowances)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(registered);
		ArgumentNullException.ThrowIfNull(allowances);

		List<SourceViolation> violations = [];
		HashSet<string> allowed = new(allowances.Select(static allowance => allowance.Name), StringComparer.Ordinal);
		HashSet<string> used = new(StringComparer.Ordinal);

		string? domain = PrivateDomain(files);

		foreach (CSharpSourceFile file in files)
		{
			foreach ((string name, int line) in Names(file, domain))
			{
				used.Add(name);

				if (ForbiddenPattern().IsMatch(name))
				{
					violations.Add(new SourceViolation(file.RelativePath, line, RULE, $"'{name}' is RC4, which RFC 8758 forbids"));
				}
				else if (LooksLikeAlgorithm(name) && !IsRegistered(name, registered) && !allowed.Contains(name) && !IsPrefix(name, registered.Concat(allowed)))
				{
					violations.Add(new SourceViolation(file.RelativePath, line, RULE, $"'{name}' is not registered with IANA and has no allow-list entry"));
				}
			}
		}

		HashSet<string> seen = new(StringComparer.Ordinal);

		foreach (SshNameAllowance allowance in allowances)
		{
			string? fault = !seen.Add(allowance.Name) ? "has two entries"
				: ForbiddenPattern().IsMatch(allowance.Name) ? "is RC4, which RFC 8758 forbids"
				: IsRegistered(allowance.Name, registered) ? "is registered and needs no entry"
				: !DocumentPattern().IsMatch(allowance.Document) ? "names no document"
				: files.Count > 0 && !used.Contains(allowance.Name) ? "has an entry that no literal uses"
				: null;

			if (fault is not null)
			{
				violations.Add(new SourceViolation(ALLOW_LIST_PATH, 0, RULE, $"'{allowance.Name}' {fault}"));
			}
		}

		return violations;
	}

	/// <summary>
	/// Gets the items of the string literals of a file, the text parts of interpolated strings included.
	/// </summary>
	private static IEnumerable<(string Name, int Line)> Names(CSharpSourceFile file, string? domain) =>
		file.Tree.GetRoot()
			.DescendantTokens()
			.Where(static token => token.Kind() is SyntaxKind.StringLiteralToken
				or SyntaxKind.SingleLineRawStringLiteralToken
				or SyntaxKind.MultiLineRawStringLiteralToken
				or SyntaxKind.Utf8StringLiteralToken
				or SyntaxKind.Utf8SingleLineRawStringLiteralToken
				or SyntaxKind.Utf8MultiLineRawStringLiteralToken
				or SyntaxKind.InterpolatedStringTextToken)
			.SelectMany(static token => token.ValueText
				.Split(',', StringSplitOptions.RemoveEmptyEntries)
				.Select(name => (Name: name, Line: token.GetLocation().GetLineSpan().StartLinePosition.Line + 1)))
			.Concat(PrivateNames(file, domain));

	// A private name is written with the domain constant in a hole, so it is put together before it is judged.
	private static IEnumerable<(string Name, int Line)> PrivateNames(CSharpSourceFile file, string? domain) =>
		domain is null
			? []
			: file.Tree.GetRoot()
				.DescendantNodes()
				.OfType<InterpolatedStringExpressionSyntax>()
				.Where(static text => text.Contents.OfType<InterpolationSyntax>().Any(static hole => hole.Expression.ToString() == PRIVATE_DOMAIN))
				.Select(text => (
					Name: string.Concat(text.Contents.Select(part => part is InterpolatedStringTextSyntax literal ? literal.TextToken.ValueText : domain)),
					Line: text.GetLocation().GetLineSpan().StartLinePosition.Line + 1));

	// The value of the domain constant, as the sources declare it.
	private static string? PrivateDomain(IEnumerable<CSharpSourceFile> files) =>
		files.SelectMany(static file => file.Tree.GetRoot().DescendantNodes().OfType<VariableDeclaratorSyntax>())
			.Where(static declared => declared.Identifier.ValueText == "DOMAIN"
				&& declared.FirstAncestorOrSelf<ClassDeclarationSyntax>()?.Identifier.ValueText == "SshPrivateNames")
			.Select(static declared => (declared.Initializer?.Value as LiteralExpressionSyntax)?.Token.ValueText)
			.FirstOrDefault();

	private static bool LooksLikeAlgorithm(string name) =>
		DomainNamePattern().IsMatch(name) || FamilyPattern().IsMatch(name) || SuffixPattern().IsMatch(name);

	// IANA lists the ECDH and ECDSA families with *; RFC 5656 requires these three curves of them.
	private static bool IsRegistered(string name, ImmutableHashSet<string> registered) =>
		registered.Contains(name)
		|| (RequiredCurvePattern().Match(name) is { Success: true } curve && registered.Contains($"{name[..curve.Index]}*"));

	private static bool IsPrefix(string name, IEnumerable<string> known) =>
		name.EndsWith('-') && known.Any(candidate => candidate.StartsWith(name, StringComparison.Ordinal));

	[GeneratedRegex(@"^arcfour\d*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex ForbiddenPattern();

	[GeneratedRegex(@"^[A-Za-z0-9+._\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}$", RegexOptions.CultureInvariant)]
	private static partial Regex DomainNamePattern();

	[GeneratedRegex(
		@"^(?:ssh-|rsa-sha2-|rsa\d{4}-|ecdsa-|ecdh-|ecmqv-|diffie-hellman-|curve\d+-|(?:sntrup|mlkem)\d+[a-z0-9]*-|aes\d{3}-|3des-|blowfish-|twofish\d*-|serpent\d{3}-|cast128-|idea-|des-|chacha20-|hmac-|umac-|AEAD_|x509v3-|gss-|pgp-sign-|spki-sign-|ext-info-|kex-strict-)[A-Za-z0-9_@*+\-]*$",
		RegexOptions.CultureInvariant)]
	private static partial Regex FamilyPattern();

	[GeneratedRegex(@"^[a-z0-9][a-z0-9\-]*-(?:(?:sha1|sha256|sha384|sha512|md5)(?:-96)?|cbc|ctr|gcm|poly1305)$", RegexOptions.CultureInvariant)]
	private static partial Regex SuffixPattern();

	[GeneratedRegex("(?<=-sha2-)nistp(?:256|384|521)$", RegexOptions.CultureInvariant)]
	private static partial Regex RequiredCurvePattern();

	[GeneratedRegex(
		@"^(?:(?:RFC \d+|draft-[a-z0-9\-]+-\d{2}|https://\S+)(?:,? +(?:sections?|appendix) .+)?|none \(GoldBull design\))$",
		RegexOptions.CultureInvariant)]
	private static partial Regex DocumentPattern();
}
