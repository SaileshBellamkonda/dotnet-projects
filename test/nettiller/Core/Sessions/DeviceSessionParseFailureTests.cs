// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what <see cref="DeviceSession.SendCommandAsync"/> reports when structured parsing does not deliver records: the text of <see cref="CommandResult.ParseError"/>, the failure raised on request, what the
/// session is afterwards, the arguments a parser is called with, and the second try with the IOS platform for <c>cisco_xe</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DeviceSessionParseFailureTests
{
	private const string DEVICE_LINE = "Hostname: core-sw-91 serial FOC1234ABCD";

	private static readonly CommandOptions _parseOnly = new() { ParseOutput = true };

	private static readonly CommandOptions _parseAndRaise = new() { ParseOutput = true, ThrowOnParseError = true };

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static ParsedRecord Record(string key, string value) =>
		new(
			new Dictionary<string, string> { [key] = value },
			new Dictionary<string, IReadOnlyList<string>>());

	private static ParseOutcome Outcome(ParseStatus status, string? detail = null) => new(status, [], detail);

	private async Task<DeviceSession> OpenAsync(string deviceType, ICliOutputParser? parser)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show version"] = ["IOS 15.2"];
		device.ShowOutputs["show clock"] = ["10:00:00 UTC"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		return await TestSessions.OpenAsync(transport, TestSessions.Options(deviceType, _time, outputParser: parser));
	}

	private static async Task<string> RaisedMessageAsync(DeviceSession session, string command = "show version")
	{
		DeviceReadException failure = await Assert.ThrowsAsync<DeviceReadException>(() => session.SendCommandAsync(command, _parseAndRaise, Ct));
		return failure.Message;
	}

	#region Without a parser

	/// <summary>
	/// Verifies that a request for parsing on a client without a parser fails on request with the read-failure exception, without quoting the output, and that the same request without the flag returns the raw
	/// output and an error description equal to that message.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithoutAParserAndWithThrowOnParseError_ThrowsWithoutQuotingTheOutput()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync("cisco_ios", null);

		// Act
		DeviceReadException failure = await Assert.ThrowsAsync<DeviceReadException>(() => session.SendCommandAsync("show version", _parseAndRaise, Ct));
		CommandResult result = await session.SendCommandAsync("show version", _parseOnly, Ct);

		// Assert
		Assert.Equal(typeof(DeviceReadException), failure.GetType());
		Assert.DoesNotContain("IOS 15.2", failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("show version", failure.ToString(), StringComparison.Ordinal);
		Assert.Null(result.Parsed);
		Assert.Equal("IOS 15.2", result.Output);
		Assert.Equal(failure.Message, result.ParseError);
	}

	#endregion

	#region The text of the error without the flag

	/// <summary>
	/// Verifies for each way a parser can deliver nothing that, when the parser gave no detail, the error description of the result is the message the flag raises; and when it gave a detail, the description
	/// is that detail unchanged, also when it quotes a line of the device output.
	/// </summary>
	/// <param name="status">The status the parser reports.</param>
	[Theory]
	[InlineData(ParseStatus.Failed)]
	[InlineData(ParseStatus.TemplateNotFound)]
	[InlineData(ParseStatus.Parsed)]
	public async Task SendCommandAsync_WhenTheParserDeliversNoRecords_ReportsTheDetailOrTheRaisedMessage(ParseStatus status)
	{
		// Arrange
		string? detail = null;
		RecordingParser parser = new(_ => Outcome(status, detail));
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);
		string raised = await RaisedMessageAsync(session);

		// Act
		CommandResult withoutDetail = await session.SendCommandAsync("show version", _parseOnly, Ct);
		detail = "The template stopped at this line: " + DEVICE_LINE;
		CommandResult withDetail = await session.SendCommandAsync("show version", _parseOnly, Ct);

		// Assert
		Assert.Null(withoutDetail.Parsed);
		Assert.Equal(raised, withoutDetail.ParseError);
		Assert.Null(withDetail.Parsed);
		Assert.Equal("The template stopped at this line: " + DEVICE_LINE, withDetail.ParseError);
		Assert.Equal("IOS 15.2", withDetail.Output);
	}

	/// <summary>
	/// Verifies that an empty parse is a success without records: an empty list, no error description and no exception, with or without the flag, and the raw output as always.
	/// </summary>
	/// <param name="raise">Whether the flag is set.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_WhenTheParserReportsAnEmptyParse_ReturnsAnEmptyListWithoutAnError(bool raise)
	{
		// Arrange
		RecordingParser parser = new(_ => Outcome(ParseStatus.Empty, "a detail that is not an error"));
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true, ThrowOnParseError = raise }, Ct);

		// Assert
		Assert.NotNull(result.Parsed);
		Assert.Empty(result.Parsed);
		Assert.Null(result.ParseError);
		Assert.Equal("IOS 15.2", result.Output);
		Assert.False(result.Failed);
	}

	/// <summary>
	/// Verifies that the empty answer of the first platform is the report when the fallback has no records, also under the flag.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ForCiscoXe_WhenTheXePlatformIsEmptyAndTheIosPlatformFails_ReturnsTheEmptyList()
	{
		// Arrange
		RecordingParser parser = new(call => call.Platform == "cisco_xe" ? Outcome(ParseStatus.Empty) : Outcome(ParseStatus.Failed, "detail"));
		await using DeviceSession session = await OpenAsync("cisco_xe", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", _parseAndRaise, Ct);

		// Assert
		Assert.Equal(["cisco_xe", "cisco_ios"], parser.Calls.Select(static call => call.Platform));
		Assert.Empty(result.Parsed!);
		Assert.Null(result.ParseError);
	}

	/// <summary>
	/// Verifies that a parser detail that is empty or blank is kept as it is in the error description.
	/// </summary>
	/// <param name="detail">The detail the parser reports.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public async Task SendCommandAsync_WhenTheParserDetailIsBlank_KeepsItAsTheErrorDescription(string detail)
	{
		// Arrange
		RecordingParser parser = new(_ => Outcome(ParseStatus.Failed, detail));
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", _parseOnly, Ct);

		// Assert
		Assert.Null(result.Parsed);
		Assert.Equal(detail, result.ParseError);
	}

	#endregion

	#region The raised message

	/// <summary>
	/// Verifies that the raised message does not depend on the command or on the session: two commands and two sessions give the same text.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithThrowOnParseError_ThrowsTheSameMessageForEveryCommandAndSession()
	{
		// Arrange
		RecordingParser parser = new(_ => Outcome(ParseStatus.Failed));
		await using DeviceSession first = await OpenAsync("cisco_ios", parser);
		await using DeviceSession second = await OpenAsync("cisco_ios", parser);

		// Act
		string one = await RaisedMessageAsync(first, "show version");
		string other = await RaisedMessageAsync(first, "show clock");
		string elsewhere = await RaisedMessageAsync(second, "show version");

		// Assert
		Assert.Equal(one, other);
		Assert.Equal(one, elsewhere);
	}

	/// <summary>
	/// Verifies that a parser that delivers records is a success, with or without the flag.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheParserDeliversRecords_ReturnsThemWithThrowOnParseError()
	{
		// Arrange
		RecordingParser parser = new(_ => new ParseOutcome(ParseStatus.Parsed, [Record("version", "15.2")]));
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", _parseAndRaise, Ct);

		// Assert
		Assert.NotNull(result.Parsed);
		Assert.Equal("15.2", Assert.Single(result.Parsed).Values["version"]);
		Assert.Null(result.ParseError);
	}

	/// <summary>
	/// Verifies that without a request for parsing the parser is not called and the flag is ignored.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithoutParseOutputAndWithThrowOnParseError_IgnoresTheFlag()
	{
		// Arrange
		RecordingParser parser = new(_ => Outcome(ParseStatus.Failed));
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", new CommandOptions { ThrowOnParseError = true }, Ct);

		// Assert
		Assert.Empty(parser.Calls);
		Assert.Null(result.Parsed);
		Assert.Null(result.ParseError);
		Assert.Equal("IOS 15.2", result.Output);
	}

	/// <summary>
	/// Verifies that an exception thrown by the parser itself reaches the caller unchanged, with and without the flag.
	/// </summary>
	/// <param name="raise">Whether the flag is set.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_WhenTheParserThrows_PassesTheExceptionOn(bool raise)
	{
		// Arrange
		InvalidOperationException thrown = new("parser failure");
		RecordingParser parser = new(_ => throw thrown);
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);

		// Act
		InvalidOperationException caught = await Assert.ThrowsAsync<InvalidOperationException>(
			() => session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true, ThrowOnParseError = raise }, Ct));

		// Assert
		Assert.Same(thrown, caught);
	}

	/// <summary>
	/// Verifies that the session carries on after a raised parse failure: the shell state is known, the channel is alive, the session can be reused and the next command works.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_AfterARaisedParseFailure_LeavesTheSessionUsable()
	{
		// Arrange
		await using DeviceSession session = await OpenAsync("cisco_ios", null);
		DeviceReadException failure = await Assert.ThrowsAsync<DeviceReadException>(() => session.SendCommandAsync("show version", _parseAndRaise, Ct));
		session.NoteOperationFailure(failure);

		// Act
		CommandResult next = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.True(session.IsShellStateKnown);
		Assert.True(session.IsAlive);
		Assert.True(session.IsReusable);
		Assert.Equal("10:00:00 UTC", next.Output);
	}

	#endregion

	#region What the parser receives

	/// <summary>
	/// Verifies the platform name a parser is called with: the device type without its transport suffix, in the letter case the caller wrote.
	/// </summary>
	/// <param name="deviceType">The device type of the session.</param>
	/// <param name="expectedPlatform">The platform name the parser receives first.</param>
	[Theory]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData("cisco_xe", "cisco_xe")]
	[InlineData("CISCO_XE", "CISCO_XE")]
	public async Task SendCommandAsync_WithParseOutput_CallsTheParserWithThePlatformOfTheDeviceType(string deviceType, string expectedPlatform)
	{
		// Arrange
		RecordingParser parser = new(_ => new ParseOutcome(ParseStatus.Parsed, [Record("version", "15.2")]));
		await using DeviceSession session = await OpenAsync(deviceType, parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", _parseOnly, Ct);

		// Assert
		ParserCall call = Assert.Single(parser.Calls);
		Assert.Equal(expectedPlatform, call.Platform);
		Assert.Equal("show version", call.Command);
		Assert.Equal(result.Output, call.Output);
		Assert.Equal("router", call.Hostname);
		Assert.Null(call.TemplateName);
	}

	#endregion

	private sealed class ListingIosDriver() : DeviceDriver(CiscoDescriptors.Ios)
	{
		public override IReadOnlyList<string> GetTemplatePlatforms(string deviceType) => ["lab-first", "lab-second", "cisco_ios"];
	}

	private sealed record ParserCall(string Platform, string Command, string Output, string? Hostname, string? TemplateName);

	private sealed class RecordingParser(Func<ParserCall, ParseOutcome> respond) : ICliOutputParser
	{
		public List<ParserCall> Calls { get; } = [];

		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
		{
			ParserCall call = new(platform, command, rawOutput, hostname, templateName);
			Calls.Add(call);
			return respond(call);
		}
	}
}
