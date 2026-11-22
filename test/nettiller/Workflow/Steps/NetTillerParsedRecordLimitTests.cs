// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Unit tests of what the command steps do with parsed output: the record and size limits that keep a result small, the truncation flag,
/// and the failure text of a template that rejects the output, which must never quote a device line.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerParsedRecordLimitTests
{
	private const string ERROR_CATALOG = "catalog 1\nentry `cisco_ios` `sh(o(w)?)? er(r(o(r)?)?)?` uses cisco_ios_show_error\n";
	private const string ERROR_TEMPLATE = "textextract 1\n\nfield A `\\S+`\n\nstate Start\n  match `ok {{A}}` then emit\n  match `bad` then abort \"unexpected line\"\n";

	private static TextExtractCliOutputParser ErrorParser()
	{
		CatalogParseResult catalog = TemplateCatalog.Parse(ERROR_CATALOG);
		Assert.True(catalog.Succeeded);
		TemplateLibrary library = new(catalog.Catalog!, static name => name == "cisco_ios_show_error" ? ERROR_TEMPLATE : null);
		return new TextExtractCliOutputParser(new LibraryTemplateProvider(library));
	}

	private static ParsedRecord Record(string value, params IReadOnlyList<string> items)
		=> new(new Dictionary<string, string> { ["name"] = value }, new Dictionary<string, IReadOnlyList<string>> { ["ports"] = items });

	private static FakeCliOutputParser ParserOf(int records, string value = "x")
		=> new((_, _, _, _) => new ParseOutcome(ParseStatus.Parsed, [.. Enumerable.Range(0, records).Select(_ => Record(value))]));

	private static NetTillerCommandSteps Commands(FakeNetTillerClient client, ICliOutputParser parser, Action<NetTillerStepOptions>? configure = null)
		=> TestHarness.Commands(client, parser, TestHarness.StepOptions(configure));

	private static FakeNetTillerClient ClientWithOutput(string output = "raw output")
		=> new() { OnSendCommand = (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = output, Prompt = "r1#" }) };

	#region Record limits

	/// <summary>
	/// Verifies that records past the count limit are dropped and the result says so, while the records within the limit are complete.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_MoreRecordsThanTheLimit_KeepsTheLimitAndFlagsTheResult()
	{
		// Arrange
		NetTillerCommandSteps steps = Commands(ClientWithOutput(), ParserOf(5), o => o.MaxParsedRecords = 2);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.IsSuccess());
		Assert.Equal(2, result.Parsed!.Count);
		Assert.True(result.ParsedTruncated);
		Assert.All(result.Parsed, static record => Assert.Equal("x", record.Values["name"]));
	}

	/// <summary>
	/// Verifies that records within the limits are all returned and the flag stays off, including exactly at the count limit.
	/// </summary>
	/// <param name="records">How many records the parser produced.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(3)]
	public async Task SendCommandV2Async_RecordsWithinTheLimits_AreAllReturnedUnflagged(int records)
	{
		// Arrange
		NetTillerCommandSteps steps = Commands(ClientWithOutput(), ParserOf(records), o => o.MaxParsedRecords = 3);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(records, result.Parsed!.Count);
		Assert.False(result.ParsedTruncated);
	}

	/// <summary>
	/// Verifies that the size limit cuts records too, whole records only, and that a single record larger than the limit yields none.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_RecordsLargerThanTheSizeLimit_AreCutAtARecordBoundary()
	{
		// Arrange
		string value = new('v', 100);
		long oneRecord = ParsedRecordBudget.Measure(new DeviceParsedRecordV2(new Dictionary<string, string> { ["name"] = value }, new Dictionary<string, List<string>> { ["ports"] = [] }));
		NetTillerCommandSteps twoFit = Commands(ClientWithOutput(), ParserOf(10, value), o => o.MaxParsedLength = (int)(oneRecord * 2));
		NetTillerCommandSteps noneFits = Commands(ClientWithOutput(), ParserOf(10, value), o => o.MaxParsedLength = (int)oneRecord - 1);
		DeviceCommandRequestV2 request = new("show version") { Options = DeviceCommandOptions.ParseOutput };

		// Act
		DeviceCommandResultV2 cut = await twoFit.SendCommandV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceCommandResultV2 empty = await noneFits.SendCommandV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(2, cut.Parsed!.Count);
		Assert.True(cut.ParsedTruncated);
		Assert.Empty(empty.Parsed!);
		Assert.True(empty.ParsedTruncated);
	}

	/// <summary>
	/// Verifies that a result that returns only the parsed records still reports the truncation, since the raw text that would have shown the rest
	/// is dropped by the request.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ReturnParsedOnlyWithTooManyRecords_FlagsTheTruncation()
	{
		// Arrange
		NetTillerCommandSteps steps = Commands(ClientWithOutput(), ParserOf(4), o => o.MaxParsedRecords = 1);

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ReturnParsedOnly }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Null(result.Output);
		Assert.Single(result.Parsed!);
		Assert.True(result.ParsedTruncated);
	}

	/// <summary>
	/// Verifies that the commands of a batch share one budget: the limit counts across commands, a command that finds the budget spent returns no
	/// records and is flagged, and one that produced none is not.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_TheBatchSharesTheRecordBudget()
	{
		// Arrange
		int call = 0;
		FakeCliOutputParser parser = new((_, _, _, _) => new ParseOutcome(ParseStatus.Parsed, [.. Enumerable.Range(0, ++call == 3 ? 0 : 2).Select(_ => Record("x"))]));
		NetTillerCommandSteps steps = Commands(ClientWithOutput(), parser, o => o.MaxParsedRecords = 3);

		// Act
		DeviceCommandBatchResultV2 result = await steps.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["c1", "c2", "c3"]) { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal([2, 1, 0], result.Results.Select(static r => r.Parsed!.Count));
		Assert.Equal([false, true, false], result.Results.Select(static r => r.ParsedTruncated));
	}

	/// <summary>
	/// Verifies that a parse that produced nothing to return is unaffected, and that the defaults do not cut an ordinary result.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_WithTheDefaultLimits_DoesNotCutAnOrdinaryResult()
	{
		// Arrange
		NetTillerCommandSteps steps = Commands(ClientWithOutput(), ParserOf(500));

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(500, result.Parsed!.Count);
		Assert.False(result.ParsedTruncated);
	}

	#endregion

	#region Parse failure text

	/// <summary>
	/// Verifies, over the real parser, that a template that aborts on a device line reports the template and the diagnostic code but never
	/// the device line, in the result of the step: the text is persisted in the workflow history, whatever the request asked to keep.
	/// </summary>
	/// <param name="options">The request options.</param>
	[Theory]
	[InlineData(DeviceCommandOptions.ParseOutput)]
	[InlineData(DeviceCommandOptions.ParseOutput | DeviceCommandOptions.SkipOutput)]
	[InlineData(DeviceCommandOptions.ReturnParsedOnly)]
	public async Task SendCommandV2Async_ATemplateErrorOnADeviceLine_NeverQuotesTheLine(DeviceCommandOptions options)
	{
		// Arrange
		const string DEVICE_LINE = "bad snmp-server community S3cr3t-Community-String RW";
		FakeNetTillerClient client = ClientWithOutput($"ok 1\n{DEVICE_LINE}\n");
		NetTillerCommandSteps steps = TestHarness.Commands(client, ErrorParser(), coreOptions: TestHarness.CoreOptions());

		// Act
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2("show error") { Options = options }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("ParseFailedAfterChange", result.ErrorCode);
		Assert.NotNull(result.Error);
		Assert.DoesNotContain("S3cr3t", result.Error, StringComparison.Ordinal);
		Assert.DoesNotContain("snmp-server", result.Error, StringComparison.Ordinal);
		Assert.Contains("cisco_ios_show_error", result.Error, StringComparison.Ordinal);
		Assert.Contains("TX1001", result.Error, StringComparison.Ordinal);
	}

	#endregion
}
