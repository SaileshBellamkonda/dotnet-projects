// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Runs the tests that count threads by name or assert a time bound one at a time, alone in the process, so that the threads of another test cannot be mistaken for a leak and the load of
/// another test cannot delay a continuation past a bound.
/// </summary>
[CollectionDefinition(NAME, DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit finds a collection definition by reflection over public types.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The name says what it is: the definition of an xunit collection.")]
public sealed class SshExclusiveCollection
{
	/// <summary>The name of the collection.</summary>
	public const string NAME = "SshExclusive";
}

/// <summary>
/// The client-first teardown against the in-process server.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class TeardownTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Category", "Slow")]
	public async Task CloseLoop_300Cycles_AllCloseWithinTheBound_AndNoThreadIsLeft()
	{
		// 300 is the gate; NETTILLER_CLOSE_LOOP_CYCLES raises it for a longer soak (the deadlock this guards against hung about one close in a thousand when the stream was disposed first).
		int cycles = int.TryParse(Environment.GetEnvironmentVariable("NETTILLER_CLOSE_LOOP_CYCLES"), NumberStyles.None, CultureInfo.InvariantCulture, out int requested) && requested >= 300 ? requested : 300;
		using CarrierServer server = new();

		CloseLoopResult result = await TeardownScenarios.CloseLoopAsync(server, cycles, closeBound: TimeSpan.FromSeconds(5), maxJitterMicroseconds: 2500, Ct);

		TestMetrics.Report("in-process client-first close loop: " + result);
		Assert.Equal(cycles, result.Completed);
		Assert.Equal(0, result.AbandonedCloses);
		Assert.Equal(0, result.ReadersStillAlive);
		Assert.Equal(0, result.ClosersStillAlive);
		Assert.True(result.LeakedThreads is null or 0, $"Threads were left behind: {result}");
		Assert.True(await server.WaitForNoSessionsAsync(TimeSpan.FromSeconds(15), Ct));
	}

	[Fact]
	public async Task CloseLoop_SmokeRun_ClosesCleanly()
	{
		using CarrierServer server = new();

		CloseLoopResult result = await TeardownScenarios.CloseLoopAsync(server, cycles: 20, closeBound: TimeSpan.FromSeconds(5), maxJitterMicroseconds: 2500, Ct);

		TestMetrics.Report("in-process client-first close smoke run: " + result);
		Assert.Equal(20, result.Completed);
		Assert.Equal(0, result.AbandonedCloses);
		Assert.Equal(0, result.ReadersStillAlive + result.ClosersStillAlive);
		Assert.True(result.LeakedThreads is null or 0, result.ToString());
	}

	[Fact]
	public async Task Abort_FromManyThreads_IsIdempotent_AndFreesTheWait()
	{
		using CarrierServer server = new();

		await TeardownScenarios.AbortFromManyThreadsIsIdempotentAsync(server, Ct);
	}

	[Fact]
	public async Task DroppedConnection_WakesTheReader()
	{
		using CarrierServer server = new();

		await TeardownScenarios.DroppedConnectionWakesTheReaderAsync(server, Ct);
	}

	[Fact]
	public async Task OutputBeforeARemoteClose_IsStillReadable()
	{
		using CarrierServer server = new();

		await TeardownScenarios.OutputBeforeARemoteCloseIsStillReadableAsync(server, Ct);
	}

	[Fact]
	public async Task OutputBeforeARemoteClose_IsStillReadable_WhenTheReaderIsBehindTheClose()
	{
		using CarrierServer server = new();

		await TeardownScenarios.OutputIsStillReadableWhenTheReaderIsBehindTheCloseAsync(server, Ct);
	}

	[Fact]
	public async Task OutputOfAShellClosedBeforeTheTransportStarted_IsStillReadable()
	{
		using CarrierServer server = new();

		await TeardownScenarios.OutputOfAShellClosedBeforeTheTransportStartedIsStillReadableAsync(server, Ct);
	}

	[Fact]
	public async Task TransportStartedOnAClosingConnection_IsClosedAtOnce()
	{
		using CarrierServer server = new();

		await TeardownScenarios.TransportStartedOnAClosingConnectionIsClosedAtOnceAsync(server, Ct);
	}

	[Fact]
	public async Task Dispose_IsIdempotent_AndSafeFromManyThreads()
	{
		using CarrierServer server = new();

		await TeardownScenarios.DisposeIsIdempotentAndConcurrentAsync(server, Ct);
	}
}
