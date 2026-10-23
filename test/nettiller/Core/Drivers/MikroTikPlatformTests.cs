// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the registration and of the description of the <c>mikrotik_routeros</c> platform (MikroTik RouterOS 7 over SSH), reached through <see cref="AllDrivers.Registry"/> only.
/// </summary>
/// <remarks>
/// <para>
/// The description is checked through the registry and through the public members of the driver, and never by the name of a class, so the tests state what the platform is and not how it is built. RouterOS has no
/// configuration mode, no enable mode, no commit and nothing to save: a command takes effect when Enter is pressed (see <see cref="MikroTikScript"/> and the captures in <see cref="MikroTikCaptures"/>, taken from
/// RouterOS 7.23.8 on a Cloud Hosted Router).
/// </para>
/// <para>
/// A negative check (a key that is not registered, a command that is not sent) always follows a positive one in the same test, so that a platform that is missing fails the test and does not pass it.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MikroTikPlatformTests
{
	private const string DEVICE_TYPE = "mikrotik_routeros";

	private const string ROUTEROS_SUFFIX = "+ct512w1000h";

	private const string GUARDED_LINE = "/user add name=operator group=read";

	// The suffix is read by name: the member is the contract of the platform description (a string on the terminal spec, null by default), and the tests compile before it exists.
	private static System.Reflection.PropertyInfo SuffixProperty()
	{
		System.Reflection.PropertyInfo? property = typeof(TerminalSpec).GetProperty("LoginNameSuffix", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
		Assert.True(property is not null, "TerminalSpec has no LoginNameSuffix member.");
		return property;
	}

	private static PlatformDescriptor Platform()
	{
		Assert.True(AllDrivers.Registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform), "The driver registry holds no platform for mikrotik_routeros.");
		return platform;
	}

	#region Registration

	/// <summary>
	/// Verifies that <c>mikrotik_routeros</c> is registered, resolves to its driver class, accepts the login of the transport only, and that there is no key with a protocol suffix or a serial variant.
	/// </summary>
	[Fact]
	public void Registry_MikroTikKey_ResolvesTheDriverOverSshOnly()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceDriver plain = registry.Resolve(DEVICE_TYPE);

		// Assert
		Assert.Equal(DEVICE_TYPE, plain.Platform.Name);
		Assert.True(registry.IsSupported(DEVICE_TYPE));
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], plain.Platform.AcceptedLogins);
		Assert.Contains(DEVICE_TYPE, registry.DeviceTypes);
		Assert.DoesNotContain("mikrotik_routeros_ssh", registry.DeviceTypes);
		Assert.DoesNotContain("mikrotik_routeros_telnet", registry.DeviceTypes);
		Assert.DoesNotContain("mikrotik_routeros_serial", registry.DeviceTypes);
		Assert.False(registry.IsSupported("mikrotik_routeros_telnet"));
		Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve("mikrotik_routeros_telnet"));
		Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve("mikrotik_routeros_serial"));
	}

	/// <summary>
	/// Verifies that the platform has no alias: its name is the only key of the family.
	/// </summary>
	[Fact]
	public void Registry_MikroTik_RegistersExactlyTheKeyOfItsName()
	{
		// Arrange
		PlatformDescriptor platform = Platform();

		// Act
		string[] keys = [.. AllDrivers.Registry.DeviceTypes.Where(static key => key.StartsWith("mikrotik", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Empty(platform.Aliases);
		Assert.Equal(["mikrotik_routeros"], keys);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], platform.AcceptedLogins);
	}

	/// <summary>
	/// Verifies that lookups ignore case and surrounding white space and that each resolution creates a new driver.
	/// </summary>
	[Fact]
	public void Registry_MikroTik_IgnoresCaseAndWhitespaceAndCreatesANewDriverEachTime()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceDriver first = registry.Resolve(DEVICE_TYPE);
		DeviceDriver second = registry.Resolve("  MikroTik_RouterOS ");

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(first.GetType(), second.GetType());
	}

	#endregion

	#region Description

	/// <summary>
	/// Verifies that the description is valid, belongs to the RouterOS family of the configuration normalizer, and names the template platform <c>mikrotik_routeros</c> for both keys.
	/// </summary>
	[Fact]
	public void Descriptor_Validated_ReportsNoViolationAndNamesTheRouterOsFamilyAndTemplatePlatform()
	{
		// Arrange
		PlatformDescriptor platform = Platform();
		DeviceDriver driver = AllDrivers.Registry.Resolve(DEVICE_TYPE);

		// Act
		IReadOnlyList<PlatformViolation> violations = platform.Validate();

		// Assert
		Assert.Empty(violations);
		Assert.Equal(ConfigFamilyId.FromName("routeros"), platform.ConfigFamily);
		Assert.Equal("mikrotik_routeros", platform.TemplatePlatform);
		Assert.Equal("mikrotik_routeros", driver.GetTemplatePlatform(DEVICE_TYPE));
	}

	/// <summary>
	/// Verifies that RouterOS has no enable mode, no configuration mode, no candidate, no commit and nothing to save: a command takes effect when Enter is pressed.
	/// </summary>
	[Fact]
	public void Descriptor_RouterOs_HasNoEnableConfigurationCandidateCommitOrSave()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(DEVICE_TYPE);

		// Act
		PlatformDescriptor platform = driver.Platform;

		// Assert
		Assert.False(driver.SupportsEnableMode);
		Assert.False(driver.SupportsConfigMode);
		Assert.False(driver.SupportsCommit);
		Assert.False(driver.RequiresCommitToPersist);
		Assert.False(driver.DiscardsUncommittedOnExit);
		Assert.False(driver.SupportsCandidateDiscard);
		Assert.Null(platform.Enable);
		Assert.Null(platform.Save);
		Assert.True(platform.Commit.Model is CommitModel.None or CommitModel.Immediate);
	}

	/// <summary>
	/// Verifies that the configuration is read with <c>/export</c> alone: the secrets stay hidden (no <c>show-sensitive</c>), RouterOS keeps no separate startup configuration, and the command never pages.
	/// </summary>
	[Fact]
	public void Descriptor_RouterOs_ReadsTheConfigurationWithExportAndHasNoStartupConfiguration()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(DEVICE_TYPE);

		// Act
		string? running = driver.GetConfigCommand(ConfigSource.Running);
		string? startup = driver.GetConfigCommand(ConfigSource.Startup);

		// Assert
		Assert.Equal("/export", running);
		Assert.Null(startup);
	}

	/// <summary>
	/// Verifies that the terminal is not made wide and tall by a setup command: RouterOS ignores the size of the pseudo terminal, so the platform has no paging step and no width step, and the size is the business of the
	/// login name (see <see cref="MikroTikLoginNameTests"/>).
	/// </summary>
	[Fact]
	public void Descriptor_RouterOs_HasNoPagingOrWidthSetupStep()
	{
		// Arrange
		PlatformDescriptor platform = Platform();

		// Act
		SetupStep[] sizing = [.. platform.Setup.Where(static step => step.Role is SetupStepRole.Paging or SetupStepRole.Width)];

		// Assert
		Assert.Empty(sizing);
		Assert.DoesNotContain(platform.Setup, static step => step.Command.Contains("terminal", StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>
	/// Verifies the login-name suffix as a part of the platform description: <see cref="TerminalSpec"/> exposes a string member <c>LoginNameSuffix</c>, null by default, and the terminal spec of RouterOS carries
	/// <c>+ct512w1000h</c> (RouterOS reads the options after the plus sign of the login name: no colours, no terminal detection, 512 columns and 1000 rows; it ignores the size of the pseudo terminal). The session factory
	/// appends it to the account name (see <see cref="MikroTikLoginNameTests"/>).
	/// </summary>
	[Fact]
	public void Descriptor_RouterOs_CarriesTheLoginNameSuffixOnItsTerminalSpec()
	{
		// Arrange
		System.Reflection.PropertyInfo property = SuffixProperty();
		PlatformDescriptor platform = Platform();

		// Act
		object? suffix = property.GetValue(platform.Terminal);
		object? byDefault = property.GetValue(new TerminalSpec());

		// Assert
		Assert.Equal(typeof(string), property.PropertyType);
		Assert.Equal(ROUTEROS_SUFFIX, suffix);
		Assert.Null(byDefault);
	}

	/// <summary>
	/// Verifies that no other registered platform has a login-name suffix, so that every other login is unchanged.
	/// </summary>
	[Fact]
	public void Descriptor_EveryOtherPlatform_HasNoLoginNameSuffix()
	{
		// Arrange
		System.Reflection.PropertyInfo property = SuffixProperty();
		Assert.Equal(ROUTEROS_SUFFIX, property.GetValue(Platform().Terminal));
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		PlatformDescriptor[] others = [.. registry.DeviceTypes.Select(key => registry.TryGetPlatform(key, out PlatformDescriptor? platform) ? platform : null).OfType<PlatformDescriptor>().Where(static platform => platform.Name != DEVICE_TYPE).DistinctBy(static platform => platform.Name)];

		// Assert
		Assert.NotEmpty(others);
		Assert.All(others, platform => Assert.Null(property.GetValue(platform.Terminal)));
	}

	/// <summary>
	/// Verifies the validation of the suffix: a suffix must start with <c>+</c> and hold no white space (the login name is one word of the SSH user field), and the suffix of RouterOS is accepted.
	/// </summary>
	/// <param name="suffix">The suffix.</param>
	/// <param name="valid">Whether the suffix is accepted.</param>
	[Theory]
	[InlineData(ROUTEROS_SUFFIX, true)]
	[InlineData("ct512w1000h", false)]
	[InlineData("+ct512 w1000h", false)]
	[InlineData("+ct512w1000h\t", false)]
	[InlineData("+ct512w1000h\n", false)]
	[InlineData(" +ct512w1000h", false)]
	[InlineData("", false)]
	public void Validate_ALoginNameSuffix_MustStartWithAPlusAndHoldNoWhiteSpace(string suffix, bool valid)
	{
		// Arrange
		System.Reflection.PropertyInfo property = SuffixProperty();
		TerminalSpec spec = new();
		property.SetValue(spec, suffix);
		PlatformDescriptor descriptor = new() { Name = "acme_os", Terminal = spec };

		// Act
		bool rejected = descriptor.Validate().Any(static violation => violation.Path.EndsWith("LoginNameSuffix", StringComparison.Ordinal));

		// Assert
		Assert.Equal(!valid, rejected);
	}

	/// <summary>
	/// Verifies the rule about the error patterns of a platform without a configuration mode: the description keeps no configuration part (a configuration part needs commands to enter and leave a mode and a
	/// mode rule, which RouterOS lacks, and it would make a pattern that is scoped to a configuration line a violation), and, like the Fortinet driver, the driver class of the platform supplies its own
	/// <see cref="DeviceDriver.DefaultErrorPattern"/>: the pattern the base class builds from a description without a configuration part is empty, so a pattern that is not empty can only come from the driver.
	/// </summary>
	[Fact]
	public void Descriptor_RouterOs_KeepsNoConfigSpecAndTheDriverSuppliesTheDefaultErrorPattern()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(DEVICE_TYPE);

		// Act
		string pattern = driver.DefaultErrorPattern;

		// Assert
		Assert.Null(driver.Platform.Config);
		Assert.NotEmpty(pattern);
	}

	/// <summary>
	/// Verifies that every error pattern of the platform carries the evidence it was written from, and that none was written without a capture or a document.
	/// </summary>
	[Fact]
	public void Descriptor_RouterOs_ErrorPatternsComeFromCapturesOrDocumentsOnly()
	{
		// Arrange
		PlatformDescriptor platform = Platform();

		// Act
		PatternOrigin[] origins = [.. platform.ErrorPatterns.Select(static pattern => pattern.Origin)];

		// Assert
		Assert.All(origins, static origin => Assert.True(origin is PatternOrigin.Capture or PatternOrigin.Documentation, "A RouterOS error pattern is written from a capture or from the documentation."));
		Assert.All(platform.ErrorPatterns, static pattern => Assert.False(string.IsNullOrWhiteSpace(pattern.Source)));
	}

	#endregion

	#region Permissions and first login

	/// <summary>
	/// Verifies that the answer to a write the account has no right to fails the send, and that the lines after it are not sent.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheAccountLacksTheRight_FailsTheSend()
	{
		// Arrange
		ManualTimeProvider time = new();
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, time);
		device.ShowOutputs[GUARDED_LINE] = ["not enough permissions (9)"];
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([GUARDED_LINE, "/system identity print"], null, TestSessions.Token));

		// Assert
		Assert.Equal("not enough permissions (9)", failure.MatchedError);
		Assert.DoesNotContain(transport.Writes.Skip(writesAfterOpen), static write => write.Contains("identity", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the same words inside a line of output are not a rejection.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheWordsStandInsideALine_DoesNotFailTheSend()
	{
		// Arrange
		ManualTimeProvider time = new();
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, time);
		device.ShowOutputs[GUARDED_LINE] = ["add comment=\"not enough permissions (9)\" name=br-lab"];

		// Act
		ConfigResult result = await session.SendConfigAsync([GUARDED_LINE], null, TestSessions.Token);

		// Assert
		Assert.False(result.ErrorDetected);
		Assert.Contains("not enough permissions (9)", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the forced password change of a first login ends the open at once as an expired password, and that nothing but the Enter that every open writes is typed.
	/// </summary>
	[Fact]
	public async Task OpenAsync_AtTheForcedPasswordChange_FailsAsAnExpiredPasswordAndTypesNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		_ = transport.On("\r", MikroTikCaptures.FirstLoginAfterLicenceAnswer);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => TestSessions.OpenAsync(DEVICE_TYPE, transport, time));

		// Assert
		Assert.Contains("the password of the account has expired", failure.Message, StringComparison.Ordinal);
		Assert.All(transport.Writes, static write => Assert.True(string.IsNullOrWhiteSpace(write), "Nothing is typed at the password change."));
		Assert.True(time.Elapsed < TimeSpan.FromSeconds(1), $"The open took {time.Elapsed} of fake time.");
	}

	/// <summary>
	/// Verifies that a banner which mentions the password change and is followed by the prompt does not fail the open.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithABannerThatMentionsThePasswordChangeBeforeThePrompt_Opens()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time, "[admin@CHR] > ")
		{
			Responder = static _ => [new ScriptChunk("\r\n[admin@CHR] > ")],
		};
		transport.Emit("Change your password (Ctrl-C to skip) is shown until a password is set.\r\nnew password> is its input line.\r\n[admin@CHR] > ");

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, time);

		// Assert
		Assert.Equal("[admin@CHR]", session.BasePrompt);
	}

	#endregion
}
