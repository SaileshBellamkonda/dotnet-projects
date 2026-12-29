// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using GoldBull.Workflow.Steps.Ftp.Internal;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Which certificate a session accepts: one that the operating system accepts, or exactly the pinned one.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FtpCertificatePolicyTests
{
	[Theory]
	[InlineData(SslPolicyErrors.None, false, true)]
	[InlineData(SslPolicyErrors.None, true, true)]
	[InlineData(SslPolicyErrors.RemoteCertificateChainErrors, false, false)]
	[InlineData(SslPolicyErrors.RemoteCertificateNameMismatch, false, false)]
	// The pin names the certificate itself, so neither its chain nor its name counts
	[InlineData(SslPolicyErrors.RemoteCertificateChainErrors, true, true)]
	[InlineData(SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateChainErrors, true, true)]
	public void Accepts_TrustsTheSystemOrThePin(SslPolicyErrors errors, bool pinned, bool accepted)
	{
		using X509Certificate2 certificate = FakeFtpsServer.SelfSigned();
		string? thumbprint = pinned ? certificate.GetCertHashString(HashAlgorithmName.SHA256) : null;

		Assert.Equal(accepted, FtpCertificatePolicy.Accepts(certificate, errors, thumbprint));
	}

	[Fact]
	public void Accepts_RefusesAnotherCertificateThanThePinnedOne_AndNone()
	{
		using X509Certificate2 pinned = FakeFtpsServer.SelfSigned();
		using X509Certificate2 other = FakeFtpsServer.SelfSigned();
		string thumbprint = pinned.GetCertHashString(HashAlgorithmName.SHA256);

		Assert.False(FtpCertificatePolicy.Accepts(other, SslPolicyErrors.RemoteCertificateChainErrors, thumbprint));

		// One that the system trusts is no exception: the pin names the only certificate of the server
		Assert.False(FtpCertificatePolicy.Accepts(other, SslPolicyErrors.None, thumbprint));
		Assert.False(FtpCertificatePolicy.Accepts(certificate: null, SslPolicyErrors.RemoteCertificateNotAvailable, thumbprint));
	}

	[Theory]
	[InlineData("aa:bb:cc:dd:ee:ff:00:11:22:33:44:55:66:77:88:99:aa:bb:cc:dd:ee:ff:00:11:22:33:44:55:66:77:88:99", true)]
	[InlineData("AABBCCDDEEFF00112233445566778899AABBCCDDEEFF00112233445566778899", true)]
	// A SHA-1 thumbprint, which tools show too
	[InlineData("AABBCCDDEEFF00112233445566778899AABBCCDD", false)]
	[InlineData("SHA256:nThbg6kXUpJWGl7E1IGOCspRomTxdCARLviKw6E5SY8", false)]
	[InlineData("", false)]
	public void Normalize_TakesASha256ThumbprintOnly(string setting, bool usable)
	{
		string? thumbprint = FtpCertificatePolicy.Normalize(setting);

		Assert.Equal(usable, thumbprint is not null);
		Assert.Equal(usable ? 64 : null, thumbprint?.Length);
	}
}
