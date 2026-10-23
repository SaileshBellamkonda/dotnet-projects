// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the buffered-output limit of <see cref="DeviceSession"/>: a device that never ends its output must fail the read instead of exhausting memory.
/// </summary>
/// <remarks>
/// The tests that drive the raw primitives use the <c>generic</c> driver over a transport that swallows the Enter key, so each starts with a silent channel.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DeviceSessionOutputLimitTests
{
	private const string SECRET_MARKER = "topsecret-marker";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private DeviceConnectionOptions Options(string deviceType, int limit) => new()
	{
		Host = "device.example.com",
		DriverRegistry = AllDrivers.Registry,
		Port = 22,
		DeviceType = deviceType,
		Transport = TransportDescriptor.ForSshLike(),
		Username = "netops",
		Password = TestSessions.PASSWORD,
		PrivilegedModeSecret = TestSessions.SECRET,
		TimeProvider = _time,
		MaxBufferedOutputLength = limit,
	};

	private ScriptedDeviceTransport CreateSilentTransport()
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		transport.On("\n", string.Empty);
		return transport;
	}

	private async Task<DeviceSession> OpenGenericAsync(ScriptedDeviceTransport transport, int limit) =>
		await TestSessions.OpenAsync(transport, Options("generic", limit));

	private async Task<(DeviceSession Session, CiscoIosScript Device)> OpenIosAsync(int limit)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, Options("cisco_ios", limit));
		return (session, device);
	}

	private static string Flood(int length) => SECRET_MARKER + new string('x', length);

	private static void AssertFailureNamesTheLimitOnly(DeviceOutputLimitExceededException exception, int limit)
	{
		Assert.Equal(limit, exception.Limit);
		Assert.IsAssignableFrom<DeviceReadException>(exception);
		Assert.Contains(limit.ToString(CultureInfo.InvariantCulture), exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET_MARKER, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("xxxxx", exception.Message, StringComparison.Ordinal);
	}

	#region Pattern reads

	/// <summary>
	/// Verifies that a pattern read that collects more than the limit before the pattern shows up fails with a read exception that names the limit and
	/// quotes none of the output (not a timeout: the device is still sending).
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WhenTheOutputExceedsTheLimitBeforeThePattern_ThrowsWithoutTheOutput()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenGenericAsync(transport, 100);
		transport.Emit(Flood(500));

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.ReadUntilPatternAsync("never-arrives", TimeSpan.FromSeconds(5), cancellationToken: Ct));

		// Assert
		AssertFailureNamesTheLimitOnly(exception, 100);
	}

	/// <summary>
	/// Verifies that the limit accumulates over several reads, not only within one.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WhenTheOutputTricklesPastTheLimit_Throws()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenGenericAsync(transport, 100);
		for (int chunk = 1; chunk <= 20; chunk++)
		{
			transport.EmitAfter(TimeSpan.FromMilliseconds(20 * chunk), "0123456789");
		}

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.ReadUntilPatternAsync("never-arrives", TimeSpan.FromSeconds(5), cancellationToken: Ct));

		// Assert
		AssertFailureNamesTheLimitOnly(exception, 100);
	}

	/// <summary>
	/// Verifies that output within the limit is unaffected.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithOutputWithinTheLimit_Succeeds()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenGenericAsync(transport, 100);
		transport.Emit(new string('y', 60) + "router#");

		// Act
		string output = await session.ReadUntilPatternAsync("router#", TimeSpan.FromSeconds(5), cancellationToken: Ct);

		// Assert
		Assert.Equal(67, output.Length);
	}

	/// <summary>
	/// Verifies that the limit is a hard ceiling: it applies even when the pattern arrives in the same chunk as the excess.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WhenThePatternArrivesInTheSameChunkAsTheExcess_StillThrows()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenGenericAsync(transport, 100);
		transport.Emit(new string('y', 150) + "router#");

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.ReadUntilPatternAsync("router#", TimeSpan.FromSeconds(5), cancellationToken: Ct));

		// Assert
		Assert.Contains("100", exception.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Timing reads, pauses and clearing

	/// <summary>
	/// Verifies that a quiet-period read of a device that keeps talking fails at the limit.
	/// </summary>
	[Fact]
	public async Task ReadChannelTimingAsync_WhenTheOutputExceedsTheLimit_ThrowsWithoutTheOutput()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenGenericAsync(transport, 100);
		transport.EmitAfter(TimeSpan.FromMilliseconds(50), Flood(500));

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.ReadChannelTimingAsync(cancellationToken: Ct));

		// Assert
		AssertFailureNamesTheLimitOnly(exception, 100);
	}

	/// <summary>
	/// Verifies that data arriving while the session only waits (a pause keeps it for the next read) is bounded too.
	/// </summary>
	[Fact]
	public async Task PauseAsync_WhenTheDeviceFloodsDuringThePause_Throws()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenGenericAsync(transport, 100);
		transport.EmitAfter(TimeSpan.FromMilliseconds(100), Flood(500));

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.PauseAsync(TimeSpan.FromSeconds(1), Ct));

		// Assert
		AssertFailureNamesTheLimitOnly(exception, 100);
	}

	/// <summary>
	/// Verifies that discarding a flood is bounded too.
	/// </summary>
	[Fact]
	public async Task ClearBufferAsync_WhenTheDeviceFloods_Throws()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenGenericAsync(transport, 100);
		transport.Emit(Flood(500));

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.ClearBufferAsync(cancellationToken: Ct));

		// Assert
		AssertFailureNamesTheLimitOnly(exception, 100);
	}

	#endregion

	#region Escape sequences and carriage returns

	/// <summary>
	/// Verifies that a line end which two reads share reads as one newline in the two texts together.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenALineEndIsSplitBetweenTwoReads_YieldsOneNewline()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenGenericAsync(transport, 100);
		transport.Emit("a\r");

		// Act
		string first = await session.ReadAsync(Ct);
		transport.Emit("\nb");
		string second = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal("a\nb", first + second);
	}

	/// <summary>
	/// Verifies that a device whose chunks all end in a carriage return still reaches the limit.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WhenChunksKeepEndingInACarriageReturn_StopsAtTheLimit()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenGenericAsync(transport, 100);
		for (int chunk = 1; chunk <= 20; chunk++)
		{
			transport.EmitAfter(TimeSpan.FromMilliseconds(20 * chunk), "012345678\r");
		}

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.ReadUntilPatternAsync("never-arrives", TimeSpan.FromSeconds(5), cancellationToken: Ct));

		// Assert
		AssertFailureNamesTheLimitOnly(exception, 100);
	}

	/// <summary>
	/// Verifies that an insert-line sequence with a huge count fails a read with the output limit.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WhenAnInsertLineSequenceExpandsBeyondTheLimit_Throws()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenGenericAsync(transport, 100);
		session.StripEscapeSequences = true;
		transport.Emit("\u001b[999999999L");

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.ReadAsync(Ct));

		// Assert
		AssertFailureNamesTheLimitOnly(exception, 100);
	}

	#endregion
}
