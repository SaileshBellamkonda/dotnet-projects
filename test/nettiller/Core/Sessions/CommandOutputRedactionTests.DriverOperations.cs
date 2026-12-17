// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class CommandOutputRedactionTests
{
	#region Driver operations, refusals and bounds

	/// <summary>
	/// Verifies that the text that a commit, an operation that a driver built and a save return is redacted, and that an operation whose result is not text is refused.
	/// </summary>
	[Fact]
	public async Task DriverOperationsAndSave_AreRedactedOrRefused()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		_ = transport.OnRegex("^(?:write memory|copy running-config startup-config)", static match => [new ScriptChunk(match.Value + "\r\nenable secret 5 SAVEDSECRET\r\n[OK]\r\nrouter#")]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		string commit = await session.CommitWithAsync(static (_, _) => ValueTask.FromResult("enable secret 5 DRIVERSECRET"), null, null, Ct);
		string ran = await session.RunDriverAsync(static (_, _) => ValueTask.FromResult("enable secret 5 DRIVERSECRET"), Ct);
		string saved = await session.SaveConfigAsync(cancellationToken: Ct);
		DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await session.RunDriverAsync(static (_, _) => ValueTask.FromResult(1), Ct));

		// Assert
		Assert.Equal("enable secret 5 <redacted>", commit);
		Assert.Equal("enable secret 5 <redacted>", ran);
		Assert.Contains("enable secret 5 <redacted>", saved, StringComparison.Ordinal);
		Assert.DoesNotContain("SAVEDSECRET", saved, StringComparison.Ordinal);
		Assert.Equal("This driver operation is not available while the output is redacted (NetTillerOptions.RedactCommandOutput): its result is not text, so what it takes from the device cannot be redacted.", refused.Message);
	}

	/// <summary>
	/// Verifies that the matched text of a save that the device refuses is the whole line that holds the match, redacted.
	/// </summary>
	[Fact]
	public async Task ARefusedSave_GivesTheWholeRedactedLineAsTheMatch()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		_ = transport.OnRegex("^(?:write memory|copy running-config startup-config)", static match => [new ScriptChunk(match.Value + "\r\n% Error: token SAVEVALUE rejected\r\nrouter#")]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, new ConfigRedaction(expressions: [new Regex(@"token (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]));

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(async () => await session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("% Error: token <redacted> rejected", failure.MatchedError);
	}

	/// <summary>
	/// Verifies that the matched text of a commit that the device refuses is the whole line that holds the match, redacted.
	/// </summary>
	[Fact]
	public async Task ARefusedCommit_GivesTheWholeRedactedLineAsTheMatch()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time) { CommitRefusal = "Commit failed: interface eth9 does not exist" };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with
		{
			ErrorPatterns = [.. CandidateDescriptors.Base().ErrorPatterns, new ErrorPattern { Pattern = "Commit failed", Scope = ErrorScope.Commit, Origin = PatternOrigin.Capture, Source = "the scripted test device" }],
		};
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, time);
		session.RedactOutputWith(new ConfigRedaction(expressions: [new Regex(@"interface (?<secret>\S+) does", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]));

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(async () => await session.CommitAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("Commit failed: interface <redacted> does not exist", failure.MatchedError);
	}

	/// <summary>
	/// Verifies that the match that is given is the one at the place that matched, not a later line that holds the same text.
	/// </summary>
	[Fact]
	public async Task ScrubMatched_OfATextThatOccursTwice_GivesTheLineAtThePlace()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = ConfigRedaction.Default;
		const string OUTPUT = "enable secret 5 hunter2 BOOM\r\nBOOM later\r\n";

		// Act
		string matched = context.ScrubMatched("BOOM", OUTPUT, OUTPUT.IndexOf("BOOM", StringComparison.Ordinal));

		// Assert
		Assert.Equal("enable secret 5 <redacted> BOOM", matched);
	}

	/// <summary>
	/// Verifies that the redaction that a session is given when it is opened covers the setup of the session, before the client could set it.
	/// </summary>
	[Fact]
	public async Task ASetupThatTimesOut_HasARedactedPartialOutput()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time) { Responder = static _ => [] };
		_ = transport.Emit("enable secret 5 SETUPSECRET\r\npartial");
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "cisco_ios",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = time,
			DriverRegistry = AllDrivers.Registry,
			Transport = TransportDescriptor.ForSshLike(),
			OutputRedaction = ConfigRedaction.Default,
		};

		// Act
		DeviceReadTimeoutException timeout = await Assert.ThrowsAsync<DeviceReadTimeoutException>(async () => await DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Contains("enable secret 5 <redacted>", timeout.PartialOutput, StringComparison.Ordinal);
		Assert.DoesNotContain("SETUPSECRET", timeout.PartialOutput, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the parse error of a parser, which can quote what it was given, is made from the redacted text.
	/// </summary>
	[Fact]
	public async Task SendCommand_WithAParseError_QuotesTheRedactedTextOnly()
	{
		// Arrange
		ServiceProvider provider = Container(redact: true, before: static services => services.AddSingleton<ICliOutputParser>(new QuotingFailureParser()));

		// Act
		CommandResult result = await Client(provider).SendCommandAsync(Target, SHOW, new CommandOptions { ParseOutput = true }, Ct);

		// Assert
		Assert.Contains("acme-badge <redacted>", result.ParseError, StringComparison.Ordinal);
		Assert.DoesNotContain("BADGEVALUE1", result.ParseError, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the snapshot switch is read when the client is made.
	/// </summary>
	/// <param name="atFirst">The value when the client is made.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TheSnapshotSwitch_IsReadWhenTheClientIsMade(bool atFirst)
	{
		// Arrange
		ServiceProvider provider = Container(redact: false, options => options.RedactConfigSecrets = atFirst);
		INetTillerClient client = Client(provider);

		// Act
		provider.GetRequiredService<IOptions<NetTillerOptions>>().Value.RedactConfigSecrets = !atFirst;
		ConfigSnapshot snapshot = await client.GetConfigAsync(Target, ConfigSource.Running, new ConfigRetrievalOptions { Command = SHOW }, Ct);

		// Assert
		Assert.Equal(atFirst ? MASKED : RAW, Normalized(snapshot.Text));
	}

	/// <summary>
	/// Verifies that a configuration line that holds the mask is refused before anything is written, a dry run included, while the output is redacted.
	/// </summary>
	/// <param name="dryRun">Whether the send is a dry run.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ALineThatHoldsTheMask_IsRefusedWhileTheOutputIsRedacted(bool dryRun)
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);
		int written = transport.Writes.Count;

		// Act
		ArgumentException refused = await Assert.ThrowsAsync<ArgumentException>(async () => await session.SendConfigAsync(["snmp-server community <redacted> RO"], new ConfigOptions { DryRun = dryRun }, Ct));

		// Assert
		Assert.StartsWith("A configuration line holds the mask of the redaction, so it is a redacted copy and not the line the device had; nothing was sent.", refused.Message, StringComparison.Ordinal);
		Assert.Equal("commands", refused.ParamName);
		Assert.Equal(written, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that without redaction a line that holds the mask is sent as any other.
	/// </summary>
	[Fact]
	public async Task ALineThatHoldsTheMask_IsSentWhileTheOutputIsNotRedacted()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, time);

		// Act
		_ = await session.SendConfigAsync(["snmp-server community <redacted> RO"], cancellationToken: Ct);

		// Assert
		Assert.Contains(transport.Writes, static write => write.StartsWith("snmp-server community <redacted> RO", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a session remembers at most the stated number of sent lines that hold a secret, refuses more, and counts a line once.
	/// </summary>
	[Fact]
	public async Task NoteSentLines_BeyondTheCountItCanRemember_IsRefused()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = new ConfigRedaction(expressions: [new Regex(@"^kk (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]);
		context.NoteSentLines(Enumerable.Range(0, 1024).Select(static index => "kk " + index.ToString(CultureInfo.InvariantCulture)));
		context.NoteSentLines(["kk 1"]);

		// Act
		DeviceUnsupportedException refused = Assert.Throws<DeviceUnsupportedException>(() => context.NoteSentLines(["kk more"]));

		// Assert
		Assert.Equal("The session already remembers as many sent lines that hold a secret as it can mask in later replies, so nothing was sent. Open a new session, or send fewer lines at once.", refused.Message);
		Assert.Equal(1024, context.RememberedLineCount);
	}

	/// <summary>
	/// Verifies that the characters that are remembered are bounded too.
	/// </summary>
	[Fact]
	public async Task NoteSentLines_BeyondTheCharactersItCanRemember_IsRefused()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = new ConfigRedaction(expressions: [new Regex(@"^kk(?<secret>\d)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]);
		context.NoteSentLines(["kk1" + new string('x', 130000), "kk2" + new string('x', 130000)]);

		// Act
		_ = Assert.Throws<DeviceUnsupportedException>(() => context.NoteSentLines(["kk3" + new string('x', 5000)]));

		// Assert
		Assert.Equal(2, context.RememberedLineCount);
	}

	/// <summary>
	/// Verifies that a configuration send that the session cannot remember is refused before its first line, and that a closed session remembers nothing.
	/// </summary>
	[Fact]
	public async Task ASendThatCannotBeRemembered_WritesNothing_AndACloseForgetsTheLines()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		DeviceSession session = await RedactedSessionAsync(time, transport, new ConfigRedaction(expressions: [new Regex(@"^kk (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]));
		string[] tooMany = [.. Enumerable.Range(0, 1025).Select(static index => "kk " + index.ToString(CultureInfo.InvariantCulture))];

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await session.SendConfigAsync(tooMany, cancellationToken: Ct));
		bool wroteALine = transport.Writes.Any(static write => write.StartsWith("kk ", StringComparison.Ordinal) || write.StartsWith("configure", StringComparison.Ordinal));
		_ = await session.SendCommandAsync("kk 1", cancellationToken: Ct);
		int remembered = session.RememberedLineCount;
		await session.DisposeAsync();

		// Assert
		Assert.False(wroteALine);
		Assert.Equal(1, remembered);
		Assert.Equal(0, session.RememberedLineCount);
	}

	#endregion
}
