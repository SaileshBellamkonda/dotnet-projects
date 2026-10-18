// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Renci.SshNet.Common;
using Renci.SshNet.Security;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Tests <see cref="SshConnectionContext.OnHostKeyReceived"/> and <see cref="SshConnectionContext.NormalizeFingerprint"/>
/// against a genuine <see cref="HostKeyEventArgs"/> built from a synthetic in-memory RSA keypair — no network, no
/// mocking library.
/// </summary>
public sealed class SshConnectionContextTests
{
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "The synthetic RsaKey backs the returned HostKeyEventArgs for the rest of the test; it holds no unmanaged resource and is reclaimed by the GC once the test completes.")]
	private static HostKeyEventArgs CreateHostKeyEventArgs()
	{
		using RSA rsa = RSA.Create(2048);
		RsaKey rsaKey = new(rsa.ExportRSAPrivateKey());
		KeyHostAlgorithm algorithm = new("ssh-rsa", rsaKey);
		return new HostKeyEventArgs(algorithm);
	}

	private static SshConnectionContext CreateContext(SshOptions options)
		=> SshConnectionFactory.Create(options, overrides: null, logger: null);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void OnHostKeyReceived_AcceptAny_TrustsAndRecordsFingerprint()
	{
		// Arrange
		SshOptions options = new()
		{
			Host = "example.test",
			Username = "deploy",
			Password = "secret",
			HostKeyVerification = SshHostKeyVerificationMode.AcceptAny,
		};
		using SshConnectionContext context = CreateContext(options);
		HostKeyEventArgs args = CreateHostKeyEventArgs();

		// Act
		context.OnHostKeyReceived(sender: null, args);

		// Assert
		Assert.True(args.CanTrust);
		Assert.Equal(args.FingerPrintSHA256, context.HostKeyFingerprintSha256);
		Assert.Null(context.HostKeyRejectionReason);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void OnHostKeyReceived_StrictWithMatchingFingerprint_Trusts(bool prefixed)
	{
		// Arrange — the same HostKeyEventArgs instance backs both the configured fingerprint and the "presented"
		// key, since CreateHostKeyEventArgs generates a fresh RSA keypair (and thus a fresh fingerprint) per call.
		HostKeyEventArgs args = CreateHostKeyEventArgs();
		string configured = prefixed ? $"SHA256:{args.FingerPrintSHA256}==" : args.FingerPrintSHA256;

		SshOptions options = new()
		{
			Host = "example.test",
			Username = "deploy",
			Password = "secret",
			HostKeyVerification = SshHostKeyVerificationMode.Strict,
		};
		options.HostKeyFingerprints["example.test"] = configured;
		using SshConnectionContext context = CreateContext(options);

		// Act
		context.OnHostKeyReceived(sender: null, args);

		// Assert
		Assert.True(args.CanTrust);
		Assert.Null(context.HostKeyRejectionReason);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void OnHostKeyReceived_StrictWithLowercasePaddedFingerprint_Trusts()
	{
		// Arrange — the digest itself stays case-sensitive (NormalizeFingerprint never lowercases it); only the
		// "sha256:" prefix is lowercase here, exercising its OrdinalIgnoreCase prefix match, plus "==" padding. The
		// same HostKeyEventArgs instance backs both the configured fingerprint and the "presented" key, since
		// CreateHostKeyEventArgs generates a fresh RSA keypair (and thus a fresh fingerprint) per call.
		HostKeyEventArgs args = CreateHostKeyEventArgs();
		string configured = $"sha256:{args.FingerPrintSHA256}==";

		SshOptions options = new()
		{
			Host = "example.test",
			Username = "deploy",
			Password = "secret",
			HostKeyVerification = SshHostKeyVerificationMode.Strict,
		};
		options.HostKeyFingerprints["example.test"] = configured;
		using SshConnectionContext context = CreateContext(options);

		// Act
		context.OnHostKeyReceived(sender: null, args);

		// Assert
		Assert.True(args.CanTrust);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void OnHostKeyReceived_StrictWithMismatchedFingerprint_RejectsAndNamesHost()
	{
		// Arrange
		HostKeyEventArgs probe = CreateHostKeyEventArgs();
		char[] flipped = probe.FingerPrintSHA256.ToCharArray();
		flipped[^1] = flipped[^1] == 'A' ? 'B' : 'A';
		string configured = new(flipped);

		SshOptions options = new()
		{
			Host = "example.test",
			Username = "deploy",
			Password = "secret",
			HostKeyVerification = SshHostKeyVerificationMode.Strict,
		};
		options.HostKeyFingerprints["example.test"] = configured;
		using SshConnectionContext context = CreateContext(options);
		HostKeyEventArgs args = CreateHostKeyEventArgs();

		// Act
		context.OnHostKeyReceived(sender: null, args);

		// Assert
		Assert.False(args.CanTrust);
		Assert.NotNull(context.HostKeyRejectionReason);
		Assert.Contains("example.test", context.HostKeyRejectionReason, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void OnHostKeyReceived_NullEventArgs_ThrowsArgumentNullException()
	{
		// Arrange
		SshOptions options = new()
		{
			Host = "example.test",
			Username = "deploy",
			Password = "secret",
			HostKeyVerification = SshHostKeyVerificationMode.AcceptAny,
		};
		using SshConnectionContext context = CreateContext(options);

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => context.OnHostKeyReceived(sender: null, null!));
	}
}
