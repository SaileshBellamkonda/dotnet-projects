// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The options of the SSH transport: their defaults and the validation that reports every problem at once.
/// </summary>
public sealed class SshOptionsTests
{
	private const string FINGERPRINT = "AbCdEfGhIjKlMnOpQrStUvWxYz0123456789+/AbCdE";

	private static readonly SshOptionsValidator _validator = new();

	[Fact]
	public void Defaults_AreStrict_WithKeepAliveAndAFourChannelBudget()
	{
		SshOptions options = new();

		Assert.Equal(SshHostKeyVerificationMode.Strict, options.HostKeyVerification);
		Assert.Empty(options.HostKeyFingerprints);
		Assert.Null(options.JumpHost);
		Assert.Equal(TimeSpan.FromSeconds(10), options.KeepAliveInterval);
		Assert.True(options.AllowKeyboardInteractive);
		Assert.Equal(4, options.MaxConcurrentChannels);
		Assert.Null(options.ConfigureConnectionIdentity);
		Assert.Null(options.DefaultPort);
		Assert.True(_validator.Validate(null, options).Succeeded);
	}

	/// <summary>
	/// Verifies that the fingerprint format takes the whole text: a line feed after a fingerprint is not part of it.
	/// </summary>
	[Fact]
	public void FingerprintFormat_WithALineFeedAfterTheFingerprint_DoesNotMatch()
	{
		// Arrange
		string fingerprint = new('a', 43);

		// Act
		bool exact = SshOptionsValidator.FingerprintFormat().IsMatch(fingerprint);
		bool withLineFeed = SshOptionsValidator.FingerprintFormat().IsMatch(fingerprint + "\n");

		// Assert
		Assert.True(exact);
		Assert.False(withLineFeed);
	}

	[Fact]
	public void DefaultPortConstant_IsTheSshPort()
	{
		Assert.Equal(22, SshOptions.DEFAULT_PORT);
	}

	[Fact]
	public void JumpHostPort_DefaultsToTheSshPort()
	{
		SshJumpHostOptions jumpHost = new();

		Assert.Equal(SshOptions.DEFAULT_PORT, jumpHost.Port);
	}

	[Theory]
	[InlineData(1, true)]
	[InlineData(22, true)]
	[InlineData(2222, true)]
	[InlineData(65535, true)]
	[InlineData(0, false)]
	[InlineData(-1, false)]
	[InlineData(65536, false)]
	public void DefaultPort_MustBeFromOneTo65535(int port, bool valid)
	{
		SshOptions options = new() { DefaultPort = port };

		ValidateOptionsResult result = _validator.Validate(null, options);

		Assert.Equal(valid, result.Succeeded);
		if (!valid)
		{
			Assert.Contains("DefaultPort", string.Join(' ', result.Failures!), StringComparison.Ordinal);
		}
	}

	[Fact]
	public void DefaultPort_WithoutAValue_IsValid()
	{
		SshOptions options = new() { DefaultPort = null };

		Assert.True(_validator.Validate(null, options).Succeeded);
	}

	[Fact]
	public void HostKeyFingerprints_ForABlankHost_AreRefused()
	{
		SshOptions options = new();
		options.HostKeyFingerprints["  "] = FINGERPRINT;

		ValidateOptionsResult result = _validator.Validate(null, options);

		Assert.True(result.Failed);
		Assert.Contains("blank host name", string.Join(' ', result.Failures!), StringComparison.Ordinal);
	}

	[Fact]
	public void HostKeyFingerprints_AreComparedIgnoringCase()
	{
		SshOptions options = new();
		options.HostKeyFingerprints["Device.Example:22"] = FINGERPRINT;

		Assert.True(options.HostKeyFingerprints.ContainsKey("device.example:22"));
	}

	[Theory]
	[InlineData(FINGERPRINT)]
	[InlineData("SHA256:" + FINGERPRINT)]
	[InlineData("SHA256:" + FINGERPRINT + "=")]
	[InlineData(FINGERPRINT + "," + FINGERPRINT)]
	[InlineData(FINGERPRINT + " ; SHA256:" + FINGERPRINT)]
	public void Fingerprints_InTheAcceptedForms_AreValid(string value)
	{
		SshOptions options = new();
		options.HostKeyFingerprints["device.example:22"] = value;

		Assert.True(_validator.Validate(null, options).Succeeded);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("tooshort")]
	[InlineData(FINGERPRINT + "x")]
	[InlineData(FINGERPRINT + ",tooshort")]
	[InlineData("MD5:aa:bb:cc")]
	public void Fingerprints_InAnyOtherForm_AreRefused(string value)
	{
		ArgumentNullException.ThrowIfNull(value);
		SshOptions options = new();
		options.HostKeyFingerprints["device.example:22"] = value;

		ValidateOptionsResult result = _validator.Validate(null, options);

		Assert.True(result.Failed);
		Assert.Contains("HostKeyFingerprints['device.example:22']", string.Join(' ', result.Failures!), StringComparison.Ordinal);
		Assert.DoesNotContain(value.Trim().Length > 0 ? value.Trim() : "\0", string.Join(' ', result.Failures!), StringComparison.Ordinal);
	}

