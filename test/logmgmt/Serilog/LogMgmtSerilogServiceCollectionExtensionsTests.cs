// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using WireLogEntry = GoldBull.Core.Logging.LogEntry;

namespace GoldBull.LogMgmt;

/// <summary>
/// Proves <see cref="LogMgmtSerilogServiceCollectionExtensions.AddGrpcLogClientSerilogSink"/> wires the sink to the right
/// gRPC client for each combination of keyed and non-keyed sink and client registrations.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class LogMgmtSerilogServiceCollectionExtensionsTests
{
	[Theory]
	[InlineData(null, null)]
	[InlineData("sink", null)]
	[InlineData(null, "client")]
	[InlineData("sink", "client")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddGrpcLogClientSerilogSink_ResolvesASinkThatStreamsToTheClientTheKeysSelect(string? sinkKey, string? clientKey)
	{
		RecordingLogClient selectedClient = new();
		RecordingLogClient otherClient = new();
		ServiceCollection services = new();
		if (clientKey is null)
		{
			services.AddSingleton<GoldBull.Core.Logging.Log.LogClient>(selectedClient);
			services.AddKeyedSingleton<GoldBull.Core.Logging.Log.LogClient>("unrelated", otherClient);
		}
		else
		{
			services.AddKeyedSingleton<GoldBull.Core.Logging.Log.LogClient>(clientKey, selectedClient);
			services.AddSingleton<GoldBull.Core.Logging.Log.LogClient>(otherClient);
		}

		services.AddGrpcLogClientSerilogSink("app-1", sinkKey, clientKey);
		await using ServiceProvider provider = services.BuildServiceProvider();

		IBatchedLogEventSink sink = sinkKey is null
			? provider.GetRequiredService<IBatchedLogEventSink>()
			: provider.GetRequiredKeyedService<IBatchedLogEventSink>(sinkKey);
		await sink.EmitBatchAsync([CreateEvent()]).ConfigureAwait(true);

		Assert.Equal(1, selectedClient.StreamCallCount);
		Assert.Equal(0, otherClient.StreamCallCount);
		Assert.Equal("app-1", Assert.Single(selectedClient.LastWriter!.Messages).ApplicationId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddGrpcLogClientSerilogSink_WithAKeyedSink_DoesNotRegisterANonKeyedSink()
	{
		ServiceCollection services = new();
		services.AddGrpcLogClientSerilogSink("app-1", sinkServiceKey: "sink");
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Null(provider.GetService<IBatchedLogEventSink>());
		Assert.NotNull(provider.GetKeyedService<IBatchedLogEventSink>("sink"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddGrpcLogClientSerilogSink_WhenTheClientIsNotRegistered_FailsOnFirstUseNotOnResolution()
	{
		ServiceCollection services = new();
		services.AddGrpcLogClientSerilogSink("app-1");
		using ServiceProvider provider = services.BuildServiceProvider();

		IBatchedLogEventSink sink = provider.GetRequiredService<IBatchedLogEventSink>();

		Assert.NotNull(sink);
		await Assert.ThrowsAsync<InvalidOperationException>(() => sink.EmitBatchAsync([CreateEvent()])).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddGrpcLogClientSerilogSink_WithInvalidArguments_Throws()
	{
		Assert.Throws<ArgumentNullException>(() => LogMgmtSerilogServiceCollectionExtensions.AddGrpcLogClientSerilogSink(null!, "app-1"));
		Assert.Throws<ArgumentException>(() => new ServiceCollection().AddGrpcLogClientSerilogSink(" "));
	}

	private static LogEvent CreateEvent() => new(
		new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
		LogEventLevel.Information,
		null,
		new MessageTemplateParser().Parse("hello"),
		[]);
}
