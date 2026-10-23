// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the timed collection of the read engine: a wait that is made of reads, so that nothing sleeps and a flood is stopped at the limit.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReadEnginePauseTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private ReadEngine NewEngine(ScriptedDeviceTransport transport) => new(transport, _time, new PatternCache());

	/// <summary>
	/// Verifies that a pause lasts its duration on the clock of the engine and keeps what arrived during it for the next read.
	/// </summary>
	[Fact]
	public async Task PauseAsync_LastsItsDuration_AndKeepsWhatArrived()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		_ = transport.EmitAfter(TimeSpan.FromSeconds(1), "late text\r\nrouter#");
		ReadEngine engine = NewEngine(transport);

		// Act
		await engine.PauseAsync(TimeSpan.FromSeconds(3), 1000, Ct);
		ReadResult result = await engine.ReadAsync(new ReadSpec { Patterns = [ReadEngineMatchingTests.Prompt()], Timeout = TimeSpan.FromSeconds(5) }, Ct);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(3), _time.Elapsed);
		Assert.Contains("late text", result.Text, StringComparison.Ordinal);
		Assert.NotNull(result.Matched);
	}

	/// <summary>
	/// Verifies that a pause of no length returns at once and does not touch the clock.
	/// </summary>
	[Fact]
	public async Task PauseAsync_OfNoLength_ReturnsAtOnce()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		ReadEngine engine = NewEngine(transport);

		// Act
		await engine.PauseAsync(TimeSpan.Zero, 1000, Ct);
		await engine.PauseAsync(TimeSpan.FromSeconds(-1), 1000, Ct);

		// Assert
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a device that floods during a pause is stopped at the limit.
	/// </summary>
	[Fact]
	public async Task PauseAsync_WhenTheDeviceFloods_StopsAtTheLimit()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		_ = transport.EmitAfter(TimeSpan.FromMilliseconds(100), new string('x', 5000));
		ReadEngine engine = NewEngine(transport);

		// Act
		// Assert
		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(async () => await engine.PauseAsync(TimeSpan.FromSeconds(2), 1000, Ct));
	}

	/// <summary>
	/// Verifies that a pause ends early when the channel closes, because nothing more can arrive.
	/// </summary>
	[Fact]
	public async Task PauseAsync_WhenTheChannelCloses_EndsEarly()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Close();
		ReadEngine engine = NewEngine(transport);

		// Act
		await engine.PauseAsync(TimeSpan.FromSeconds(5), 1000, Ct);

		// Assert
		Assert.True(_time.Elapsed < TimeSpan.FromSeconds(5));
	}

	/// <summary>
	/// Verifies that a pause observes cancellation.
	/// </summary>
	[Fact]
	public async Task PauseAsync_WhenCancelled_Throws()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		ReadEngine engine = NewEngine(transport);
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act
		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await engine.PauseAsync(TimeSpan.FromSeconds(2), 1000, cancellation.Token));
	}
}
