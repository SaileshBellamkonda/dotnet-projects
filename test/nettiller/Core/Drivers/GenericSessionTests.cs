// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of a session opened with the generic driver: a device whose platform is not known and that has only a prompt.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GenericSessionTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a generic session sends only the first Enter when it opens, finds no base prompt, and writes nothing when it closes.
	/// </summary>
	[Fact]
	public async Task GenericSession_SendsOnlyTheFirstEnter_AndWritesNothingAtTheClose()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, "console> ");
		_ = transport.Emit("Welcome to the console\r\nconsole> ");

		// Act
		DeviceSession session = await TestSessions.OpenAsync("generic", transport, time);
		string basePrompt = session.BasePrompt;
		int afterOpen = transport.Writes.Count;
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n"], transport.Writes.Take(afterOpen));
		Assert.Equal(string.Empty, basePrompt);
		Assert.Equal(afterOpen, transport.Writes.Count);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the generic driver refuses a configuration request because its platform has no configuration mode, and that nothing is written.
	/// </summary>
	[Fact]
	public async Task GenericSession_WithAnEnableRequest_DoesNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, "console> ");
		_ = transport.Emit("console> ");
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, time);
		int before = transport.Writes.Count;

		// Act
		string output = await session.EnableAsync(Token);

		// Assert
		Assert.Equal(string.Empty, output);
		Assert.Equal(before, transport.Writes.Count);
	}
}
