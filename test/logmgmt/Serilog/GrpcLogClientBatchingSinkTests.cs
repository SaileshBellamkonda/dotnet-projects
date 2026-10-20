// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using WireLogEntry = GoldBull.Core.Logging.LogEntry;

namespace GoldBull.LogMgmt;

/// <summary>Proves <see cref="GrpcLogClientBatchingSink"/> forwards a Serilog batch to the gRPC client as one completed stream.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class GrpcLogClientBatchingSinkTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EmitBatchAsync_StreamsEveryEventMappedAndCompletesTheStream()
	{
		RecordingLogClient client = new();
		GrpcLogClientBatchingSink sink = new(CreateLazyClient(client), "app-1");
		LogEvent first = CreateEvent(LogEventLevel.Warning, "Disk {Drive} full", new LogEventProperty("Drive", new ScalarValue("C")));
		LogEvent second = CreateEvent(LogEventLevel.Fatal, "Crashed");

		await sink.EmitBatchAsync([first, second]).ConfigureAwait(true);

		RecordingClientStreamWriter<WireLogEntry> writer = Assert.IsType<RecordingClientStreamWriter<WireLogEntry>>(client.LastWriter);
		Assert.True(writer.IsCompleted);
		Assert.Equal(2, writer.Messages.Count);
		Assert.Equal("app-1", writer.Messages[0].ApplicationId);
		Assert.Equal(LogEntryLevel.Warning, writer.Messages[0].Level);
		Assert.Contains("full", writer.Messages[0].Message, StringComparison.Ordinal);
		Assert.True(writer.Messages[0].Properties.ContainsKey("Drive"));
		Assert.Equal(LogEntryLevel.Critical, writer.Messages[1].Level);
		Assert.Equal("Crashed", writer.Messages[1].Message);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EmitBatchAsync_WithAnEmptyBatch_DoesNotResolveOrCallTheClient()
	{
		RecordingLogClient client = new();
		GrpcLogClientBatchingSink sink = new(CreateLazyClient(client), "app-1");

		await sink.EmitBatchAsync([]).ConfigureAwait(true);

		Assert.Equal(0, client.StreamCallCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_WithABlankApplicationId_Throws()
	{
		LazyGrpcLogClient lazyClient = CreateLazyClient(new RecordingLogClient());

		Assert.Throws<ArgumentException>(() => new GrpcLogClientBatchingSink(lazyClient, " "));
		Assert.Throws<ArgumentNullException>(() => new GrpcLogClientBatchingSink(null!, "app-1"));
	}

	[Theory]
	[InlineData(null, 30)]
	[InlineData(5, 5)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EmitBatchAsync_GivesTheCallADeadline(int? timeoutSeconds, int expectedSeconds)
	{
		RecordingLogClient client = new();
		TimeSpan? timeout = timeoutSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null;
		GrpcLogClientBatchingSink sink = new(CreateLazyClient(client), "app-1", timeout);
		DateTime before = DateTime.UtcNow;

		await sink.EmitBatchAsync([CreateEvent(LogEventLevel.Information, "Started")]).ConfigureAwait(true);

		DateTime deadline = Assert.NotNull(client.LastOptions.Deadline);
		Assert.InRange(deadline, before.AddSeconds(expectedSeconds), DateTime.UtcNow.AddSeconds(expectedSeconds));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EmitBatchAsync_SendsTextValuesWithoutQuotes()
	{
		RecordingLogClient client = new();
		GrpcLogClientBatchingSink sink = new(CreateLazyClient(client), "app-1");
		LogEvent logEvent = CreateEvent(
			LogEventLevel.Information,
			"Values",
			new LogEventProperty("Text", new ScalarValue("C")),
			new LogEventProperty("Letter", new ScalarValue('x')),
			new LogEventProperty("Flag", new ScalarValue(true)),
			new LogEventProperty("Missing", new ScalarValue(null)));

		await sink.EmitBatchAsync([logEvent]).ConfigureAwait(true);

		WireLogEntry entry = Assert.Single(Assert.IsType<RecordingClientStreamWriter<WireLogEntry>>(client.LastWriter).Messages);
		Assert.Equal("C", entry.Properties["Text"]);
		Assert.Equal("x", entry.Properties["Letter"]);
		Assert.Equal("True", entry.Properties["Flag"]);
		Assert.Equal("null", entry.Properties["Missing"]);
	}

	[Theory]
	[InlineData("en-US")]
	[InlineData("tr-TR")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EmitBatchAsync_FormatsNumbersTheSameUnderEveryCulture(string culture)
	{
		RecordingLogClient client = new();
		GrpcLogClientBatchingSink sink = new(CreateLazyClient(client), "app-1");
		LogEvent logEvent = CreateEvent(LogEventLevel.Information, "Used {Ratio}", new LogEventProperty("Ratio", new ScalarValue(1234.5)));
		CultureInfo previous = CultureInfo.CurrentCulture;

		try
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
			await sink.EmitBatchAsync([logEvent]).ConfigureAwait(true);
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}

		WireLogEntry entry = Assert.Single(Assert.IsType<RecordingClientStreamWriter<WireLogEntry>>(client.LastWriter).Messages);
		Assert.Equal("Used 1234.5", entry.Message);
		Assert.Equal("1234.5", entry.Properties["Ratio"]);
	}

	private static LazyGrpcLogClient CreateLazyClient(RecordingLogClient client)
	{
		ServiceCollection services = new();
		services.AddSingleton<GoldBull.Core.Logging.Log.LogClient>(client);
		return new LazyGrpcLogClient(services.BuildServiceProvider(), null);
	}

	private static LogEvent CreateEvent(LogEventLevel level, string template, params LogEventProperty[] properties) => new(
		new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
		level,
		null,
		new MessageTemplateParser().Parse(template),
		properties);
}
