// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>A certificate type: its name, the plain key type it certifies and the names that go with it.</summary>
/// <remarks>
/// <para>
/// The Ed25519 and Ed448 types are not listed, so no certificate of them is read. The composite type has one form, and
/// the composite draft gives it.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.1.2 to 2.1.5; draft-ietf-sshm-composite-sigs-01 section 5
/// (https://datatracker.ietf.org/doc/draft-ietf-sshm-composite-sigs/).
/// </para>
/// </remarks>
internal sealed record SshCertificateFormat(string Name, string PlainType, string Suffix)
{
	public const string STANDARD = "-cert";
	public const string RSA = "ssh-rsa";
	public const string DSA = "ssh-dss";
	public const string RSA_SHA2_256 = "rsa-sha2-256";
	public const string RSA_SHA2_512 = "rsa-sha2-512";
	public const string COMPOSITE = "ssh-mldsa87-p384";

	/// <summary>Gets the suffix of the vendor form, which follows the plain type name.</summary>
	public static string Vendor { get; } = SshCertificateAlgorithmNames.VENDOR_SSH_RSA[RSA.Length..];

	/// <summary>Gets the plain types of the certificate draft that are certified, ECDSA first as the order of preference.</summary>
	public static IReadOnlyList<string> PlainTypes { get; } =
		["ecdsa-sha2-nistp256", "ecdsa-sha2-nistp384", "ecdsa-sha2-nistp521", RSA, DSA];

	private static IReadOnlyList<SshCertificateFormat> All { get; } =
	[
		.. new[] { STANDARD, Vendor }.SelectMany(static suffix => PlainTypes.Select(plain => new SshCertificateFormat(plain + suffix, plain, suffix))),
		new SshCertificateFormat(COMPOSITE + STANDARD, COMPOSITE, STANDARD),
	];

	public static SshCertificateFormat Of(string plainType, string suffix) =>
		All.First(format => format.PlainType == plainType && format.Suffix == suffix);

	public static bool TryGet(string name, [NotNullWhen(true)] out SshCertificateFormat? format)
	{
		format = All.FirstOrDefault(candidate => candidate.Name == name);

		return format is not null;
	}

	/// <summary>Gets the plain signature algorithms of a key of <paramref name="plainType"/>, the preferred one first.</summary>
	public static IReadOnlyList<string> SignatureAlgorithms(string plainType) =>
		// Gap EXP-G38.
		plainType == RSA ? [RSA_SHA2_512, RSA_SHA2_256, RSA] : [plainType];
}
