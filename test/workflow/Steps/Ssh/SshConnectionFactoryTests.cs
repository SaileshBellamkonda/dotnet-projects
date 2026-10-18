// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Tests <see cref="SshConnectionFactory.Create"/> and <see cref="SshConnectionFactory.MergeTarget"/> — pure,
/// hermetic logic that needs no live network connection or dependency-injection container.
/// </summary>
public sealed class SshConnectionFactoryTests
{
	private static SshOptions ValidOptions() => new()
	{
		Host = "example.test",
		Port = 2222,
		Username = "deploy",
		Password = "secret",
		HostKeyVerification = SshHostKeyVerificationMode.AcceptAny,
	};

	#region MergeTarget

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void MergeTarget_NoOverride_ReturnsConfiguredTarget()
	{
		// Arrange
		SshOptions options = ValidOptions();

		// Act
		(string? host, int port) = SshConnectionFactory.MergeTarget(options, overrides: null);

		// Assert
		Assert.Equal("example.test", host);
		Assert.Equal(2222, port);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void MergeTarget_HostAndPortOverride_ReturnsOverrideTarget()
	{
		// Arrange
		SshOptions options = ValidOptions();
		SshConnectionOverrideV1 overrides = new("other.test", 22);

		// Act
		(string? host, int port) = SshConnectionFactory.MergeTarget(options, overrides);

		// Assert
		Assert.Equal("other.test", host);
		Assert.Equal(22, port);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void MergeTarget_PortOverrideZero_IsHonoredNotTreatedAsUnset()
	{
		// Arrange
		SshOptions options = ValidOptions();
		SshConnectionOverrideV1 overrides = new(Port: 0);

		// Act
		(_, int port) = SshConnectionFactory.MergeTarget(options, overrides);

		// Assert
		Assert.Equal(0, port);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void MergeTarget_NullOptions_ThrowsArgumentNullException()
		=> Assert.Throws<ArgumentNullException>(() => SshConnectionFactory.MergeTarget(null!, overrides: null));

	#endregion

	#region Create — argument/override policy

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_NullOptions_ThrowsArgumentNullException()
		=> Assert.Throws<ArgumentNullException>(() => SshConnectionFactory.Create(null!, overrides: null, logger: null));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_HostOverrideWhileDisallowed_ThrowsStepFailureException()
	{
		// Arrange
		SshOptions options = ValidOptions();
		options.AllowRequestConnectionOverride = false;

		// Act & Assert
		Assert.Throws<StepFailureException>(() =>
			SshConnectionFactory.Create(options, new SshConnectionOverrideV1(Host: "other.test"), logger: null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_PortOnlyOverrideWhileDisallowed_ThrowsStepFailureException()
	{
		// Arrange
		SshOptions options = ValidOptions();
		options.AllowRequestConnectionOverride = false;

		// Act & Assert
		Assert.Throws<StepFailureException>(() =>
			SshConnectionFactory.Create(options, new SshConnectionOverrideV1(Port: 2200), logger: null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Options_ByDefault_DisallowRequestConnectionOverride()
		=> Assert.False(new SshOptions().AllowRequestConnectionOverride);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_HostOverrideWithDefaultOptions_ThrowsStepFailureException()
	{
		// Arrange
		SshOptions options = ValidOptions();

		// Act & Assert
		Assert.Throws<StepFailureException>(() =>
			SshConnectionFactory.Create(options, new SshConnectionOverrideV1(Host: "other.test"), logger: null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_OverrideAllowed_UsesOverrideTarget()
	{
		// Arrange
		SshOptions options = ValidOptions();
		options.AllowRequestConnectionOverride = true;

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, new SshConnectionOverrideV1("other.test", 22), logger: null);

		// Assert
		Assert.Equal("other.test", context.Host);
		Assert.Equal(22, context.Port);
	}

	#endregion

	#region Create — validation errors

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_BlankHost_ThrowsStepFailureException(string? host)
	{
		// Arrange
		SshOptions options = ValidOptions();
		options.Host = host;

		// Act & Assert
		Assert.Throws<StepFailureException>(() => SshConnectionFactory.Create(options, overrides: null, logger: null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_BlankUsername_ThrowsStepFailureException()
	{
		// Arrange
		SshOptions options = ValidOptions();
		options.Username = null;

		// Act & Assert
		Assert.Throws<StepFailureException>(() => SshConnectionFactory.Create(options, overrides: null, logger: null));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(65536)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_PortOutOfRange_ThrowsStepFailureException(int port)
	{
		// Arrange
		SshOptions options = ValidOptions();
		options.Port = port;

		// Act & Assert
		Assert.Throws<StepFailureException>(() => SshConnectionFactory.Create(options, overrides: null, logger: null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_StrictModeNoFingerprint_NamesTheExactConfigurationKey()
	{
		// Arrange
		SshOptions options = ValidOptions();
		options.HostKeyVerification = SshHostKeyVerificationMode.Strict;

		// Act & Assert
		StepFailureException exception = Assert.Throws<StepFailureException>(() =>
			SshConnectionFactory.Create(options, overrides: null, logger: null));
		Assert.Contains("SshOptions:HostKeyFingerprints:example.test", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_StrictModeWithFingerprint_Succeeds()
	{
		// Arrange
		SshOptions options = ValidOptions();
		options.HostKeyVerification = SshHostKeyVerificationMode.Strict;
		options.HostKeyFingerprints["example.test"] = "SHA256:abc123";

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, overrides: null, logger: null);

		// Assert
		Assert.Equal("example.test", context.Host);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_NoCredentials_NamesBothPrivateKeyAndPassword()
	{
		// Arrange
		SshOptions options = ValidOptions();
		options.Password = null;

		// Act & Assert
		StepFailureException exception = Assert.Throws<StepFailureException>(() =>
			SshConnectionFactory.Create(options, overrides: null, logger: null));
		Assert.Contains("PrivateKey", exception.Message, StringComparison.Ordinal);
		Assert.Contains("Password", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_InvalidPrivateKeyContent_NamesTheFailureWithoutEchoingKeyText()
	{
		// Arrange
		SshOptions options = ValidOptions();
		options.Password = null;
		options.PrivateKey = "-----BEGIN OPENSSH PRIVATE KEY-----\nnot a real key\n-----END OPENSSH PRIVATE KEY-----";

		// Act & Assert
		StepFailureException exception = Assert.Throws<StepFailureException>(() =>
			SshConnectionFactory.Create(options, overrides: null, logger: null));
		Assert.DoesNotContain("not a real key", exception.Message, StringComparison.Ordinal);
		Assert.NotNull(exception.InnerException);
	}

	#endregion

	#region Create — authentication method composition

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_PrivateKeyOnly_ProducesSinglePrivateKeyAuthenticationMethod()
	{
		// Arrange
		using RSA rsa = RSA.Create(2048);
		SshOptions options = ValidOptions();
		options.Password = null;
		options.PrivateKey = rsa.ExportRSAPrivateKeyPem();

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, overrides: null, logger: null);

		// Assert
		AuthenticationMethod method = Assert.Single(context.ConnectionInfo.AuthenticationMethods);
		Assert.IsType<PrivateKeyAuthenticationMethod>(method);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_PrivateKeyAndPassword_ProducesThreeMethodsInOrder()
	{
		// Arrange
		using RSA rsa = RSA.Create(2048);
		SshOptions options = ValidOptions();
		options.PrivateKey = rsa.ExportRSAPrivateKeyPem();

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, overrides: null, logger: null);

		// Assert
		IList<AuthenticationMethod> methods = context.ConnectionInfo.AuthenticationMethods;
		Assert.Equal(3, methods.Count);
		Assert.IsType<PrivateKeyAuthenticationMethod>(methods[0]);
		Assert.IsType<PasswordAuthenticationMethod>(methods[1]);
		Assert.IsType<KeyboardInteractiveAuthenticationMethod>(methods[2]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_PasswordWithKeyboardInteractiveAllowed_ProducesTwoMethods()
	{
		// Arrange
		SshOptions options = ValidOptions();

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, overrides: null, logger: null);

		// Assert
		Assert.Equal(2, context.ConnectionInfo.AuthenticationMethods.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_PasswordWithKeyboardInteractiveDisallowed_ProducesOneMethod()
	{
		// Arrange
		SshOptions options = ValidOptions();
		options.AllowKeyboardInteractive = false;

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, overrides: null, logger: null);

		// Assert
		AuthenticationMethod method = Assert.Single(context.ConnectionInfo.AuthenticationMethods);
		Assert.IsType<PasswordAuthenticationMethod>(method);
	}

	#endregion

	#region Create — ConnectionInfo construction

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_SetsConnectionTimeoutFromOptions()
	{
		// Arrange
		SshOptions options = ValidOptions();
		options.ConnectionTimeout = TimeSpan.FromSeconds(42);

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, overrides: null, logger: null);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(42), context.ConnectionInfo.Timeout);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Create_ConfigureConnectionInfo_RunsLastAndOverridesTimeout()
	{
		// Arrange
		SshOptions options = ValidOptions();
		options.ConnectionTimeout = TimeSpan.FromSeconds(42);
		options.ConfigureConnectionInfo = info => info.Timeout = TimeSpan.FromSeconds(99);

		// Act
		using SshConnectionContext context = SshConnectionFactory.Create(options, overrides: null, logger: null);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(99), context.ConnectionInfo.Timeout);
	}

	#endregion

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Dispose_CalledTwice_IsIdempotent()
	{
		// Arrange
		SshOptions options = ValidOptions();
		SshConnectionContext context = SshConnectionFactory.Create(options, overrides: null, logger: null);

		// Act
		context.Dispose();

		// Assert
		Assert.Null(Record.Exception(context.Dispose));
	}
}
