// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests that dropping what a device has sent and not been read (the step before a prompt probe) is bounded: by the output limit of the operation, and by the token of the caller.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReadEngineClearBoundTests
{
	private const int CHUNK = 1000;

	private const int CHUNKS = 100_000;

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private ReadEngine NewEngine(FloodTransport transport) => new(transport, _time, new PatternCache());

	/// <summary>
	/// Verifies that a device that keeps sending while the output is dropped stops the drain at the limit with the limit exception, instead of draining it all.
	/// </summary>
	[Fact]
	public async Task Clear_WhenTheDeviceKeepsSending_StopsAtTheLimit()
	{
		// Arrange
		await using FloodTransport transport = new(_time, CHUNKS, CHUNK);
		ReadEngine engine = NewEngine(transport);

		// Act
		DeviceOutputLimitExceededException failure = Assert.Throws<DeviceOutputLimitExceededException>(() => engine.Clear(10_000, Ct));

		// Assert
		Assert.Equal(10_000, failure.Limit);
		Assert.True(transport.Calls < CHUNKS, $"The drain took {transport.Calls} chunks.");
		Assert.True(transport.Calls <= 12, $"The drain took {transport.Calls} chunks for a limit of 10 000 characters.");
	}

	/// <summary>
	/// Verifies that a token that is already cancelled stops the drain before it takes anything.
	/// </summary>
	[Fact]
	public async Task Clear_WithACancelledToken_ThrowsBeforeTakingAnything()
	{
		// Arrange
		await using FloodTransport transport = new(_time, CHUNKS, CHUNK);
		ReadEngine engine = NewEngine(transport);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act
		_ = Assert.ThrowsAny<OperationCanceledException>(() => engine.Clear(10_000, cancelled.Token));

		// Assert
		Assert.Equal(0, transport.Calls);
	}

	/// <summary>
	/// Verifies that a token that is cancelled while the drain runs stops it at the next chunk.
	/// </summary>
	[Fact]
	public async Task Clear_WhenTheTokenIsCancelledWhileDraining_StopsAtTheNextChunk()
	{
		// Arrange
		using CancellationTokenSource cancellation = new();
		await using FloodTransport transport = new(_time, CHUNKS, CHUNK) { AfterCall = (call, _) => { if (call == 3) { cancellation.Cancel(); } } };
		ReadEngine engine = NewEngine(transport);

		// Act
		_ = Assert.ThrowsAny<OperationCanceledException>(() => engine.Clear(int.MaxValue, cancellation.Token));

		// Assert
		Assert.Equal(3, transport.Calls);
	}

	/// <summary>
	/// Verifies that output within the limit is dropped completely, as before.
	/// </summary>
	[Fact]
	public async Task Clear_WhenTheOutputIsWithinTheLimit_DropsItAll()
	{
		// Arrange
		await using FloodTransport transport = new(_time, 5, CHUNK);
		ReadEngine engine = NewEngine(transport);

		// Act
		engine.Clear(10_000, Ct);

		// Assert
		Assert.Equal(6, transport.Calls);
		Assert.Equal(0, engine.RetainedLength);
		Assert.Equal(string.Empty, transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies that a prompt probe of a device that floods the channel fails with the limit exception of the connection before it writes the Enter key.
	/// </summary>
	[Fact]
	public async Task FindPromptAsync_WhenTheDeviceFloodsTheChannel_ThrowsTheLimitExceptionBeforeWriting()
	{
		// Arrange
		await using FloodTransport transport = new(_time, CHUNKS, CHUNK);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "cisco_ios",
			Transport = TransportDescriptor.ForSshLike(),
			TimeProvider = _time,
			MaxBufferedOutputLength = 10_000,
		};
		SessionContext context = new(transport, options, VendorDescriptors.CiscoIos(), new SecretSet(TestSessions.PASSWORD, TestSessions.SECRET), new PatternCache());

		// Act
		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => context.FindPromptAsync(clear: true, rebase: false, Ct).AsTask());

		// Assert
		Assert.Empty(transport.Writes);
		Assert.True(transport.Calls <= 12, $"The drain took {transport.Calls} chunks for a limit of 10 000 characters.");
	}

	/// <summary>A transport that has a number of chunks queued and answers every read with the next one, so a drain that is not bounded takes all of them.</summary>
	private sealed class FloodTransport(ManualTimeProvider time, int chunks, int chunkLength) : IDeviceTransport
	{
		private readonly string _chunk = new('x', chunkLength);

		private readonly List<string> _writes = [];

		private int _calls;

		public int Calls => Volatile.Read(ref _calls);

		public IReadOnlyList<string> Writes => _writes;

		/// <summary>Gets or sets what runs after a read, with its number (counted from one) and the number of chunks left.</summary>
		public Action<int, int>? AfterCall { get; set; }

		public bool IsAlive => true;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
		{
			_writes.Add(data);
			return ValueTask.CompletedTask;
		}

		public string ReadAvailable()
		{
			int call = Interlocked.Increment(ref _calls);
			string text = call <= chunks ? _chunk : string.Empty;
			AfterCall?.Invoke(call, Math.Max(0, chunks - call));
			return text;
		}

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
		{
			// Nothing to wait for: the fake clock moves by the wait, so that a read that finds nothing ends by its timeout.
			time.Advance(timeout);
			return ValueTask.FromResult(false);
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
