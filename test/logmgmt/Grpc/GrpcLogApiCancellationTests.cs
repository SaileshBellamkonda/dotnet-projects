// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using WireLogEntry = GoldBull.Core.Logging.LogEntry;

namespace GoldBull.LogMgmt;

/// <summary>
/// Proves <see cref="GrpcLogApi"/> hands the cancellation token of the call itself to the repository.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GrpcLogApiCancellationTests
{
	[Fact]
	public async Task Write_PassesTheTokenOfTheCall()
	{
		using CancellationTokenSource call = new();
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);

		_ = await api.Write(WireLogEntryFactory.ValidRange(1)[0], new StubServerCallContext(call.Token)).ConfigureAwait(true);

		Assert.Equal(call.Token, Assert.Single(repository.Tokens));
	}

	[Fact]
	public async Task Stream_PassesTheTokenOfTheCallToEveryChunk()
	{
		using CancellationTokenSource call = new();
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);
		SequenceStreamReader<WireLogEntry> reader = new(WireLogEntryFactory.ValidRange(501));

		_ = await api.Stream(reader, new StubServerCallContext(call.Token)).ConfigureAwait(true);

		Assert.Equal([call.Token, call.Token], repository.Tokens);
	}
}