	[Fact]
	public void EveryProblem_IsReportedAtOnce()
	{
		SshOptions options = new()
		{
			HostKeyVerification = (SshHostKeyVerificationMode)42,
			KeepAliveInterval = TimeSpan.FromSeconds(-1),
			MaxConcurrentChannels = 0,
			DefaultPort = 70000,
			JumpHost = new SshJumpHostOptions { Host = "bastion", Port = 0 },
		};
		options.HostKeyFingerprints["device.example:22"] = "bad";

		ValidateOptionsResult result = _validator.Validate("lab", options);

		Assert.True(result.Failed);
		Assert.True(result.Failures!.Count() >= 7, string.Join(Environment.NewLine, result.Failures!));
		Assert.All(result.Failures!, static failure => Assert.StartsWith("[lab] ", failure, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(1, true)]
	[InlineData(100, true)]
	[InlineData(0, false)]
	[InlineData(101, false)]
	public void ChannelBudget_MustBeFromOneToOneHundred(int budget, bool valid)
	{
		SshOptions options = new() { MaxConcurrentChannels = budget };

		Assert.Equal(valid, _validator.Validate(null, options).Succeeded);
	}

	[Fact]
	public void KeepAlive_Zero_MeansOff_AndIsValid()
	{
		SshOptions options = new() { KeepAliveInterval = TimeSpan.Zero };

		Assert.True(_validator.Validate(null, options).Succeeded);
	}

	[Fact]
	public void JumpHost_WithoutAHost_AndWithoutDetails_IsNoJumpHost()
	{
		SshOptions options = new() { JumpHost = new SshJumpHostOptions() };

		Assert.True(_validator.Validate(null, options).Succeeded);
	}

	[Fact]
	public void JumpHost_Details_WithoutAHost_AreRefused()
	{
		SshOptions options = new() { JumpHost = new SshJumpHostOptions { Username = "ops", Password = "pw" } };

		Assert.True(_validator.Validate(null, options).Failed);
	}

	[Fact]
	public void JumpHost_NeedsAUserAndACredential_AndAPinUnderStrict()
	{
		SshOptions options = new() { JumpHost = new SshJumpHostOptions { Host = "bastion.example", Port = 22 } };

		ValidateOptionsResult result = _validator.Validate(null, options);

		Assert.True(result.Failed);
		string failures = string.Join(' ', result.Failures!);
		Assert.Contains("JumpHost.Username", failures, StringComparison.Ordinal);
		Assert.Contains("Password, PrivateKey, or PrivateKeyPath", failures, StringComparison.Ordinal);
		Assert.Contains("bastion.example:22", failures, StringComparison.Ordinal);
	}

	[Fact]
	public void JumpHost_ThatIsComplete_IsValid()
	{
		SshOptions options = new() { JumpHost = new SshJumpHostOptions { Host = "bastion.example", Username = "ops", Password = "pw" } };
		options.HostKeyFingerprints["bastion.example"] = FINGERPRINT;

		Assert.True(_validator.Validate(null, options).Succeeded);
	}

	[Fact]
	public void JumpHost_PassphraseWithoutAKey_IsRefused()
	{
		SshOptions options = new()
		{
			HostKeyVerification = SshHostKeyVerificationMode.AcceptAny,
			JumpHost = new SshJumpHostOptions { Host = "bastion.example", Username = "ops", Password = "pw", PrivateKeyPassphrase = "phrase" },
		};

		ValidateOptionsResult result = _validator.Validate(null, options);

		Assert.True(result.Failed);
		Assert.Contains("PrivateKeyPassphrase", string.Join(' ', result.Failures!), StringComparison.Ordinal);
	}

	[Fact]
	public void Validate_RefusesNullOptions() => Assert.True(_validator.Validate(null, null!).Failed);
}
