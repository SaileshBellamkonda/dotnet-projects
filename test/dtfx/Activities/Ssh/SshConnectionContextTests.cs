// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using Renci.SshNet.Common;
using Renci.SshNet.Security;

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Unit tests for <see cref="SshConnectionContext.OnHostKeyReceived"/>.
/// </summary>
/// <remarks>
/// Exercises host key verification against a genuine <see cref="HostKeyEventArgs"/> built from a real RSA key pair,
/// so the fingerprint compared in every test is one SSH.NET itself computed, not a value invented for the test.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshConnectionContextTests
{
	private const string HOST = "ssh.example.com";

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "The synthetic RsaKey backs the returned HostKeyEventArgs for the rest of the test; it holds no unmanaged resource and is reclaimed by the GC once the test completes.")]
	private static HostKeyEventArgs CreateHostKeyEventArgs()
	{
		using RSA rsa = RSA.Create(2048);
		RsaKey rsaKey = new(rsa.ExportRSAPrivateKey());
		KeyHostAlgorithm algorithm = new("ssh-rsa", rsaKey);
		return new HostKeyEventArgs(algorithm);
	}

	private static SshOptions CreateOptions(SshHostKeyVerificationMode mode) => new()
	{
		Host = HOST,
		Username = "deploy",
		Password = "secret",
		HostKeyVerification = mode,
	};

	/// <summary>
	/// Verifies that <see cref="SshHostKeyVerificationMode.AcceptAny"/> trusts any presented host key and still records its fingerprint.
	/// </summary>
	[Fact]
	public void OnHostKeyReceived_AcceptAnyMode_TrustsKeyAndRecordsFingerprint()
	{
		// Arrange
		using SshConnectionContext context = SshConnectionFactory.Create(CreateOptions(SshHostKeyVerificationMode.AcceptAny), null, null);
		HostKeyEventArgs e = CreateHostKeyEventArgs();

		// Act
		context.OnHostKeyReceived(null, e);

		// Assert
		Assert.True(e.CanTrust);
		Assert.Equal(e.FingerPrintSHA256, context.HostKeyFingerprintSha256);
		Assert.Null(context.HostKeyRejectionReason);
	}

	/// <summary>
	/// Verifies that strict mode trusts a host key whose configured fingerprint matches exactly, with no prefix or padding.
	/// </summary>
	[Fact]
	public void OnHostKeyReceived_StrictModeWithBareFingerprint_TrustsKey()
	{
		// Arrange
		HostKeyEventArgs e = CreateHostKeyEventArgs();
		SshOptions options = CreateOptions(SshHostKeyVerificationMode.Strict);
		options.HostKeyFingerprints[HOST] = e.FingerPrintSHA256;
		using SshConnectionContext context = SshConnectionFactory.Create(options, null, null);

		// Act
		context.OnHostKeyReceived(null, e);

		// Assert
		Assert.True(e.CanTrust);
		Assert.Null(context.HostKeyRejectionReason);
	}

	/// <summary>
	/// Verifies that strict mode trusts a host key whose configured fingerprint carries the <c>SHA256:</c> prefix that <c>ssh-keygen -lf</c> emits.
	/// </summary>
	[Fact]
	public void OnHostKeyReceived_StrictModeWithPrefixedFingerprint_TrustsKey()
	{
		// Arrange
		HostKeyEventArgs e = CreateHostKeyEventArgs();
		SshOptions options = CreateOptions(SshHostKeyVerificationMode.Strict);
		options.HostKeyFingerprints[HOST] = "SHA256:" + e.FingerPrintSHA256;
		using SshConnectionContext context = SshConnectionFactory.Create(options, null, null);

		// Act
		context.OnHostKeyReceived(null, e);

		// Assert
		Assert.True(e.CanTrust);
		Assert.Null(context.HostKeyRejectionReason);
	}

	/// <summary>
	/// Verifies that strict mode trusts a host key whose configured fingerprint carries a lowercase prefix and trailing base64 padding.
	/// </summary>
	[Fact]
	public void OnHostKeyReceived_StrictModeWithLowercasePrefixAndPadding_TrustsKey()
	{
		// Arrange
		HostKeyEventArgs e = CreateHostKeyEventArgs();
		SshOptions options = CreateOptions(SshHostKeyVerificationMode.Strict);
		options.HostKeyFingerprints[HOST] = "sha256:" + e.FingerPrintSHA256 + "==";
		using SshConnectionContext context = SshConnectionFactory.Create(options, null, null);

		// Act
		context.OnHostKeyReceived(null, e);

		// Assert
		Assert.True(e.CanTrust);
		Assert.Null(context.HostKeyRejectionReason);
	}

	/// <summary>
	/// Verifies that strict mode rejects a host key whose fingerprint does not match the configured value, and records a diagnostic reason naming the host.
	/// </summary>
	[Fact]
	public void OnHostKeyReceived_StrictModeWithMismatchedFingerprint_RejectsKey()
	{
		// Arrange
		HostKeyEventArgs e = CreateHostKeyEventArgs();
		char lastChar = e.FingerPrintSHA256[^1];
		string wrongFingerprint = e.FingerPrintSHA256[..^1] + (lastChar == 'A' ? 'B' : 'A');
		SshOptions options = CreateOptions(SshHostKeyVerificationMode.Strict);
		options.HostKeyFingerprints[HOST] = wrongFingerprint;
		using SshConnectionContext context = SshConnectionFactory.Create(options, null, null);

		// Act
		context.OnHostKeyReceived(null, e);

		// Assert
		Assert.False(e.CanTrust);
		Assert.NotNull(context.HostKeyRejectionReason);
		Assert.Contains(HOST, context.HostKeyRejectionReason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that <see cref="SshConnectionContext.OnHostKeyReceived"/> throws when the event data is <see langword="null"/>.
	/// </summary>
	[Fact]
	public void OnHostKeyReceived_WithNullEventArgs_ThrowsArgumentNullException()
	{
		// Arrange
		using SshConnectionContext context = SshConnectionFactory.Create(CreateOptions(SshHostKeyVerificationMode.AcceptAny), null, null);

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => context.OnHostKeyReceived(null, null!));
	}
}
