// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of structured parsing in <see cref="DeviceSession.SendCommandAsync"/> through the <see cref="ICliOutputParser"/> seam.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionParsingTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static ParsedRecord Record(string key, string value) =>
		new(
			new Dictionary<string, string> { [key] = value },
			new Dictionary<string, IReadOnlyList<string>>());

	private async Task<DeviceSession> OpenAsync(string deviceType, ICliOutputParser? parser)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show version"] = ["IOS 15.2"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		return await TestSessions.OpenAsync(transport, TestSessions.Options(deviceType, _time, outputParser: parser));
	}

	/// <summary>
	/// Verifies that parsed records are returned with the raw output and the parser receives platform, command, and host name.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithParseOutput_ReturnsRecordsAndPassesTheContext()
	{
		// Arrange
		RecordingParser parser = new(_ => new ParseOutcome(ParseStatus.Parsed, [Record("version", "15.2")]));
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true, TemplateName = "custom" }, Ct);

		// Assert
		Assert.NotNull(result.Parsed);
		Assert.Equal("15.2", Assert.Single(result.Parsed).Values["version"]);
		Assert.Null(result.ParseError);
		Assert.Equal("IOS 15.2", result.Output);
		ParserCall call = Assert.Single(parser.Calls);
		Assert.Equal("cisco_ios", call.Platform);
		Assert.Equal("show version", call.Command);
		Assert.Equal("IOS 15.2", call.Output);
		Assert.Equal("router", call.Hostname);
		Assert.Equal("custom", call.TemplateName);
	}

	/// <summary>
	/// Verifies that parsing is not attempted unless requested.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithoutParseOutput_DoesNotCallTheParser()
	{
		// Arrange
		RecordingParser parser = new(_ => new ParseOutcome(ParseStatus.Parsed, [Record("k", "v")]));
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Empty(parser.Calls);
		Assert.Null(result.Parsed);
	}

	/// <summary>
	/// Verifies that a missing template returns the raw output with an error description.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenNoTemplateExists_ReturnsRawOutputWithParseError()
	{
		// Arrange
		RecordingParser parser = new(_ => new ParseOutcome(ParseStatus.TemplateNotFound, [], "No template for cisco_ios show version."));
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true }, Ct);

		// Assert
		Assert.Null(result.Parsed);
		Assert.Equal("No template for cisco_ios show version.", result.ParseError);
		Assert.Equal("IOS 15.2", result.Output);
	}

	/// <summary>
	/// Verifies that a parser which finds a template but extracts no record is a parse failure: the result has no records and carries an error description.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheParserReturnsNoRecords_ReportsAParseError()
	{
		// Arrange
		RecordingParser parser = new(_ => new ParseOutcome(ParseStatus.Parsed, []));
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true }, Ct);

		// Assert
		Assert.Null(result.Parsed);
		Assert.False(string.IsNullOrWhiteSpace(result.ParseError));
		Assert.Equal("IOS 15.2", result.Output);
	}

	/// <summary>
	/// Verifies that requesting parsing without a configured parser reports it and returns the raw output.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithoutAParser_ReportsAParseError()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync("cisco_ios", null);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true }, Ct);

		// Assert
		Assert.Null(result.Parsed);
		Assert.NotNull(result.ParseError);
		Assert.Equal("IOS 15.2", result.Output);
	}

	/// <summary>
	/// Verifies that ThrowOnParseError turns a parse failure into an exception of the read-failure type whose message is fixed per failure kind: the parser's own text is not used, because it can quote the
	/// device output line it choked on, and the exception carries neither that line, nor the command, nor the template name. It is not retriable, because the command ran. The detail stays available without the flag, in the result.
	/// </summary>
	/// <param name="status">The parse status the parser reports.</param>
	[Theory]
	[InlineData(ParseStatus.Failed)]
	[InlineData(ParseStatus.TemplateNotFound)]
	[InlineData(ParseStatus.Parsed)]
	public async Task SendCommandAsync_WithThrowOnParseError_ThrowsAFixedMessageWithoutDeviceOutput(ParseStatus status)
	{
		// Arrange
		const string DEVICE_LINE = "Hostname: core-sw-91 serial FOC1234ABCD";
		RecordingParser parser = new(_ => new ParseOutcome(status, [], $"The template stopped at this line of the output: {DEVICE_LINE}"));
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);

		// Act
		Task<CommandResult> send = session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true, ThrowOnParseError = true, TemplateName = "custom.template" }, Ct);

		// Assert
		DeviceReadException exception = await Assert.ThrowsAsync<DeviceReadException>(() => send);
		Assert.Equal(typeof(DeviceReadException), exception.GetType());
		Assert.Equal(NetTillerFailureKind.ReadFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.False(string.IsNullOrWhiteSpace(exception.Message));
		Assert.True(exception.Message.Length <= 200);
		Assert.Null(exception.InnerException);
		string everything = exception.ToString();
		Assert.DoesNotContain("core-sw-91", everything, StringComparison.Ordinal);
		Assert.DoesNotContain("FOC1234ABCD", everything, StringComparison.Ordinal);
		Assert.DoesNotContain("show version", everything, StringComparison.Ordinal);
		Assert.DoesNotContain("custom.template", everything, StringComparison.Ordinal);

		// The same failure without the flag is reported in the result, where the caller asked for the output.
		CommandResult result = await session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true }, Ct);
		Assert.Contains(DEVICE_LINE, result.ParseError, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the fixed messages tell the four situations apart: the three outcomes of a parser that failed to deliver records, and a client without any parser.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithThrowOnParseError_UsesADifferentMessageForEachSituation()
	{
		// Arrange
		List<string> messages = [];
		foreach (ParseStatus status in (ParseStatus[])[ParseStatus.Failed, ParseStatus.TemplateNotFound, ParseStatus.Parsed])
		{
			RecordingParser parser = new(_ => new ParseOutcome(status, []));
			await using DeviceSession session = await OpenAsync("cisco_ios", parser);

			// Act
			DeviceReadException exception = await Assert.ThrowsAsync<DeviceReadException>(() => session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true, ThrowOnParseError = true }, Ct));
			messages.Add(exception.Message);
		}

		await using (DeviceSession withoutParser = await OpenAsync("cisco_ios", null))
		{
			DeviceReadException exception = await Assert.ThrowsAsync<DeviceReadException>(() => withoutParser.SendCommandAsync("show version", new CommandOptions { ParseOutput = true, ThrowOnParseError = true }, Ct));
			messages.Add(exception.Message);
		}

		// Assert
		Assert.Equal(4, messages.Count);
		Assert.Equal(4, messages.Distinct(StringComparer.Ordinal).Count());
		Assert.All(messages, static message => Assert.False(string.IsNullOrWhiteSpace(message)));
	}

	/// <summary>
	/// Verifies the fallback for <c>cisco_xe</c>: when the xe templates do not parse the output, the IOS templates are tried and their outcome is the one returned.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ForCiscoXe_RetriesWithTheIosPlatform()
	{
		// Arrange
		RecordingParser parser = new(call => call.Platform == "cisco_ios"
			? new ParseOutcome(ParseStatus.Parsed, [Record("version", "16.9")])
			: new ParseOutcome(ParseStatus.TemplateNotFound, []));
		await using DeviceSession session = await OpenAsync("cisco_xe", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true }, Ct);

		// Assert
		Assert.Equal(["cisco_xe", "cisco_ios"], parser.Calls.Select(static call => call.Platform));
		Assert.NotNull(result.Parsed);
		Assert.Equal("16.9", result.Parsed[0].Values["version"]);
	}

	/// <summary>
	/// Verifies that the xe fallback is skipped when an explicit template was requested.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ForCiscoXeWithExplicitTemplate_DoesNotRetry()
	{
		// Arrange
		RecordingParser parser = new(_ => new ParseOutcome(ParseStatus.TemplateNotFound, []));
		await using DeviceSession session = await OpenAsync("cisco_xe", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true, TemplateName = "mine" }, Ct);

		// Assert
		Assert.Single(parser.Calls);
		Assert.NotNull(result.ParseError);
	}

	/// <summary>
	/// Verifies that the parser gets the token of the command, that a cancellation while it parses ends the command with the cancellation and not with a parse error, and that the session stays usable, because the whole reply was read before the
	/// parser was asked.
	/// </summary>
	/// <param name="readUntilQuiet">Whether the quiet-period read is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_CancelledWhileParsing_ThrowsTheCancellationAndKeepsTheSessionUsable(bool readUntilQuiet)
	{
		// Arrange
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		RecordingParser parser = null!;
		parser = new(_ =>
		{
			caller.Cancel();
			parser.Tokens[^1].ThrowIfCancellationRequested();
			return new ParseOutcome(ParseStatus.Parsed, [Record("version", "15.2")]);
		});
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true, ReadUntilQuiet = readUntilQuiet }, caller.Token));

		// Assert
		Assert.True(session.IsShellStateKnown);
		CommandResult next = await session.SendCommandAsync("show version", null, Ct);
		Assert.Equal("IOS 15.2", next.Output);
	}

	/// <summary>
	/// Verifies that an <see cref="OperationCanceledException"/> of the parser's own, which no token of the command asked for, is still judged as every other failure of the parser: the session does not vouch for its shell after it.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheParserCancelsOnItsOwn_DoesNotVouchForTheShell()
	{
		// Arrange
		RecordingParser parser = new(_ => throw new OperationCanceledException());
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true }, Ct));

		// Assert
		Assert.False(session.IsShellStateKnown);
	}

	private sealed record ParserCall(string Platform, string Command, string Output, string? Hostname, string? TemplateName);

	private sealed class RecordingParser(Func<ParserCall, ParseOutcome> respond) : ICliOutputParser
	{
		public List<ParserCall> Calls { get; } = [];

		public List<CancellationToken> Tokens { get; } = [];

		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
		{
			ParserCall call = new(platform, command, rawOutput, hostname, templateName);
			Calls.Add(call);
			Tokens.Add(cancellationToken);
			return respond(call);
		}
	}
}
