// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class DeviceSessionParseFailureTests
{
	#region The second try for cisco_xe

	/// <summary>
	/// Verifies for which first outcomes the IOS platform is tried after the xe platform: an outcome that is not a success is followed by a second call with the same command, output and host name, and the second
	/// outcome is the one returned.
	/// </summary>
	/// <param name="deviceType">The device type of the session.</param>
	/// <param name="expectedFirst">The platform name of the first call.</param>
	/// <param name="status">The status of the first outcome.</param>
	[Theory]
	[InlineData("cisco_xe", "cisco_xe", ParseStatus.TemplateNotFound)]
	[InlineData("cisco_xe", "cisco_xe", ParseStatus.Failed)]
	[InlineData("cisco_xe", "cisco_xe", ParseStatus.Parsed)]
	[InlineData("cisco_xe", "cisco_xe", ParseStatus.Empty)]
	[InlineData("CISCO_XE", "CISCO_XE", ParseStatus.TemplateNotFound)]
	public async Task SendCommandAsync_ForCiscoXe_WhenTheFirstOutcomeIsNotASuccess_TriesTheIosPlatformAndReturnsItsOutcome(string deviceType, string expectedFirst, ParseStatus status)
	{
		// Arrange
		RecordingParser parser = new(call => string.Equals(call.Platform, "cisco_ios", StringComparison.Ordinal)
			? new ParseOutcome(ParseStatus.Parsed, [Record("version", "16.9")])
			: Outcome(status));
		await using DeviceSession session = await OpenAsync(deviceType, parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", _parseOnly, Ct);

		// Assert
		Assert.Equal([expectedFirst, "cisco_ios"], parser.Calls.Select(static call => call.Platform));
		Assert.All(parser.Calls, static call => Assert.Equal("show version", call.Command));
		Assert.All(parser.Calls, static call => Assert.Equal("router", call.Hostname));
		Assert.All(parser.Calls, call => Assert.Equal(parser.Calls[0].Output, call.Output));
		Assert.NotNull(result.Parsed);
		Assert.Equal("16.9", Assert.Single(result.Parsed).Values["version"]);
	}

	/// <summary>
	/// Verifies that the second outcome replaces the first when both fail: the error description comes from the second call.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ForCiscoXe_WhenBothOutcomesFail_ReportsTheDetailOfTheSecond()
	{
		// Arrange
		RecordingParser parser = new(call => Outcome(ParseStatus.Failed, "detail from " + call.Platform));
		await using DeviceSession session = await OpenAsync("cisco_xe", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", _parseOnly, Ct);

		// Assert
		Assert.Equal(["cisco_xe", "cisco_ios"], parser.Calls.Select(static call => call.Platform));
		Assert.Null(result.Parsed);
		Assert.Equal("detail from cisco_ios", result.ParseError);
	}

	/// <summary>
	/// Verifies that no second try is made when the xe platform delivered records.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ForCiscoXe_WhenTheFirstOutcomeHasRecords_DoesNotTryAgain()
	{
		// Arrange
		RecordingParser parser = new(_ => new ParseOutcome(ParseStatus.Parsed, [Record("version", "17.3")]));
		await using DeviceSession session = await OpenAsync("cisco_xe", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", _parseOnly, Ct);

		// Assert
		_ = Assert.Single(parser.Calls);
		Assert.NotNull(result.Parsed);
		Assert.Equal("17.3", Assert.Single(result.Parsed).Values["version"]);
	}

	/// <summary>
	/// Verifies that the IOS platform itself is asked once, whatever the outcome.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ForCiscoIos_WhenTheOutcomeIsAFailure_AsksOnce()
	{
		// Arrange
		RecordingParser parser = new(_ => Outcome(ParseStatus.TemplateNotFound));
		await using DeviceSession session = await OpenAsync("cisco_ios", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", _parseOnly, Ct);

		// Assert
		_ = Assert.Single(parser.Calls);
		Assert.Null(result.Parsed);
		Assert.NotNull(result.ParseError);
	}

	/// <summary>
	/// Verifies the platforms a session asks for the device types that have fallbacks: the template platform first, then the platforms the driver lists after it, and nothing else for the others.
	/// </summary>
	/// <param name="deviceType">The device type of the session.</param>
	/// <param name="expected">The platforms the parser is asked, separated by commas.</param>
	[Theory]
	[InlineData("cisco_ioswlc", "cisco_ioswlc,cisco_ios")]
	[InlineData("CISCO_IOSWLC", "CISCO_IOSWLC,cisco_ios")]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData("CISCO_IOS", "CISCO_IOS")]
	public async Task SendCommandAsync_WhenNoPlatformGivesRecords_AsksThePlatformsOfTheDriverInOrder(string deviceType, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);
		RecordingParser parser = new(_ => Outcome(ParseStatus.TemplateNotFound));
		await using DeviceSession session = await OpenAsync(deviceType, parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", _parseOnly, Ct);

		// Assert
		Assert.Equal(expected.Split(','), parser.Calls.Select(static call => call.Platform));
		Assert.Null(result.Parsed);
		Assert.NotNull(result.ParseError);
	}

	/// <summary>
	/// Verifies that the IOS templates answer for the IOS-based wireless controller, and that the wireless controller platform is asked first.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ForCiscoIoswlc_WhenTheIosPlatformParses_ReturnsItsRecords()
	{
		// Arrange
		RecordingParser parser = new(call => call.Platform == "cisco_ios" ? new ParseOutcome(ParseStatus.Parsed, [Record("version", "17.9")]) : Outcome(ParseStatus.TemplateNotFound));
		await using DeviceSession session = await OpenAsync("cisco_ioswlc", parser);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", _parseOnly, Ct);

		// Assert
		Assert.Equal(["cisco_ioswlc", "cisco_ios"], parser.Calls.Select(static call => call.Platform));
		Assert.Equal("17.9", Assert.Single(result.Parsed!).Values["version"]);
		Assert.Null(result.ParseError);
	}

	/// <summary>
	/// Verifies, over a VRPv8 device, that its own platform is asked first and the VRP platform second, and that the VRP platform asks once.
	/// </summary>
	/// <param name="deviceType">The Huawei device type.</param>
	/// <param name="vrpv8">Whether the scripted device is a VRPv8 one.</param>
	/// <param name="expected">The platforms the parser is asked, separated by commas.</param>
	[Theory]
	[InlineData("huawei_vrpv8", true, "huawei_vrpv8,huawei_vrp")]
	[InlineData("huawei", false, "huawei_vrp")]
	[InlineData("huawei_vrp", false, "huawei_vrp")]
	public async Task SendCommandAsync_OnHuawei_AsksThePlatformsOfTheDriverInOrder(string deviceType, bool vrpv8, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);
		HuaweiScript device = new(vrpv8: vrpv8);
		device.ShowOutputs["display version"] = ["VRP software"];
		RecordingParser parser = new(_ => Outcome(ParseStatus.TemplateNotFound));
		await using DeviceSession session = await TestSessions.OpenAsync(device.Attach(_time), TestSessions.Options(deviceType, _time, outputParser: parser));

		// Act
		CommandResult result = await session.SendCommandAsync("display version", _parseOnly, Ct);

		// Assert
		Assert.Equal(expected.Split(','), parser.Calls.Select(static call => call.Platform));
		Assert.Null(result.Parsed);
	}

	/// <summary>
	/// Verifies that a template name that is white space names nothing: the platforms are walked, and only the first call carries the blank name.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ForCiscoXeWithABlankTemplateName_TriesTheIosPlatform()
	{
		// Arrange
		RecordingParser parser = new(_ => Outcome(ParseStatus.TemplateNotFound));
		await using DeviceSession session = await OpenAsync("cisco_xe", parser);

		// Act
		_ = await session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true, TemplateName = "   " }, Ct);

		// Assert
		Assert.Equal(["cisco_xe", "cisco_ios"], parser.Calls.Select(static call => call.Platform));
		Assert.Equal(["   ", null], parser.Calls.Select(static call => call.TemplateName));
	}

	/// <summary>
	/// Verifies that a driver of the host that lists its own platforms is honoured by the session: the parser is asked what the driver lists, in that order.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheDriverOverridesTheList_AsksWhatTheDriverLists()
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add("lab_ios", static () => new ListingIosDriver()).Build();
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show version"] = ["IOS 15.2"];
		RecordingParser parser = new(_ => Outcome(ParseStatus.TemplateNotFound));
		await using DeviceSession session = await TestSessions.OpenAsync(device.Attach(_time), TestSessions.Options("lab_ios", _time, outputParser: parser, driverRegistry: registry));

		// Act
		_ = await session.SendCommandAsync("show version", _parseOnly, Ct);

		// Assert
		Assert.Equal(["lab-first", "lab-second", "cisco_ios"], parser.Calls.Select(static call => call.Platform));
	}

	#endregion
}
