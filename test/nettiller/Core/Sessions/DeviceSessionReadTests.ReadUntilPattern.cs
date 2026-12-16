// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class DeviceSessionReadTests
{
	#region ReadUntilPatternAsync

	/// <summary>
	/// Verifies that the text up to and including the first match is returned and the remainder is retained for the next read.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_ReturnsThroughMatchAndRetainsRemainder()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("abc#def#ghi");

		// Act
		string first = await session.ReadUntilPatternAsync("#", null, RegexOptions.None, Ct);
		string second = await session.ReadUntilPatternAsync("#", null, RegexOptions.None, Ct);
		string rest = await session.ReadAsync(Ct);

		// Assert
		Assert.Equal("abc#", first);
		Assert.Equal("def#", second);
		Assert.Equal("ghi", rest);
	}

	/// <summary>
	/// Verifies that a pattern that spans two channel chunks is found once both have arrived.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithPatternSpanningChunks_ReturnsWhenComplete()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("Passw");
		transport.EmitAfter(TimeSpan.FromMilliseconds(40), "ord: ");

		// Act
		string data = await session.ReadUntilPatternAsync("Password: ", null, RegexOptions.None, Ct);

		// Assert
		Assert.Equal("Password: ", data);
	}

	/// <summary>
	/// Verifies that patterns with capture groups work (a split-on-pattern approach fails for them).
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithCaptureGroups_ReturnsThroughFirstMatch()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("one two three");

		// Act
		string data = await session.ReadUntilPatternAsync("(one) (two)", null, RegexOptions.None, Ct);

		// Assert
		Assert.Equal("one two", data);
	}

	/// <summary>
	/// Verifies that regular expression options such as multiline apply.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithMultilineOption_AnchorsAtLineEnds()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("first line\r\nsecond#\r\nthird");

		// Act
		string data = await session.ReadUntilPatternAsync(@"#$", null, RegexOptions.Multiline, Ct);

		// Assert
		Assert.Equal("first line\nsecond#", data);
	}

	/// <summary>
	/// Verifies that a timeout carries the partial output (and not the pattern) and the fake clock advanced by the timeout.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WhenPatternNeverArrives_ThrowsTimeoutWithPartialOutput()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("partial output");
		TimeSpan before = _time.Elapsed;

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.ReadUntilPatternAsync("NEVER", TimeSpan.FromSeconds(3), RegexOptions.None, Ct));

		// Assert
		Assert.Equal("partial output", exception.PartialOutput);

		// The pattern is not quoted (it can be derived from a command or a host name); the message says how long the wait was, in whole seconds.
		Assert.DoesNotContain("NEVER", exception.Message, StringComparison.Ordinal);
		Assert.Matches(@"(?<!\d)3(?!\d)", exception.Message);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3.1));
	}

	/// <summary>
	/// Verifies that very large partial output is truncated to its tail.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithHugePartialOutput_KeepsOnlyTheTail()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit(new string('x', 20_000) + "TAIL");

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.ReadUntilPatternAsync("NEVER", TimeSpan.FromSeconds(1), RegexOptions.None, Ct));

		// Assert
		Assert.NotNull(exception.PartialOutput);
		Assert.Equal(8192, exception.PartialOutput.Length);
		Assert.EndsWith("TAIL", exception.PartialOutput, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the connection-wide read timeout override replaces the requested timeout.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithReadTimeoutOverride_UsesTheOverride()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		DeviceConnectionOptions options = TestSessions.Options("generic", _time, readTimeoutOverride: TimeSpan.FromMilliseconds(500));
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);
		TimeSpan before = _time.Elapsed;

		// Act
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.ReadUntilPatternAsync("NEVER", TimeSpan.FromSeconds(30), RegexOptions.None, Ct));

		// Assert
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1));
	}

	/// <summary>
	/// Verifies that a zero timeout waits indefinitely (until data arrives).
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WithZeroTimeout_WaitsUntilThePatternArrives()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.EmitAfter(TimeSpan.FromMinutes(30), "finally#");

		// Act
		string data = await session.ReadUntilPatternAsync("#", TimeSpan.Zero, RegexOptions.None, Ct);

		// Assert
		Assert.Equal("finally#", data);
	}

	/// <summary>
	/// Verifies that a pattern read on a channel that closes fails instead of spinning.
	/// </summary>
	[Fact]
	public async Task ReadUntilPatternAsync_WhenChannelCloses_ThrowsDeviceReadException()
	{
		// Arrange
		ScriptedDeviceTransport transport = CreateSilentTransport();
		await using DeviceSession session = await OpenAsync(transport);
		transport.Emit("bye");
		transport.Close();

		// Act
		Task<string> read = session.ReadUntilPatternAsync("NEVER", null, RegexOptions.None, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceReadException>(() => read);
	}

	#endregion
}
