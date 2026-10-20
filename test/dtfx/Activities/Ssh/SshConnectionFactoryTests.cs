// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Unit tests for <see cref="SshConnectionFactory"/>.
/// </summary>
/// <remarks>
/// Covers only the hermetic surface: merging, validation, and authentication-method construction never open a
/// socket. Command execution and SFTP transfer logic run against a live <see cref="SshCommand"/> /
/// <see cref="SftpClient"/> (SSH.NET types with no public, fakeable constructors) and are not covered by this project, which
/// reaches no SSH server. What is registered, and under which names, is in <see cref="SshActivitiesRegistrationTests"/>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshConnectionFactoryTests
{
	private const string HOST = "ssh.example.com";
	private const string USERNAME = "deploy";

	private static SshOptions CreateOptions(Action<SshOptions>? configure = null)
	{
		SshOptions options = new()
		{
			Host = HOST,
			Port = 22,
			Username = USERNAME,
			Password = "correct-horse-battery-staple",
			HostKeyVerification = SshHostKeyVerificationMode.AcceptAny,
		};
		configure?.Invoke(options);
		return options;
	}

	#region MergeTarget

	/// <summary>
	/// Verifies that <see cref="SshConnectionFactory.MergeTarget"/> returns the configured host and port when no override is supplied.
	/// </summary>
	[Fact]
	public void MergeTarget_WithNoOverride_ReturnsConfiguredHostAndPort()
	{
		// Arrange
		SshOptions options = CreateOptions();

		// Act
		(string? host, int port) = SshConnectionFactory.MergeTarget(options, null);

		// Assert
		Assert.Equal(HOST, host);
		Assert.Equal(22, port);
	}

	/// <summary>
	/// Verifies that <see cref="SshConnectionFactory.MergeTarget"/> prefers the override's host and port when supplied.
	/// </summary>
	[Fact]
	public void MergeTarget_WithOverrideHostAndPort_ReturnsOverrideValues()
	{
		// Arrange
		SshOptions options = CreateOptions();
		SshConnectionOverrideV1 overrides = new("other.example.com", 2222);

		// Act
		(string? host, int port) = SshConnectionFactory.MergeTarget(options, overrides);

		// Assert
		Assert.Equal("other.example.com", host);
		Assert.Equal(2222, port);
	}

	/// <summary>
	/// Verifies that an override port of zero is honored rather than treated as unset, since
	/// <see cref="SshConnectionOverrideV1.Port"/> is nullable and zero is a distinct valid override value.
	/// </summary>
	[Fact]
	public void MergeTarget_WithOverridePortZero_UsesZeroNotConfiguredPort()
	{
		// Arrange
		SshOptions options = CreateOptions();
		SshConnectionOverrideV1 overrides = new(Port: 0);

		// Act
		(_, int port) = SshConnectionFactory.MergeTarget(options, overrides);

		// Assert
		Assert.Equal(0, port);
	}

	/// <summary>
	/// Verifies that <see cref="SshConnectionFactory.MergeTarget"/> throws when <c>options</c> is <see langword="null"/>.
	/// </summary>
	[Fact]
	public void MergeTarget_WithNullOptions_ThrowsArgumentNullException()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => SshConnectionFactory.MergeTarget(null!, null));
	}

	#endregion

	#region Create - argument and override policy

	/// <summary>
	/// Verifies that <see cref="SshConnectionFactory.Create"/> throws when <c>options</c> is <see langword="null"/>.
	/// </summary>
	[Fact]
	public void Create_WithNullOptions_ThrowsArgumentNullException()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => SshConnectionFactory.Create(null!, null, null));
	}

	/// <summary>
	/// Verifies that a supplied connection override is rejected when <see cref="SshOptions.AllowRequestConnectionOverride"/> is <see langword="false"/>.
	/// </summary>
	[Fact]
	public void Create_WithHostOverrideWhileDisabled_ThrowsDurableTaskFailureException()
	{
		// Arrange
		SshOptions options = CreateOptions(o => o.AllowRequestConnectionOverride = false);
		SshConnectionOverrideV1 overrides = new(Host: "other.example.com");

		// Act & Assert
		DurableTaskFailureException exception = Assert.Throws<DurableTaskFailureException>(
			() => SshConnectionFactory.Create(options, overrides, null));
		Assert.Contains("AllowRequestConnectionOverride", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a port-only override is also rejected when overrides are disabled, not just a host override.
	/// </summary>
	[Fact]
	public void Create_WithPortOnlyOverrideWhileDisabled_ThrowsDurableTaskFailureException()
	{
		// Arrange
		SshOptions options = CreateOptions(o => o.AllowRequestConnectionOverride = false);
		SshConnectionOverrideV1 overrides = new(Port: 2222);

		// Act & Assert
		Assert.Throws<DurableTaskFailureException>(() => SshConnectionFactory.Create(options, overrides, null));
	}

	/// <summary>
	/// Verifies that <see cref="SshOptions.AllowRequestConnectionOverride"/> is <see langword="false"/> by default.
	/// </summary>
	[Fact]
	public void Options_ByDefault_DisallowRequestConnectionOverride()
	{
		// Act & Assert
		Assert.False(new SshOptions().AllowRequestConnectionOverride);
	}

	/// <summary>
	/// Verifies that a request naming another host is refused when the options keep their default.
	/// </summary>
	[Fact]
	public void Create_WithHostOverrideAndDefaultOptions_ThrowsDurableTaskFailureException()
	{
		// Arrange
		SshOptions options = CreateOptions();
		SshConnectionOverrideV1 overrides = new(Host: "other.example.com");

		// Act & Assert
		DurableTaskFailureException exception = Assert.Throws<DurableTaskFailureException>(
			() => SshConnectionFactory.Create(options, overrides, null));
		Assert.Contains("AllowRequestConnectionOverride", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that overrides are accepted and used when <see cref="SshOptions.AllowRequestConnectionOverride"/> is <see langword="true"/>.
	/// </summary>
	[Fact]
	public void Create_WithOverrideAllowed_UsesOverrideTarget()
	{
		// Arrange
		SshOptions options = CreateOptions(o => o.AllowRequestConnectionOverride = true);
		SshConnectionOverrideV1 overrides = new("other.example.com", 2222);

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, overrides, null);

		// Assert
		Assert.Equal("other.example.com", context.Host);
		Assert.Equal(2222, context.Port);
	}

	#endregion

	#region Create - validation errors

	/// <summary>
	/// Verifies that a blank merged host is rejected with a message naming the configuration option to set.
	/// </summary>
	/// <param name="host">The blank host value under test.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void Create_WithBlankHost_ThrowsDurableTaskFailureException(string? host)
	{
		// Arrange
		SshOptions options = CreateOptions(o => o.Host = host);

		// Act & Assert
		DurableTaskFailureException exception = Assert.Throws<DurableTaskFailureException>(
			() => SshConnectionFactory.Create(options, null, null));
		Assert.Contains("SshOptions.Host", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a blank configured username is rejected. There is no override path that could supply one instead.
	/// </summary>
	[Fact]
	public void Create_WithBlankUsername_ThrowsDurableTaskFailureException()
	{
		// Arrange
		SshOptions options = CreateOptions(o => o.Username = null);

		// Act & Assert
		DurableTaskFailureException exception = Assert.Throws<DurableTaskFailureException>(
			() => SshConnectionFactory.Create(options, null, null));
		Assert.Contains("SshOptions.Username", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a merged port outside the valid TCP range is rejected.
	/// </summary>
	/// <param name="port">The out-of-range port value under test.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(65536)]
	public void Create_WithPortOutOfRange_ThrowsDurableTaskFailureException(int port)
	{
		// Arrange
		SshOptions options = CreateOptions(o => o.Port = port);

		// Act & Assert
		DurableTaskFailureException exception = Assert.Throws<DurableTaskFailureException>(
			() => SshConnectionFactory.Create(options, null, null));
		Assert.Contains("out of range", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that strict host key verification with no configured fingerprint for the merged host is rejected before any authentication method is built.
	/// </summary>
	[Fact]
	public void Create_StrictModeWithNoFingerprintForHost_ThrowsDurableTaskFailureException()
	{
		// Arrange
		SshOptions options = CreateOptions(o => o.HostKeyVerification = SshHostKeyVerificationMode.Strict);

		// Act & Assert
		DurableTaskFailureException exception = Assert.Throws<DurableTaskFailureException>(
			() => SshConnectionFactory.Create(options, null, null));
		Assert.Contains($"SshOptions:HostKeyFingerprints:{HOST}", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that strict host key verification succeeds in building a connection when a fingerprint entry exists for the merged host.
	/// </summary>
	[Fact]
	public void Create_StrictModeWithFingerprintForHost_Succeeds()
	{
		// Arrange
		SshOptions options = CreateOptions(o =>
		{
			o.HostKeyVerification = SshHostKeyVerificationMode.Strict;
			o.HostKeyFingerprints[HOST] = "SHA256:abcdefghijklmnopqrstuvwxyz0123456789ABCDEF=";
		});

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, null, null);

		// Assert
		Assert.Equal(HOST, context.Host);
	}

	/// <summary>
	/// Verifies that a missing credential configuration produces a message naming every credential option.
	/// </summary>
	[Fact]
	public void Create_WithNoCredentialsConfigured_ThrowsDurableTaskFailureException()
	{
		// Arrange
		SshOptions options = CreateOptions(o => o.Password = null);

		// Act & Assert
		DurableTaskFailureException exception = Assert.Throws<DurableTaskFailureException>(
			() => SshConnectionFactory.Create(options, null, null));
		Assert.Contains("PrivateKey", exception.Message, StringComparison.Ordinal);
		Assert.Contains("Password", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a private key that fails to parse is reported without echoing SSH.NET's inner exception message, which can include raw key bytes.
	/// </summary>
	[Fact]
	public void Create_WithInvalidPrivateKeyContent_ThrowsWithoutEchoingInnerMessage()
	{
		// Arrange
		const string garbageKey = "-----BEGIN OPENSSH PRIVATE KEY-----\nnot-a-real-key\n-----END OPENSSH PRIVATE KEY-----";
		SshOptions options = CreateOptions(o =>
		{
			o.Password = null;
			o.PrivateKey = garbageKey;
		});

		// Act & Assert
		DurableTaskFailureException exception = Assert.Throws<DurableTaskFailureException>(
			() => SshConnectionFactory.Create(options, null, null));
		Assert.Contains("Failed to load the configured SSH private key", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("not-a-real-key", exception.Message, StringComparison.Ordinal);
		Assert.NotNull(exception.InnerException);
	}

	#endregion

	#region Create - authentication method composition

	/// <summary>
	/// Verifies that a genuine PEM private key is accepted and produces a single private-key authentication method.
	/// </summary>
	[Fact]
	public void Create_WithGenuinePrivateKeyPem_AddsPrivateKeyAuthenticationMethod()
	{
		// Arrange
		using RSA rsa = RSA.Create(2048);
		SshOptions options = CreateOptions(o =>
		{
			o.Password = null;
			o.PrivateKey = rsa.ExportRSAPrivateKeyPem();
		});

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, null, null);

		// Assert
		Assert.Single(context.ConnectionInfo.AuthenticationMethods);
		Assert.IsType<PrivateKeyAuthenticationMethod>(context.ConnectionInfo.AuthenticationMethods[0]);
	}

	/// <summary>
	/// Verifies that private key, password and keyboard-interactive authentication methods are added in that order when all three are eligible.
	/// </summary>
	[Fact]
	public void Create_WithPrivateKeyAndPassword_OrdersPrivateKeyFirst()
	{
		// Arrange
		using RSA rsa = RSA.Create(2048);
		SshOptions options = CreateOptions(o => o.PrivateKey = rsa.ExportRSAPrivateKeyPem());

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, null, null);

		// Assert
		IList<AuthenticationMethod> methods = context.ConnectionInfo.AuthenticationMethods;
		Assert.Equal(3, methods.Count);
		Assert.IsType<PrivateKeyAuthenticationMethod>(methods[0]);
		Assert.IsType<PasswordAuthenticationMethod>(methods[1]);
		Assert.IsType<KeyboardInteractiveAuthenticationMethod>(methods[2]);
	}

	/// <summary>
	/// Verifies that keyboard-interactive authentication is added alongside password authentication when allowed.
	/// </summary>
	[Fact]
	public void Create_WithPasswordAndKeyboardInteractiveAllowed_AddsBothMethods()
	{
		// Arrange
		SshOptions options = CreateOptions(o => o.AllowKeyboardInteractive = true);

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, null, null);

		// Assert
		IList<AuthenticationMethod> methods = context.ConnectionInfo.AuthenticationMethods;
		Assert.Equal(2, methods.Count);
		Assert.IsType<PasswordAuthenticationMethod>(methods[0]);
		Assert.IsType<KeyboardInteractiveAuthenticationMethod>(methods[1]);
	}

	/// <summary>
	/// Verifies that keyboard-interactive authentication is omitted when disallowed, even though a password is configured.
	/// </summary>
	[Fact]
	public void Create_WithPasswordAndKeyboardInteractiveDisallowed_AddsOnlyPasswordMethod()
	{
		// Arrange
		SshOptions options = CreateOptions(o => o.AllowKeyboardInteractive = false);

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, null, null);

		// Assert
		Assert.Single(context.ConnectionInfo.AuthenticationMethods);
		Assert.IsType<PasswordAuthenticationMethod>(context.ConnectionInfo.AuthenticationMethods[0]);
	}

	#endregion

	#region Create - ConnectionInfo construction

	/// <summary>
	/// Verifies that the returned <see cref="Renci.SshNet.ConnectionInfo"/> uses <see cref="SshOptions.ConnectionTimeout"/>.
	/// </summary>
	[Fact]
	public void Create_SetsConnectionInfoTimeoutFromOptions()
	{
		// Arrange
		TimeSpan expected = TimeSpan.FromSeconds(42);
		SshOptions options = CreateOptions(o => o.ConnectionTimeout = expected);

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, null, null);

		// Assert
		Assert.Equal(expected, context.ConnectionInfo.Timeout);
	}

	/// <summary>
	/// Verifies that <see cref="SshOptions.ConfigureConnectionInfo"/> runs last and can override any prior setting, including the timeout.
	/// </summary>
	[Fact]
	public void Create_ConfigureConnectionInfoRunsLast_OverridesTimeout()
	{
		// Arrange
		TimeSpan overridden = TimeSpan.FromMinutes(9);
		SshOptions options = CreateOptions(o =>
		{
			o.ConnectionTimeout = TimeSpan.FromSeconds(1);
			o.ConfigureConnectionInfo = info => info.Timeout = overridden;
		});

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, null, null);

		// Assert
		Assert.Equal(overridden, context.ConnectionInfo.Timeout);
	}

	#endregion

	/// <summary>
	/// Verifies that <see cref="SshConnectionContext.Dispose"/> can be called more than once without throwing.
	/// </summary>
	[Fact]
	public void Create_ReturnedContext_DisposeIsIdempotent()
	{
		// Arrange
		SshConnectionContext context = SshConnectionFactory.Create(CreateOptions(), null, null);

		// Act
		context.Dispose();
		Exception? exception = Record.Exception(context.Dispose);

		// Assert
		Assert.Null(exception);
	}
}
