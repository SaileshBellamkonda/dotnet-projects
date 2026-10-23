// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the adapter that presents an <see cref="ICliOutputParser"/> to the structured chain.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CliOutputParserAdapterTests
{
	private const string DEVICE_LINE = "Hostname core-sw-91 serial FOC1234ABCD password hunter2";

	private static ParsedRecord Record(IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, IReadOnlyList<string>>? lists = null) =>
		new(values, lists ?? new Dictionary<string, IReadOnlyList<string>>());

	private static CliOutputParserAdapter Adapter(Func<string, string?, ParseOutcome> respond, List<(string Platform, string? Template)>? calls = null) =>
		new(new CliParser((platform, template) =>
		{
			calls?.Add((platform, template));
			return respond(platform, template);
		}), AllDrivers.Registry);

	[Fact]
	public void Identity_IsTheCliPriorityAndAFixedName()
	{
		// Arrange
		CliOutputParserAdapter adapter = Adapter((_, _) => new ParseOutcome(ParseStatus.TemplateNotFound, []));

		// Act & Assert
		Assert.Equal(StructuredParserPriorities.CLI_ADAPTER, adapter.Priority);
		Assert.Equal(1000, adapter.Priority);
		Assert.Equal("cli-output-parser", adapter.Name);
	}

	[Fact]
	public void TryParse_Records_BecomeAnArrayOfObjectsWithScalarsAndLists()
	{
		// Arrange
		ParsedRecord first = Record(new Dictionary<string, string> { ["version"] = "15.2", ["hostname"] = "r1" }, new Dictionary<string, IReadOnlyList<string>> { ["serial"] = ["A", "B"] });
		ParsedRecord second = Record(new Dictionary<string, string> { ["version"] = "16.9" });
		CliOutputParserAdapter adapter = Adapter((_, _) => new ParseOutcome(ParseStatus.Parsed, [first, second]));

		// Act
		StructuredParseOutcome outcome = adapter.TryParse("cisco_ios", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		JsonArray rows = Assert.IsType<JsonArray>(outcome.Node);
		Assert.Equal(2, rows.Count);
		JsonObject firstRow = Assert.IsType<JsonObject>(rows[0]);
		Assert.Equal("15.2", firstRow["version"]!.GetValue<string>());
		Assert.Equal("r1", firstRow["hostname"]!.GetValue<string>());
		Assert.Equal(["A", "B"], firstRow["serial"]!.AsArray().Select(static item => item!.GetValue<string>()));
		Assert.Equal("16.9", rows[1]!["version"]!.GetValue<string>());
	}

	[Fact]
	public void TryParse_AKeyInBothMaps_KeepsTheList()
	{
		// Arrange
		ParsedRecord record = Record(new Dictionary<string, string> { ["k"] = "scalar" }, new Dictionary<string, IReadOnlyList<string>> { ["k"] = ["one"] });
		CliOutputParserAdapter adapter = Adapter((_, _) => new ParseOutcome(ParseStatus.Parsed, [record]));

		// Act
		StructuredParseOutcome outcome = adapter.TryParse("p", "c", "o", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["one"], outcome.Node![0]!["k"]!.AsArray().Select(static item => item!.GetValue<string>()));
	}

	[Fact]
	public void TryParse_TemplateNotFound_IsNotFound()
	{
		// Arrange
		CliOutputParserAdapter adapter = Adapter((_, _) => new ParseOutcome(ParseStatus.TemplateNotFound, [], "No template found for platform 'p' and command 'c'."));

		// Act
		StructuredParseOutcome outcome = adapter.TryParse("p", "c", "o", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
		Assert.Equal(StructuredParseReason.NoMatch, outcome.Reason);
	}

	/// <summary>An empty outcome is a parse with the empty array, also when a later platform fails.</summary>
	/// <param name="platform">The platform that is asked: with a fallback and without.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xe")]
	public void TryParse_Empty_IsParsedWithAnEmptyArray(string platform)
	{
		// Arrange
		CliOutputParserAdapter adapter = Adapter((asked, _) => new ParseOutcome(asked == platform ? ParseStatus.Empty : ParseStatus.Failed, []));

		// Act
		StructuredParseOutcome outcome = adapter.TryParse(platform, "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal(StructuredParseReason.None, outcome.Reason);
		Assert.Empty(Assert.IsType<JsonArray>(outcome.Node));
	}

	[Theory]
	[InlineData(ParseStatus.Failed)]
	[InlineData(ParseStatus.Parsed)]
	public void TryParse_FailedOrParsedWithoutRecords_IsFailed(ParseStatus status)
	{
		// Arrange
		CliOutputParserAdapter adapter = Adapter((_, _) => new ParseOutcome(status, []));

		// Act
		StructuredParseOutcome outcome = adapter.TryParse("p", "c", "o", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.Equal(StructuredParseReason.ParserFailed, outcome.Reason);
		Assert.Null(outcome.Node);
	}

	[Fact]
	public void TryParse_ErrorTextOfTheCliParser_IsNotForwarded()
	{
		// Arrange: the CLI parser's own text quotes the device line it choked on.
		CliOutputParserAdapter adapter = Adapter((_, _) => new ParseOutcome(ParseStatus.Failed, [], $"Template 'x' failed: no rule matched at line 4; offending text: {DEVICE_LINE}"));

		// Act
		StructuredParseOutcome outcome = adapter.TryParse("p", "c", DEVICE_LINE, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseReason.ParserFailed, outcome.Reason);
		Assert.DoesNotContain("hunter2", outcome.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("offending text", outcome.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("core-sw-91", outcome.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public void TryParse_CiscoXe_IsRetriedWithTheIosPlatform()
	{
		// Arrange
		List<(string Platform, string? Template)> calls = [];
		CliOutputParserAdapter adapter = Adapter(
			(platform, _) => platform == "cisco_ios"
				? new ParseOutcome(ParseStatus.Parsed, [Record(new Dictionary<string, string> { ["version"] = "16.9" })])
				: new ParseOutcome(ParseStatus.TemplateNotFound, []),
			calls);

		// Act
		StructuredParseOutcome outcome = adapter.TryParse("cisco_xe", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["cisco_xe", "cisco_ios"], calls.Select(static call => call.Platform));
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
	}

	[Fact]
	public void TryParse_CiscoXeWithANamedTemplate_IsNotRetried()
	{
		// Arrange
		List<(string Platform, string? Template)> calls = [];
		CliOutputParserAdapter adapter = Adapter((_, _) => new ParseOutcome(ParseStatus.TemplateNotFound, []), calls);

		// Act
		StructuredParseOutcome outcome = adapter.TryParse("cisco_xe", "show version", "out", templateName: "mine", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Single(calls);
		Assert.Equal("mine", calls[0].Template);
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
	}

	[Fact]
	public void TryParse_PassesPlatformCommandHostnameAndTemplateToTheCliParser()
	{
		// Arrange
		CliParser cli = new((_, _) => new ParseOutcome(ParseStatus.TemplateNotFound, []));
		CliOutputParserAdapter adapter = new(cli, AllDrivers.Registry);

		// Act
		_ = adapter.TryParse("juniper_junos", "show interfaces", "the output", "edge-1", "my.template", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(("juniper_junos", "show interfaces", "the output", "edge-1", "my.template"), cli.LastCall);
	}

	[Fact]
	public void TryParse_CancelledToken_Throws()
	{
		// Arrange
		CliOutputParserAdapter adapter = Adapter((_, _) => new ParseOutcome(ParseStatus.TemplateNotFound, []));
		using CancellationTokenSource cancelled = new();
		cancelled.Cancel();

		// Act & Assert
		_ = Assert.Throws<OperationCanceledException>(() => adapter.TryParse("p", "c", "o", cancellationToken: cancelled.Token));
	}

	[Fact]
	public void Constructor_NullParser_Throws()
	{
		// Arrange & Act
		ArgumentNullException ex = Assert.Throws<ArgumentNullException>(() => new CliOutputParserAdapter(null!, AllDrivers.Registry));

		// Assert
		Assert.Equal("parser", ex.ParamName);
	}

	/// <summary>
	/// Verifies the platforms the adapter asks for a platform name: the name itself first, then the fallbacks of the driver the name resolves to in the registry, each name once.
	/// </summary>
	/// <param name="platform">The platform name given to the chain.</param>
	/// <param name="expected">The platforms the CLI parser is asked, separated by commas.</param>
	[Theory]
	[InlineData("cisco_xe", "cisco_xe,cisco_ios")]
	[InlineData("CISCO_XE", "CISCO_XE,cisco_ios")]
	[InlineData("cisco_ioswlc", "cisco_ioswlc,cisco_ios")]
	[InlineData("huawei_vrpv8", "huawei_vrpv8,huawei_vrp")]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData("CISCO_IOS", "CISCO_IOS")]
	[InlineData("huawei_vrp", "huawei_vrp")]
	[InlineData("huawei", "huawei")]
	[InlineData("linux", "linux")]
	[InlineData("cisco_wlc_ssh", "cisco_wlc_ssh")]
	[InlineData("no_such_platform", "no_such_platform")]
	[InlineData("my_cisco_xe_lab", "my_cisco_xe_lab")]
	public void TryParse_AsksTheFallbacksOfTheDriverThePlatformNamesInTheRegistry(string platform, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);
		List<(string Platform, string? Template)> calls = [];
		CliOutputParserAdapter adapter = Adapter((_, _) => new ParseOutcome(ParseStatus.TemplateNotFound, []), calls);

		// Act
		StructuredParseOutcome outcome = adapter.TryParse(platform, "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(expected.Split(','), calls.Select(static call => call.Platform));
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
	}

	/// <summary>
	/// Verifies that the chain and a session agree for every registered device type: asked for the template platform of the device type, the adapter asks exactly the list of the driver.
	/// </summary>
	[Fact]
	public void TryParse_ForTheTemplatePlatformOfEveryRegisteredDeviceType_AsksTheListOfTheDriver()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;
		List<(string Platform, string? Template)> calls = [];
		CliOutputParserAdapter adapter = Adapter((_, _) => new ParseOutcome(ParseStatus.TemplateNotFound, []), calls);

		foreach (string deviceType in registry.DeviceTypes)
		{
			DeviceDriver driver = registry.Resolve(deviceType);
			calls.Clear();

			// Act
			_ = adapter.TryParse(driver.GetTemplatePlatform(deviceType), "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

			// Assert
			Assert.Equal(driver.GetTemplatePlatforms(deviceType), calls.Select(static call => call.Platform));
		}
	}

	/// <summary>
	/// Verifies that the registry of the host decides: a driver of the host that lists a fallback gets it, also through the chain, and a name that the registry of the host does not hold gets none, the alias of IOS included when the host has
	/// no Cisco driver.
	/// </summary>
	[Fact]
	public void TryParse_WithTheRegistryOfTheHost_AsksTheFallbacksOfItsDrivers()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf("lab_os", () => new DescriptorDriver(LabDescriptor()));
		List<(string Platform, string? Template)> calls = [];
		CliOutputParserAdapter adapter = new(new CliParser((platform, template) =>
		{
			calls.Add((platform, template));
			return new ParseOutcome(ParseStatus.TemplateNotFound, []);
		}), registry);

		// Act
		_ = adapter.TryParse("lab_os", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);
		_ = adapter.TryParse("cisco_xe", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["lab_os", "cisco_ios", "cisco_xe"], calls.Select(static call => call.Platform));
	}

	/// <summary>
	/// Verifies that a driver of the host that overrides the list is honoured: the adapter asks the entries after the first one the driver lists.
	/// </summary>
	[Fact]
	public void TryParse_WhenTheDriverOverridesTheList_AsksWhatTheDriverLists()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf("lab_os", () => new ListingDriver(LabDescriptor(), "lab_os", "second_platform", "third_platform"));
		List<(string Platform, string? Template)> calls = [];
		CliOutputParserAdapter adapter = new(new CliParser((platform, template) =>
		{
			calls.Add((platform, template));
			return new ParseOutcome(ParseStatus.TemplateNotFound, []);
		}), registry);

		// Act
		_ = adapter.TryParse("lab_os", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["lab_os", "second_platform", "third_platform"], calls.Select(static call => call.Platform));
	}

	/// <summary>
	/// Verifies that a driver factory of the host that throws costs the fallbacks and nothing else: the platform is asked alone and no exception reaches the chain.
	/// </summary>
	[Fact]
	public void TryParse_WhenTheDriverFactoryThrows_AsksThePlatformAlone()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf("boom_os", static () => throw new InvalidOperationException("The factory is broken."));
		List<(string Platform, string? Template)> calls = [];
		CliOutputParserAdapter adapter = new(new CliParser((platform, template) =>
		{
			calls.Add((platform, template));
			return new ParseOutcome(ParseStatus.TemplateNotFound, []);
		}), registry);

		// Act
		StructuredParseOutcome outcome = adapter.TryParse("boom_os", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["boom_os"], calls.Select(static call => call.Platform));
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
	}

	/// <summary>
	/// Verifies that the driver of a platform is created once and not for every parse, whatever the letter case of the platform name: creating a driver validates its whole description.
	/// </summary>
	[Fact]
	public void TryParse_CalledManyTimes_CreatesTheDriverOfAPlatformOnce()
	{
		// Arrange
		int created = 0;
		DeviceDriverRegistry registry = RegistryOf("lab_os", () =>
		{
			created++;
			return new DescriptorDriver(LabDescriptor());
		});
		CliOutputParserAdapter adapter = new(new CliParser((_, _) => new ParseOutcome(ParseStatus.TemplateNotFound, [])), registry);

		// Act
		for (int i = 0; i < 3; i++)
		{
			_ = adapter.TryParse("lab_os", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);
		}

		_ = adapter.TryParse("LAB_OS", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, created);
	}

	/// <summary>
	/// Verifies that a blank template name names nothing: the platforms are walked, and only the first call carries the blank name.
	/// </summary>
	[Fact]
	public void TryParse_CiscoXeWithABlankTemplateName_IsRetried()
	{
		// Arrange
		List<(string Platform, string? Template)> calls = [];
		CliOutputParserAdapter adapter = Adapter((_, _) => new ParseOutcome(ParseStatus.TemplateNotFound, []), calls);

		// Act
		_ = adapter.TryParse("cisco_xe", "show version", "out", templateName: " ", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal([("cisco_xe", " "), ("cisco_ios", null)], calls);
	}

	[Fact]
	public void TryParse_HandsItsTokenToTheParser()
	{
		// Arrange
		using CancellationTokenSource caller = new();
		CliParser parser = new((_, _) => new ParseOutcome(ParseStatus.TemplateNotFound, []));
		CliOutputParserAdapter adapter = new(parser, AllDrivers.Registry);

		// Act
		_ = adapter.TryParse("cisco_ios", "show version", "out", cancellationToken: caller.Token);

		// Assert
		Assert.Equal(caller.Token, parser.LastToken);
	}

	[Fact]
	public void TryParse_InTheChain_WhenTheTimeLimitRunsOutDuringTheParse_TheParserSeesItAndTheChainReportsTheLimit()
	{
		// Arrange
		ManualTimeProvider time = new();
		CliParser parser = null!;
		parser = new((_, _) =>
		{
			time.Advance(TimeSpan.FromSeconds(10));
			parser.LastToken.ThrowIfCancellationRequested();
			return new ParseOutcome(ParseStatus.Parsed, [Record(new Dictionary<string, string> { ["version"] = "15.2" })]);
		});
		StructuredOutputParserChain chain = new([new CliOutputParserAdapter(parser, AllDrivers.Registry)], new StructuredParseLimits { Timeout = TimeSpan.FromSeconds(5) }, time);

		// Act
		StructuredParseOutcome outcome = chain.TryParse("cisco_ios", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.Equal(StructuredParseReason.TimedOut, outcome.Reason);
	}

	private static PlatformDescriptor LabDescriptor() => VendorDescriptors.Frr() with { Name = "lab_os", TemplatePlatform = "lab_os", TemplateFallbackPlatforms = ["cisco_ios"] };

	private static DeviceDriverRegistry RegistryOf(string name, Func<DeviceDriver> factory) =>
		DeviceDriverRegistry.CreateBuilder().Add(name, factory).Build();

	private sealed class ListingDriver(PlatformDescriptor descriptor, params IReadOnlyList<string> platforms) : DeviceDriver(descriptor)
	{
		public override IReadOnlyList<string> GetTemplatePlatforms(string deviceType) => platforms;
	}

	private sealed class CliParser(Func<string, string?, ParseOutcome> respond) : ICliOutputParser
	{
		public (string Platform, string Command, string Output, string? Hostname, string? TemplateName)? LastCall { get; private set; }

		public CancellationToken LastToken { get; private set; }

		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
		{
			LastCall = (platform, command, rawOutput, hostname, templateName);
			LastToken = cancellationToken;
			return respond(platform, templateName);
		}
	}
}
