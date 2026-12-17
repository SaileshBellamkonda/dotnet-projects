// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Guards;
using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class SessionWriteGateTests
{
	#region What the gate is asked

	/// <summary>
	/// Verifies that the text a gate is asked about is the text the session writes without its terminator: the white space at the end of a command is gone, as the session removes it before it writes.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_AsksAboutTheCommandWithoutTheWhiteSpaceAtItsEnd()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		_ = await session.SendCommandAsync("show clock \t ", null, Ct);

		// Assert
		WriteGateRequest request = Assert.Single(gate.Requests);
		Assert.Equal(new GatedWrite { Kind = WriteKind.Command, Text = "show clock" }, Assert.Single(request.Writes));
		Assert.Contains(session.AsTypedLine("show clock"), transport.Writes);
	}

	/// <summary>
	/// Verifies that a command that the caller asks to be sent as it is, without normalization, is asked about verbatim.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithoutNormalization_AsksAboutTheCommandVerbatim()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];

		// Act
		_ = await session.SendCommandAsync("show clock \r\n", new CommandOptions { AppendEnter = false }, Ct);

		// Assert
		Assert.Equal(["show clock \r\n"], gate.Texts);
	}

	/// <summary>
	/// Verifies that the quiet-period variant of a command (<see cref="CommandOptions.ReadUntilQuiet"/>) is asked about like the other one.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithTiming_AsksAboutTheCommandAndIsRefusedBeforeItWrites()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("show clock", new CommandOptions { ReadUntilQuiet = true }, Ct));

		// Assert
		Assert.Equal(["show clock"], gate.Texts);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that raw text is asked about exactly as it was passed, line terminator and all, as the kind <see cref="WriteKind.Raw"/>.
	/// </summary>
	[Fact]
	public async Task WriteAsync_AsksAboutTheRawTextVerbatim()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;

		// Act
		await session.WriteAsync("show clock \n", Ct);

		// Assert
		Assert.Equal(new GatedWrite { Kind = WriteKind.Raw, Text = "show clock \n" }, Assert.Single(Assert.Single(gate.Requests).Writes));
		Assert.Equal("show clock \n", transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that the configuration-mode command the caller names is asked about as its own kind, and that the built-in command of the platform is not asked about at all.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_AsksOnlyAboutACommandOfTheCaller()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;

		// Act
		_ = await session.EnterConfigModeAsync(null, Ct);
		_ = await session.ExitConfigModeAsync(Ct);
		_ = await session.EnterConfigModeAsync("configure terminal ", Ct);

		// Assert
		Assert.Equal(new GatedWrite { Kind = WriteKind.ConfigModeCommand, Text = "configure terminal" }, Assert.Single(Assert.Single(gate.Requests).Writes));
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a refused configuration-mode command leaves the device where it was.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WhenTheCommandIsRefused_DoesNotEnterConfigurationMode()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(RecordingGate.Denying());
		await using DeviceSession scope = session;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.EnterConfigModeAsync("configure terminal", Ct));

		// Assert
		Assert.False(device.InConfig);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a commit is asked about with the comment as its text, and with an empty text when there is no comment.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_AsksAboutTheCommentAsTheTextOfTheCommit()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		(DeviceSession session, _, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.CommitAsync("ticket 42", Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.CommitAsync(new CommitRequest(), Ct));

		// Assert
		Assert.Equal(
			[new GatedWrite { Kind = WriteKind.Commit, Text = "ticket 42" }, new GatedWrite { Kind = WriteKind.Commit, Text = string.Empty }],
			gate.Requests.SelectMany(static request => request.Writes));
	}

	/// <summary>
	/// Verifies that a commit that a driver builds from the options of its platform is asked about like <see cref="DeviceSession.CommitAsync(CommitRequest, CancellationToken)"/>: the gate is asked first with the comment, and a
	/// refusal never runs the commit.
	/// </summary>
	[Fact]
	public async Task CommitWithAsync_UnderADenyingGate_NeverRunsTheCommit()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		bool ran = false;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.CommitWithAsync(
			(_, _) =>
			{
				ran = true;
				return ValueTask.FromResult("committed");
			},
			"ticket 42",
			null,
			Ct));

		// Assert
		Assert.False(ran);
		Assert.Equal(new GatedWrite { Kind = WriteKind.Commit, Text = "ticket 42" }, Assert.Single(Assert.Single(gate.Requests).Writes));
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that the commit a driver builds runs when the gate allows it, and that a commit with no comment is asked about with an empty text.
	/// </summary>
	[Fact]
	public async Task CommitWithAsync_UnderAnAllowingGate_RunsTheCommit()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, _, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;

		// Act
		string output = await session.CommitWithAsync(static (_, _) => ValueTask.FromResult("committed"), null, null, Ct);

		// Assert
		Assert.Equal("committed", output);
		Assert.Equal(new GatedWrite { Kind = WriteKind.Commit, Text = string.Empty }, Assert.Single(Assert.Single(gate.Requests).Writes));
	}

	/// <summary>
	/// Verifies that the save runs when the gate allows it.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_UnderAnAllowingGate_Saves()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(new RecordingGate());
		await using DeviceSession scope = session;

		// Act
		_ = await session.SaveConfigAsync(null, null, null, Ct);

		// Assert
		Assert.Equal(1, device.SaveCount);
	}

	#endregion
}
