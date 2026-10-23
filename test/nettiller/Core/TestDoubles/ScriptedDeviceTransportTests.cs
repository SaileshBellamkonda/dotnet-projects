// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the test doubles themselves, so transcript tests can rely on their behaviour.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedDeviceTransportTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region ManualTimeProvider

	/// <summary>
	/// Verifies that timestamps, elapsed time, and UTC time move together.
	/// </summary>
	[Fact]
	public void ManualTimeProvider_Advance_MovesTimestampsAndUtcTimeTogether()
	{
		// Arrange
		long start = _time.GetTimestamp();
		DateTimeOffset utcStart = _time.GetUtcNow();

		// Act
		_time.Advance(TimeSpan.FromSeconds(90));

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(90), _time.GetElapsedTime(start));
		Assert.Equal(TimeSpan.FromSeconds(90), _time.GetUtcNow() - utcStart);
		Assert.Equal(TimeSpan.FromSeconds(90), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that timers fire in due order while the clock advances, and periodic timers repeat.
	/// </summary>
	[Fact]
	public void ManualTimeProvider_Timers_FireInDueOrderAndRepeat()
	{
		// Arrange
		List<string> fired = [];
		using ITimer late = _time.CreateTimer(_ => fired.Add("late"), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
		using ITimer early = _time.CreateTimer(_ => fired.Add("early"), null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
		using ITimer periodic = _time.CreateTimer(_ => fired.Add("tick"), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));

		// Act
		_time.Advance(TimeSpan.FromSeconds(6));

		// Assert
		Assert.Equal(["early", "tick", "tick", "late", "tick"], fired);
	}

	#endregion

	#region ScriptedDeviceTransport

	/// <summary>
	/// Verifies that unscripted writes are echoed with <c>\r\n</c> followed by the prompt.
	/// </summary>
	[Fact]
	public async Task WriteAsync_WithoutARule_EchoesTheWriteAndPrintsThePrompt()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time, "sw#");

		// Act
		await transport.WriteAsync("show clock\n", Ct);
		string output = transport.ReadAvailable();

		// Assert
		Assert.Equal("show clock\r\nsw#", output);
		Assert.Equal(["show clock\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that the command DSL echoes the command, prints the lines, then the current prompt, for either line ending.
	/// </summary>
	[Theory]
	[InlineData("show version\n")]
	[InlineData("show version\r\n")]
	public async Task Command_RespondsWithEchoOutputAndPrompt(string write)
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time, "sw#");
		transport.Command("show version", "line1", "line2");

		// Act
		await transport.WriteAsync(write, Ct);

		// Assert
		Assert.Equal("show version\r\nline1\r\nline2\r\nsw#", transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies that rules are consulted before the responder, and regex rules see the match.
	/// </summary>
	[Fact]
	public async Task WriteAsync_RulesTakePrecedenceOverTheResponder()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time, "sw#");
		transport.Responder = _ => [new ScriptChunk("from responder")];
		transport.On("exact\n", "from exact rule");
		transport.OnRegex(@"^set (\w+)\n$", match => [new ScriptChunk("set:" + match.Groups[1].Value)]);

		// Act
		await transport.WriteAsync("exact\n", Ct);
		string exact = transport.ReadAvailable();
		await transport.WriteAsync("set mode\n", Ct);
		string regex = transport.ReadAvailable();
		await transport.WriteAsync("other\n", Ct);
		string responder = transport.ReadAvailable();

		// Assert
		Assert.Equal("from exact rule", exact);
		Assert.Equal("set:mode", regex);
		Assert.Equal("from responder", responder);
	}

	/// <summary>
	/// Verifies that delayed output only becomes readable after fake time passes.
	/// </summary>
	[Fact]
	public async Task EmitAfter_BecomesReadableOnlyAfterTheDelay()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.EmitAfter(TimeSpan.FromSeconds(3), "late");

		// Act
		string before = transport.ReadAvailable();
		bool arrived = await transport.WaitForDataAsync(TimeSpan.FromSeconds(10), Ct);
		string after = transport.ReadAvailable();

		// Assert
		Assert.Equal(string.Empty, before);
		Assert.True(arrived);
		Assert.Equal("late", after);
		Assert.Equal(TimeSpan.FromSeconds(3), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that waiting with nothing scheduled consumes the whole timeout and reports no data.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WithNothingScheduled_AdvancesByTheTimeout()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);

		// Act
		bool arrived = await transport.WaitForDataAsync(TimeSpan.FromSeconds(4), Ct);

		// Assert
		Assert.False(arrived);
		Assert.Equal(TimeSpan.FromSeconds(4), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that waiting returns immediately, without advancing time, when data is already readable.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WithReadableData_ReturnsImmediately()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("ready");

		// Act
		bool arrived = await transport.WaitForDataAsync(TimeSpan.FromSeconds(4), Ct);

		// Assert
		Assert.True(arrived);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	/// <summary>
	/// Verifies close semantics: scheduled data stays readable, the channel is dead, writes fail.
	/// </summary>
	[Fact]
	public async Task Close_KeepsPendingDataReadableAndRejectsWrites()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		transport.Emit("goodbye");

		// Act
		transport.Close();
		string data = transport.ReadAvailable();
		bool arrived = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.Equal("goodbye", data);
		Assert.False(transport.IsAlive);
		Assert.False(arrived);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
		await Assert.ThrowsAsync<IOException>(() => transport.WriteAsync("x", Ct).AsTask());
	}

	/// <summary>
	/// Verifies the fuse: a wait loop that never ends trips after six fake hours instead of hanging.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WhenLoopedForSixHours_TripsTheFuse()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);

		// Act
		Exception? failure = null;
		try
		{
			while (true)
			{
				await transport.WaitForDataAsync(TimeSpan.FromMinutes(30), Ct);
			}
		}
		catch (InvalidOperationException ex)
		{
			failure = ex;
		}

		// Assert
		Assert.NotNull(failure);
		Assert.True(_time.Elapsed > TimeSpan.FromHours(6));
	}

	/// <summary>
	/// Verifies that writes after disposal are rejected and the disposed flag is set.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_MarksTheTransportDisposedAndRejectsWrites()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);

		// Act
		await transport.DisposeAsync();

		// Assert
		Assert.True(transport.Disposed);
		Assert.False(transport.IsAlive);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.WriteAsync("x", Ct).AsTask());
	}

	#endregion

	#region Device simulators

	/// <summary>
	/// Verifies that the IOS simulator shortens the host name in configuration prompts.
	/// </summary>
	[Fact]
	public async Task CiscoIosScript_InConfigMode_AbbreviatesLongHostNames()
	{
		// Arrange
		CiscoIosScript device = new("core-distribution-sw-01", startPrivileged: true);
		await using ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await transport.WriteAsync("configure terminal\n", Ct);
		await transport.WriteAsync("interface Gi0/1\n", Ct);

		// Assert
		Assert.Equal("core-distribution-sw(config-if)#", device.Prompt);
	}

	#endregion

	#region Shared state

	/// <summary>
	/// Verifies that the transport keeps no state that can be written for the whole process, which tests that run in parallel would share.
	/// </summary>
	[Fact]
	public void ScriptedDeviceTransport_HoldsNoStaticStateThatCanBeWritten()
	{
		// Arrange
		const BindingFlags STATIC_MEMBERS = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
		Type type = typeof(ScriptedDeviceTransport);

		// Act
		string[] writable =
		[
			.. type.GetFields(STATIC_MEMBERS).Where(static field => !field.IsInitOnly && !field.IsLiteral).Select(static field => field.Name),
			.. type.GetProperties(STATIC_MEMBERS).Where(static property => property.SetMethod is not null).Select(static property => property.Name),
			.. type.GetEvents(STATIC_MEMBERS).Select(static declared => declared.Name),
		];

		// Assert
		Assert.Empty(writable);
	}

	#endregion
}
