// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class ReplayTransportTests
{
	private static DeviceTransportRequest Request(string host = Hosts.DEVICE_HOST, TimeProvider? time = null, bool openShell = true, int limit = 1000, string? password = null) => new()
	{
		Host = host,
		Port = 22,
		DeviceType = "generic",
		Password = password,
		TimeProvider = time ?? TimeProvider.System,
		OpenShell = openShell,
		MaxBufferedOutputLength = limit,
	};

	private static IDeviceTransportFactory FactoryOf(ServiceProvider provider) => Assert.Single(provider.GetServices<IDeviceTransportFactory>());

	#region The directory of recordings

	/// <summary>
	/// Verifies that the directory refuses an argument that is not valid with an exception that names it, the host first, then the recording, then the mode.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="recordingIsNull">Whether the recording is <see langword="null"/>.</param>
	/// <param name="mode">The mode.</param>
	/// <param name="expectedType">The expected exception type.</param>
	/// <param name="expectedName">The expected parameter name.</param>
	[Theory]
	[InlineData(null, false, 0, typeof(ArgumentNullException), "host")]
	[InlineData("", false, 0, typeof(ArgumentException), "host")]
	[InlineData("  ", false, 0, typeof(ArgumentException), "host")]
	[InlineData("lab1", true, 0, typeof(ArgumentNullException), "recording")]
	[InlineData(null, true, 9, typeof(ArgumentNullException), "host")]
	[InlineData("lab1", true, 9, typeof(ArgumentNullException), "recording")]
	[InlineData("lab1", false, 3, typeof(ArgumentOutOfRangeException), "mode")]
	[InlineData("lab1", false, -1, typeof(ArgumentOutOfRangeException), "mode")]
	public void Set_WithAnInvalidArgument_Throws(string? host, bool recordingIsNull, int mode, Type expectedType, string expectedName)
	{
		// Arrange
		ReplayRecordings recordings = new();
		SessionRecording? recording = recordingIsNull ? null : Recording([W(10, "a\n")]);

		// Act
		ArgumentException failure = Assert.ThrowsAny<ArgumentException>(() => recordings.Set(host!, recording!, (ReplayMode)mode));

		// Assert
		Assert.IsType(expectedType, failure);
		Assert.Equal(expectedName, failure.ParamName);
	}

	/// <summary>
	/// Verifies that the directory checks a recording when it is set, with the same refusals as the transport, and stays as it was when it refuses one: a recording that was set before for the host is still the one that a connection replays.
	/// </summary>
	/// <param name="key">The name of the recording that is refused.</param>
	/// <param name="expected">The expected message.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("empty", EMPTY)]
	[InlineData("unknown-kind", NOT_CLI)]
	[InlineData("truncated", TRUNCATED)]
	[InlineData("cut-read", CUT)]
	[InlineData("after-close-read", AFTER_CLOSE)]
	[InlineData("late-read", OFFSET)]
	[InlineData("early-read", OFFSET)]
	public async Task Set_WithARecordingThatCannotBeReplayed_RefusesItAndLeavesTheDirectoryAsItWas(string key, string expected)
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host.UseReplayProtocol(), withManualClock: true);
		ReplayRecordings recordings = provider.GetRequiredService<ReplayRecordings>();
		recordings.Set(Hosts.DEVICE_HOST, Recording([R(0, "kept")]), ReplayMode.Strict);

		// Act
		InvalidDataException refusal = Assert.Throws<InvalidDataException>(() => recordings.Set(Hosts.DEVICE_HOST, RefusedRecording(key), ReplayMode.Strict));
		await using IDeviceTransport transport = await FactoryOf(provider).CreateAsync(Request(time: _time), Ct);

		// Assert
		Assert.Equal(expected, refusal.Message);
		Assert.Equal("kept", transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies that a recording that is set for a host that already has one replaces it, and that hosts are compared without regard to case.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Set_ForAHostThatHasARecording_ReplacesItWhateverTheCaseOfTheHost()
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host.UseReplayProtocol());
		ReplayRecordings recordings = provider.GetRequiredService<ReplayRecordings>();
		recordings.Set("Lab1.Example.Test", Recording([R(0, "first")]), ReplayMode.Strict);
		recordings.Set("lab1.example.test", Recording([R(0, "second")]), ReplayMode.Strict);

		// Act
		await using IDeviceTransport transport = await FactoryOf(provider).CreateAsync(Request("LAB1.EXAMPLE.TEST", _time), Ct);

		// Assert
		Assert.Equal("second", transport.ReadAvailable());
	}

	#endregion

	#region The factory

	/// <summary>
	/// Verifies that a connection to a host that has no recording is refused with a fixed message that names no host, and that the recording of another host is not used for it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CreateAsync_ForAHostWithoutARecording_IsRefusedWithAFixedMessage()
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host.UseReplayProtocol());
		provider.GetRequiredService<ReplayRecordings>().Set("other.example.test", Recording([R(0, "banner")]), ReplayMode.Strict);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await FactoryOf(provider).CreateAsync(Request(time: _time), Ct));

		// Assert
		Assert.Equal(NO_RECORDING, refusal.Message);
	}

	/// <summary>
	/// Verifies that a connection whose clock is not a manual clock is refused with a fixed message, also for a host that has a recording, and that a connection that asks for no shell is refused likewise, each before a transport is created.
	/// </summary>
	/// <param name="case">Which refusal: <c>clock</c> or <c>shell</c>.</param>
	/// <param name="expected">The expected message.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("clock", NO_MANUAL_CLOCK)]
	[InlineData("shell", NO_SHELL)]
	public async Task CreateAsync_WithAnotherClockOrNoShell_IsRefusedWithAFixedMessage(string @case, string expected)
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host.UseReplayProtocol());
		provider.GetRequiredService<ReplayRecordings>().Set(Hosts.DEVICE_HOST, Recording([R(0, "banner")]), ReplayMode.Strict);
		DeviceTransportRequest request = @case == "clock" ? Request(time: TimeProvider.System) : Request(time: _time, openShell: false);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await FactoryOf(provider).CreateAsync(request, Ct));

		// Assert
		Assert.Equal(expected, refusal.Message);
	}

	/// <summary>
	/// Verifies that a request without a shell is refused first when it also has another clock, and that both are refused before the directory is asked about the host.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CreateAsync_WithNoShellAndAnotherClockAndNoRecording_ReportsTheShellFirst()
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host.UseReplayProtocol());

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await FactoryOf(provider).CreateAsync(Request(time: TimeProvider.System, openShell: false), Ct));
		DeviceUnsupportedException clock = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await FactoryOf(provider).CreateAsync(Request(time: TimeProvider.System), Ct));

		// Assert
		Assert.Equal(NO_SHELL, refusal.Message);
		Assert.Equal(NO_MANUAL_CLOCK, clock.Message);
	}

	/// <summary>
	/// Verifies that the factory refuses a <see langword="null"/> request with an exception that names it, and a token that is cancelled with a cancelled task, before it looks at the request.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CreateAsync_WithANullRequestOrACancelledToken_FailsBeforeLookingAtTheRequest()
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host.UseReplayProtocol());
		IDeviceTransportFactory factory = FactoryOf(provider);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act
		ArgumentNullException failure = await Assert.ThrowsAsync<ArgumentNullException>(async () => await factory.CreateAsync(null!, Ct));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await factory.CreateAsync(Request(openShell: false), cancelled.Token));

		// Assert
		Assert.Equal("request", failure.ParamName);
	}

	/// <summary>
	/// Verifies that a connection replays the recording of its host in the mode it was set with, from the start, on the clock of the request, with the limit of the request: two connections to one host are independent, a strict recording refuses what it does not expect with the mode in the exception, and a read longer than the limit fails.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CreateAsync_ForAHostWithARecording_ReplaysItFromTheStartOnEveryConnection()
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host.UseReplayProtocol());
		provider.GetRequiredService<ReplayRecordings>().Set(Hosts.DEVICE_HOST, Recording([R(0, "banner"), W(10, "a\n"), R(20, "A\n")]), ReplayMode.Strict);
		provider.GetRequiredService<ReplayRecordings>().Set("long.example.test", Recording([R(0, "0123456789")]), ReplayMode.Fuzzy);
		IDeviceTransportFactory factory = FactoryOf(provider);

		// Act
		await using IDeviceTransport first = await factory.CreateAsync(Request(time: _time), Ct);
		await using IDeviceTransport second = await factory.CreateAsync(Request(time: _time), Ct);
		await using IDeviceTransport tight = await factory.CreateAsync(Request("long.example.test", _time, limit: 5), Ct);
		string firstBanner = first.ReadAvailable();
		await first.WriteAsync("a\n", Ct);
		string secondBanner = second.ReadAvailable();
		ReplayMismatchException mismatch = await Assert.ThrowsAsync<ReplayMismatchException>(async () => await second.WriteAsync("b\n", Ct));
		DeviceOutputLimitExceededException exceeded = Assert.Throws<DeviceOutputLimitExceededException>(tight.ReadAvailable);

		// Assert
		Assert.Equal("banner", firstBanner);
		Assert.Equal("banner", secondBanner);
		Assert.Equal(ReplayMode.Strict, mismatch.Mode);
		Assert.Equal(5, exceeded.Limit);
	}

	/// <summary>
	/// Verifies that the masker of a connection is built from every source of the secrets of the connection: a secret that a source holds is masked in the text of the session before it is compared with the masked text of the recording. The sources are the password, the private key and its
	/// passphrase of the request, the same four of the options of the credential domain, the enable secret of the options, and a contributor of the domain.
	/// </summary>
	/// <param name="source">Which source holds the secret.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("request-password")]
	[InlineData("request-key")]
	[InlineData("request-passphrase")]
	[InlineData("options-password")]
	[InlineData("options-secret")]
	[InlineData("options-key")]
	[InlineData("options-passphrase")]
	[InlineData("contributor")]
	public async Task CreateAsync_WithASecretInAnySourceOfTheDomain_MasksItBeforeComparing(string source)
	{
		// Arrange
		string secret = "literal-from-" + source;
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddHost(options =>
		{
			options.Password = source == "options-password" ? secret : null;
			options.PrivilegedModeSecret = source == "options-secret" ? secret : null;
			options.PrivateKey = source == "options-key" ? secret : source == "options-passphrase" ? "unrelated-key-literal" : null;
			options.PrivateKeyPassphrase = source == "options-passphrase" ? secret : null;
		}).UseReplayProtocol();
		_ = services.AddSingleton<ISecretsContributor>(new FixedSecret(source == "contributor" ? secret : null));
		ServiceProvider provider = Build(services);
		provider.GetRequiredService<ReplayRecordings>().Set(Hosts.DEVICE_HOST, Recording([W(10, "enable ********\n")]), ReplayMode.Strict);
		DeviceTransportRequest request = new()
		{
			Host = Hosts.DEVICE_HOST,
			Port = 22,
			DeviceType = "generic",
			Password = source == "request-password" ? secret : null,
			PrivateKey = source == "request-key" ? secret : null,
			PrivateKeyPassphrase = source == "request-passphrase" ? secret : null,
			TimeProvider = _time,
		};
		await using IDeviceTransport transport = await FactoryOf(provider).CreateAsync(request, Ct);

		// Act
		await transport.WriteAsync("enable " + secret + "\n", Ct);

		// Assert
		Assert.Equal(["enable ********\n"], ((ReplayTransport)transport).Writes);
	}

	/// <summary>
	/// Verifies that the masker of a connection of a keyed credential domain is built from the options and the contributors of that domain and not from those of the default domain: a secret of the keyed domain is masked there, and a secret of the default domain is not.
	/// </summary>
	/// <param name="source">Which source of the keyed domain holds the secret: <c>options</c> or <c>contributor</c>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("options")]
	[InlineData("contributor")]
	public async Task CreateAsync_InAKeyedDomain_MasksTheSecretsOfThatDomainOnly(string source)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddHost(options => options.Password = "default-domain-secret").UseReplayProtocol();
		_ = services.AddNetTiller(options => options.Password = source == "options" ? "lab-domain-secret" : null, serviceKey: "lab").UseReplayProtocol();
		_ = services.AddKeyedSingleton<ISecretsContributor>("lab", new FixedSecret(source == "contributor" ? "lab-domain-secret" : null));
		_ = services.AddSingleton<ISecretsContributor>(new FixedSecret("default-contributor-secret"));
		ServiceProvider provider = Build(services);
		provider.GetRequiredService<ReplayRecordings>().Set(Hosts.DEVICE_HOST, Recording([W(10, "enable ********\n")]), ReplayMode.Strict);
		IDeviceTransportFactory lab = provider.GetRequiredKeyedService<IDeviceTransportFactory>("lab");
		IDeviceTransportFactory main = FactoryOf(provider);
		await using IDeviceTransport labOwn = await lab.CreateAsync(Request(time: _time), Ct);
		await using IDeviceTransport labOther = await lab.CreateAsync(Request(time: _time), Ct);
		await using IDeviceTransport mainOwn = await main.CreateAsync(Request(time: _time), Ct);
		await using IDeviceTransport mainOther = await main.CreateAsync(Request(time: _time), Ct);

		// Act
		await labOwn.WriteAsync("enable lab-domain-secret\n", Ct);
		await mainOwn.WriteAsync("enable default-domain-secret\n", Ct);
		ReplayMismatchException labWithTheOther = await Assert.ThrowsAsync<ReplayMismatchException>(async () => await labOther.WriteAsync("enable default-domain-secret\n", Ct));
		ReplayMismatchException mainWithTheOther = await Assert.ThrowsAsync<ReplayMismatchException>(async () => await mainOther.WriteAsync("enable lab-domain-secret\n", Ct));

		// Assert
		Assert.Equal(["enable ********\n"], ((ReplayTransport)labOwn).Writes);
		Assert.Equal(["enable ********\n"], ((ReplayTransport)mainOwn).Writes);
		Assert.Equal(ReplayMode.Strict, labWithTheOther.Mode);
		Assert.Equal(ReplayMode.Strict, mainWithTheOther.Mode);
	}

	#endregion

	private sealed class FixedSecret(string? secret) : ISecretsContributor
	{
		/// <inheritdoc/>
		public IEnumerable<string?> GetSecrets() => [secret];
	}
}
