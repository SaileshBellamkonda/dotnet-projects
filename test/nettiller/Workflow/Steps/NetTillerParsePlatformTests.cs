// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests of the platform name the command steps hand to the <see cref="ICliOutputParser"/>: the one a Core session passes
/// (<see cref="DeviceDriver.GetTemplatePlatform(string)"/> of the driver of the device type), not the raw device type.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerParsePlatformTests
{
	private static readonly ParseOutcome _notFound = new(ParseStatus.TemplateNotFound, [], "no template");

	private static readonly ParseOutcome _parsed = new(ParseStatus.Parsed, [new ParsedRecord(new Dictionary<string, string> { ["HOSTNAME"] = "r1" }, new Dictionary<string, IReadOnlyList<string>>())]);

	/// <summary>Gets every registered device type of the built-in registry.</summary>
	public static TheoryData<string> RegisteredDeviceTypes => [.. AllDrivers.Registry.DeviceTypes];

	private static CommandResult Result(string command) => new() { Command = command, Output = "raw text", Prompt = "r1#" };

	private static (NetTillerCommandSteps Steps, FakeCliOutputParser Parser) Create(string deviceType, Func<string, string, string, string?, ParseOutcome>? parse = null, DeviceDriverRegistry? registry = null)
	{
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command)) };
		FakeCliOutputParser parser = new(parse ?? ((_, _, _, _) => _parsed));
		NetTillerCommandSteps steps = TestHarness.Commands(client, parser, coreOptions: TestHarness.CoreOptions(o => o.DeviceType = deviceType), registry: registry);
		return (steps, parser);
	}

	#region Platform names

	/// <summary>
	/// Verifies, for every registered device type, that the step path and the Core session agree: the parser receives
	/// <c>driver.GetTemplatePlatform(deviceType)</c>.
	/// </summary>
	/// <param name="deviceType">The registered device type.</param>
	[Theory]
	[MemberData(nameof(RegisteredDeviceTypes))]
	public async Task SendCommandV2Async_ParseOutput_MatchesWhatACoreSessionPasses(string deviceType)
	{
		// Arrange
		string expected = AllDrivers.Registry.Resolve(deviceType).GetTemplatePlatform(deviceType);
		(NetTillerCommandSteps steps, FakeCliOutputParser parser) = Create(deviceType);

		// Act
		await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(expected, Assert.Single(parser.Calls).Platform);
		Assert.DoesNotContain("_ssh", expected, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("_telnet", expected, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies the fallback for a device type the registry does not know: the device type is passed as it is, a protocol suffix included.
	/// </summary>
	/// <param name="deviceType">The unregistered device type.</param>
	/// <param name="expectedPlatform">The platform the parser must receive.</param>
	[Theory]
	[InlineData("acme_os", "acme_os")]
	[InlineData("acme_os_telnet", "acme_os_telnet")]
	[InlineData("ACME_OS_SERIAL", "ACME_OS_SERIAL")]
	[InlineData("linux_telnet", "linux_telnet")]
	public async Task SendCommandV2Async_ParseOutput_WithAnUnknownDeviceType_PassesItAsItIs(string deviceType, string expectedPlatform)
	{
		// Arrange
		(NetTillerCommandSteps steps, FakeCliOutputParser parser) = Create(deviceType);

		// Act
		await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(expectedPlatform, Assert.Single(parser.Calls).Platform);
	}

	/// <summary>
	/// Verifies that the registry handed to the steps decides (the host's registry, not the built-in one): a device type the host removed
	/// is unknown, and a custom driver names its own platform.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseOutput_UsesTheRegistryOfTheHost()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers
			.RemoveDriver("huawei")
			.AddDriver(AcmePlatformDriver.AcmeOs, static () => new AcmePlatformDriver()));
		(NetTillerCommandSteps removed, FakeCliOutputParser removedParser) = Create("huawei", registry: registry);
		(NetTillerCommandSteps custom, FakeCliOutputParser customParser) = Create("acme_os", registry: registry);
		DeviceCommandRequestV2 request = new("show version") { Options = DeviceCommandOptions.ParseOutput };

		// Act
		await removed.SendCommandV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		await custom.SendCommandV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("huawei", Assert.Single(removedParser.Calls).Platform);
		Assert.Equal("acme-platform", Assert.Single(customParser.Calls).Platform);
	}

	/// <summary>
	/// Verifies that a driver factory of the host that throws while the platform is looked up surfaces as a classified failure, like every other
	/// failure of the step, not as a raw exception.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseOutput_WhenTheDriverFactoryThrows_IsClassifiedByTheExecutor()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers
			.AddDriver(new PlatformDescriptor { Name = "boom_os" }, static () => throw new ArgumentException("The running configuration command must be a single line.")));
		(NetTillerCommandSteps steps, FakeCliOutputParser parser) = Create("boom_os", registry: registry);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:UnknownAfterChange] ", failure.Message, StringComparison.Ordinal);
		Assert.Empty(parser.Calls);
	}

	/// <summary>
	/// Verifies that a request without a device type still parses (with an empty platform, as before) instead of failing on the missing type.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseOutput_WithoutADeviceType_PassesAnEmptyPlatform()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command)) };
		FakeCliOutputParser parser = new((_, _, _, _) => _notFound);
		NetTillerCommandSteps steps = TestHarness.Commands(client, parser, coreOptions: TestHarness.CoreOptions(o => o.DeviceType = null));

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(string.Empty, Assert.Single(parser.Calls).Platform);
		Assert.Equal(DeviceErrorCodes.TEMPLATE_NOT_FOUND, result.ErrorCode);
	}

	#endregion

	#region Fallback platforms

	/// <summary>
	/// Verifies that the step asks the parser for the platforms of the driver in order, while no answer holds records, and reports the last answer: for <c>cisco_xe</c> and the IOS-based wireless controller the
	/// own platform and then <c>cisco_ios</c>, for VRPv8 its own platform and then <c>huawei_vrp</c>, and for the others the platform alone.
	/// </summary>
	/// <param name="deviceType">The configured device type.</param>
	/// <param name="status">The status the parser answers with.</param>
	/// <param name="expectedPlatforms">The platforms the parser is asked, separated by commas.</param>
	/// <param name="expectedCode">The error code the result reports.</param>
	[Theory]
	[InlineData("cisco_xe", ParseStatus.TemplateNotFound, "cisco_xe,cisco_ios", DeviceErrorCodes.TEMPLATE_NOT_FOUND)]
	[InlineData("CISCO_XE", ParseStatus.Failed, "CISCO_XE,cisco_ios", "ParseFailedAfterChange")]
	[InlineData("cisco_ioswlc", ParseStatus.TemplateNotFound, "cisco_ioswlc,cisco_ios", DeviceErrorCodes.TEMPLATE_NOT_FOUND)]
	[InlineData("cisco_ioswlc", ParseStatus.Failed, "cisco_ioswlc,cisco_ios", "ParseFailedAfterChange")]
	[InlineData("huawei_vrpv8", ParseStatus.TemplateNotFound, "huawei_vrpv8,huawei_vrp", DeviceErrorCodes.TEMPLATE_NOT_FOUND)]
	[InlineData("huawei_vrpv8", ParseStatus.Failed, "huawei_vrpv8,huawei_vrp", "ParseFailedAfterChange")]
	[InlineData("cisco_ios", ParseStatus.TemplateNotFound, "cisco_ios", DeviceErrorCodes.TEMPLATE_NOT_FOUND)]
	[InlineData("huawei", ParseStatus.Failed, "huawei_vrp", "ParseFailedAfterChange")]
	public async Task SendCommandV2Async_ParseOutput_AsksThePlatformsOfTheDriverInOrder(string deviceType, ParseStatus status, string expectedPlatforms, string expectedCode)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);
		ArgumentNullException.ThrowIfNull(expectedPlatforms);
		(NetTillerCommandSteps steps, FakeCliOutputParser parser) = Create(deviceType, (_, _, _, _) => new ParseOutcome(status, [], "answer"));

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(expectedPlatforms.Split(','), parser.Calls.Select(static call => call.Platform));
		Assert.Null(result.Parsed);
		Assert.Equal(expectedCode, result.ErrorCode);
	}

	/// <summary>
	/// Verifies, for every registered device type, that the step asks exactly the list the driver gives, the same list a Core session asks.
	/// </summary>
	/// <param name="deviceType">The registered device type.</param>
	[Theory]
	[MemberData(nameof(RegisteredDeviceTypes))]
	public async Task SendCommandV2Async_ParseOutput_WhenNothingParses_AsksTheListOfTheDriverOfEveryRegisteredDeviceType(string deviceType)
	{
		// Arrange
		string[] expected = [.. AllDrivers.Registry.Resolve(deviceType).GetTemplatePlatforms(deviceType)];
		(NetTillerCommandSteps steps, FakeCliOutputParser parser) = Create(deviceType, (_, _, _, _) => _notFound);

		// Act
		await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(expected, parser.Calls.Select(static call => call.Platform));
	}

	/// <summary>
	/// Verifies that the records of the fallback platform are returned when the own platform has no template, and that the platforms after it are not asked.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseOutput_WhenTheFallbackPlatformParses_ReturnsItsRecords()
	{
		// Arrange
		(NetTillerCommandSteps steps, FakeCliOutputParser parser) = Create("cisco_ioswlc", (platform, _, _, _) => platform == "cisco_ios" ? _parsed : _notFound);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show ap summary") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(["cisco_ioswlc", "cisco_ios"], parser.Calls.Select(static call => call.Platform));
		Assert.True(result.IsSuccess());
		Assert.Equal("r1", Assert.Single(result.Parsed!).Values["HOSTNAME"]);
	}

	/// <summary>
	/// Verifies that the parser is asked once when the own platform has records, and that the fallback is not asked.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseOutput_WhenTheOwnPlatformParses_AsksOnce()
	{
		// Arrange
		(NetTillerCommandSteps steps, FakeCliOutputParser parser) = Create("huawei_vrpv8", (_, _, _, _) => _parsed);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("display version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("huawei_vrpv8", Assert.Single(parser.Calls).Platform);
		Assert.True(result.IsSuccess());
	}

	/// <summary>
	/// Verifies that the result carries the error text of the last answer when no platform parses.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseOutput_WhenNoPlatformParses_ReportsTheLastAnswer()
	{
		// Arrange
		(NetTillerCommandSteps steps, _) = Create("cisco_xe", (platform, _, _, _) => new ParseOutcome(ParseStatus.Failed, [], "detail from " + platform));

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("ParseFailedAfterChange", result.ErrorCode);
		Assert.Contains("detail from cisco_ios", result.Error, StringComparison.Ordinal);
		Assert.DoesNotContain("detail from cisco_xe", result.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a named template reaches the parser untouched and alone, and that a name that is white space names nothing, so the platforms are walked and only the first call carries the blank name.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseOutput_OnCiscoXe_PassesTheTemplateNameOnceAndIgnoresABlankName()
	{
		// Arrange
		(NetTillerCommandSteps named, FakeCliOutputParser namedParser) = Create("cisco_xe", (_, _, _, _) => _notFound);
		(NetTillerCommandSteps blank, FakeCliOutputParser blankParser) = Create("cisco_xe", (_, _, _, _) => _notFound);

		// Act
		DeviceCommandResultV2 namedResult = await named.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput, TemplateName = "my" }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		await blank.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput, TemplateName = "  " }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("my", Assert.Single(namedParser.Calls).Template);
		Assert.Equal(DeviceErrorCodes.TEMPLATE_NOT_FOUND, namedResult.ErrorCode);
		Assert.Equal(["cisco_xe", "cisco_ios"], blankParser.Calls.Select(static call => call.Platform));
		Assert.Equal(["  ", null], blankParser.Calls.Select(static call => call.Template));
	}

	/// <summary>
	/// Verifies that a parse that holds no record is a miss like any other, as it is for a Core session: the next platform is asked, and when that answer is the same empty parse it is a success without records.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseOutput_WithAnEmptyParse_AsksTheNextPlatformAndKeepsAnEmptyParseASuccess()
	{
		// Arrange
		(NetTillerCommandSteps xe, FakeCliOutputParser xeParser) = Create("cisco_xe", (_, _, _, _) => new ParseOutcome(ParseStatus.Parsed, []));
		(NetTillerCommandSteps ios, FakeCliOutputParser iosParser) = Create("cisco_ios", (_, _, _, _) => new ParseOutcome(ParseStatus.Parsed, []));

		// Act
		DeviceCommandResultV2 xeResult = await xe.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceCommandResultV2 iosResult = await ios.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(["cisco_xe", "cisco_ios"], xeParser.Calls.Select(static call => call.Platform));
		Assert.True(xeResult.IsSuccess());
		Assert.Empty(xeResult.Parsed!);
		_ = Assert.Single(iosParser.Calls);
		Assert.True(iosResult.IsSuccess());
		Assert.Empty(iosResult.Parsed!);
	}

	/// <summary>
	/// Verifies which answer the step reports for the platforms of a device type that give no record: the first empty one, a success without records, whatever the later ones say; without an empty
	/// one the last. Records of a later platform win over an earlier empty answer.
	/// </summary>
	/// <param name="first">The status of the answer for the own platform.</param>
	/// <param name="second">The status of the answer for the fallback platform.</param>
	/// <param name="expectedCode">The error code the result reports, or <see langword="null"/> for a success.</param>
	/// <param name="records">The number of records of the result of a success.</param>
	[Theory]
	[InlineData(ParseStatus.Empty, ParseStatus.Failed, null, 0)]
	[InlineData(ParseStatus.Empty, ParseStatus.TemplateNotFound, null, 0)]
	[InlineData(ParseStatus.Failed, ParseStatus.Empty, null, 0)]
	[InlineData(ParseStatus.Empty, ParseStatus.Parsed, null, 1)]
	[InlineData(ParseStatus.TemplateNotFound, ParseStatus.Failed, "ParseFailedAfterChange", 0)]
	public async Task SendCommandV2Async_ParseOutput_OnCiscoXe_ReportsTheFirstEmptyAnswerWhenNoPlatformGivesRecords(ParseStatus first, ParseStatus second, string? expectedCode, int records)
	{
		// Arrange
		static ParseOutcome Answer(ParseStatus status) => status == ParseStatus.Parsed ? _parsed : new ParseOutcome(status, [], status == ParseStatus.Empty ? null : "answer");
		(NetTillerCommandSteps steps, FakeCliOutputParser parser) = Create("cisco_xe", (platform, _, _, _) => Answer(platform == "cisco_xe" ? first : second));

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(["cisco_xe", "cisco_ios"], parser.Calls.Select(static call => call.Platform));
		Assert.Equal(expectedCode, result.ErrorCode);
		if (expectedCode is null)
		{
			Assert.Equal(records, result.Parsed!.Count);
		}
		else
		{
			Assert.Null(result.Parsed);
		}
	}

	/// <summary>
	/// Verifies that the batch path asks the platforms of the driver for every command.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_ParseOutput_OnCiscoXe_AsksThePlatformsOfTheDriverForEveryCommand()
	{
		// Arrange
		(NetTillerCommandSteps steps, FakeCliOutputParser parser) = Create("cisco_xe", (_, _, _, _) => _notFound);

		// Act
		DeviceCommandBatchResultV2 batch = await steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show version", "show clock"]) { Options = DeviceCommandOptions.ParseOutput, StopOnError = false }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(["cisco_xe", "cisco_ios", "cisco_xe", "cisco_ios"], parser.Calls.Select(static call => call.Platform));
		Assert.All(batch.Results, static result => Assert.Equal(DeviceErrorCodes.TEMPLATE_NOT_FOUND, result.ErrorCode));
	}

	/// <summary>
	/// Verifies that a driver of the host that lists its own platforms is honoured: the parser is asked what the driver lists, in that order.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseOutput_WhenTheDriverOverridesTheList_AsksWhatTheDriverLists()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddDriver(AcmeListingDriver.AcmeOs, static () => new AcmeListingDriver()));
		(NetTillerCommandSteps steps, FakeCliOutputParser parser) = Create("acme_os", (_, _, _, _) => _notFound, registry);

		// Act
		await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(["acme-first", "acme-second"], parser.Calls.Select(static call => call.Platform));
	}

	#endregion

	#region Registration

	/// <summary>
	/// Verifies that the registered command steps use the driver registry of the container, including the customizations made with
	/// <c>ConfigureDrivers</c>.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_CommandSteps_NameThePlatformWithTheRegistryOfTheHost()
	{
		// Arrange
		FakeCliOutputParser custom = new((_, _, _, _) => _parsed);
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command)) };
		ServiceCollection services = new();
		services.AddSingleton<ICliOutputParser>(custom);
		services.AddSingleton<INetTillerClient>(client);
		services.AddNetTillerWithDefaultDrivers(o =>
		{
			o.Host = "host-from-app";
			o.DeviceType = "acme_os";
		}).ConfigureDrivers(static drivers => drivers.AddDriver(AcmePlatformDriver.AcmeOs, static () => new AcmePlatformDriver()));
		services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
		await using ServiceProvider provider = services.BuildServiceProvider();
		INetTillerCommandSteps steps = provider.GetRequiredService<INetTillerCommandSteps>();

		// Act
		await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("acme-platform", Assert.Single(custom.Calls).Platform);
	}

	#endregion

	private sealed class AcmePlatformDriver() : DeviceDriver(AcmeOs)
	{
		internal static PlatformDescriptor AcmeOs { get; } = new() { Name = "acme_os" };

		public override string GetTemplatePlatform(string deviceType) => "acme-platform";
	}

	private sealed class AcmeListingDriver() : DeviceDriver(AcmeOs)
	{
		internal static PlatformDescriptor AcmeOs { get; } = new() { Name = "acme_os" };

		public override IReadOnlyList<string> GetTemplatePlatforms(string deviceType) => ["acme-first", "acme-second"];
	}
}
