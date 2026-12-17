// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class CommitConfirmedFailureTests
{
	#region Unchanged behavior

	/// <summary>
	/// Verifies that a failure before the commit is exactly what it was: the echo of a configuration line that never arrives is a plain read
	/// timeout even when a commit was requested, and nothing was committed.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task SendConfigAsync_WhenALineFailsBeforeTheCommit_IsAPlainReadTimeout(string deviceType)
	{
		// Arrange
		Device device = NewDevice(deviceType);
		device.Transport.On(device.Line + "\n", string.Empty);
		await using DeviceSession session = await OpenAsync(deviceType, device);

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync([device.Line], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.DoesNotContain("commit", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Empty(device.Commits());
	}

	/// <summary>
	/// Verifies that a failure to leave configuration mode without a commit stays an ordinary read failure: there is no commit to be unknown.
	/// </summary>
	/// <param name="deviceType">The device type that leaves configuration mode without a commit on a one-shot send.</param>
	[Theory]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	public async Task SendConfigAsync_WhenTheExitFailsWithoutACommit_StaysAnOrdinaryReadFailure(string deviceType)
	{
		// Arrange
		Device device = NewDevice(deviceType);
		FailWrite(device, (data, _) => data.TrimEnd('\r', '\n') == device.ExitCommand, Failure.Silent, afterCommit: false);
		await using DeviceSession session = await OpenAsync(deviceType, device);

		// Act
		Exception failure = await Assert.ThrowsAnyAsync<DeviceReadException>(() => session.SendConfigAsync([device.Line], new ConfigOptions(), Ct));

		// Assert
		Assert.IsNotType<DeviceCommitOutcomeUnknownException>(failure);
		Assert.Empty(device.Commits());
	}

	/// <summary>
	/// Verifies, on the platforms that apply lines only at a commit and have a save command, that a send of lines that asks to save and does not commit is refused and writes no line and no save.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type with a save command.</param>
	[Theory]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task SendConfigAsync_WithASaveAndNoCommitWhereThereIsASaveCommand_RefusesAndWritesNothing(string deviceType)
	{
		// Arrange
		Device device = NewDevice(deviceType);
		await using DeviceSession session = await OpenAsync(deviceType, device);
		int writesAfterOpen = device.Transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync([device.Line], new ConfigOptions { SaveAfter = true }, Ct));

		// Assert
		Assert.Equal(writesAfterOpen, device.Transport.Writes.Count);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a save that fails without a commit stays an ordinary read failure.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheSaveTimesOutWithoutACommit_StaysAPlainReadTimeout()
	{
		// Arrange
		Device device = NewDevice("vyos");
		FailWrite(device, (data, _) => data.StartsWith("save", StringComparison.Ordinal), Failure.Silent, afterCommit: false);
		await using DeviceSession session = await OpenAsync("vyos", device);

		// Act
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync([], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, Ct));

		// Assert
		Assert.Empty(device.Commits());
	}

	/// <summary>
	/// Verifies that cancelling in the step after the commit propagates as cancellation and is not turned into an unknown outcome.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task SendConfigAsync_WhenCancelledAfterTheCommit_PropagatesTheCancellation(string deviceType)
	{
		// Arrange
		ConfigOptions options = new() { CommitAfter = true };
		int lastWrite = await WriteCountOfASuccessfulSendAsync(deviceType, options);
		Device device = NewDevice(deviceType);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		FailWrite(device, (_, count) => count == lastWrite, Failure.Silent, onFire: cancellation.Cancel);
		await using DeviceSession session = await OpenAsync(deviceType, device);

		// Act
		Exception failure = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.SendConfigAsync([device.Line], options, cancellation.Token));

		// Assert
		Assert.IsNotType<DeviceCommitOutcomeUnknownException>(failure);
		Assert.Single(device.Commits());
	}

	/// <summary>
	/// Verifies that a commit that completes and is followed by clean steps is unchanged: the result reports the commit and the save, with
	/// nothing thrown.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type with a save command.</param>
	[Theory]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task SendConfigAsync_WhenEveryStepSucceeds_ReportsCommittedAndSaved(string deviceType)
	{
		// Arrange
		Device device = NewDevice(deviceType);
		await using DeviceSession session = await OpenAsync(deviceType, device);

		// Act
		ConfigResult result = await session.SendConfigAsync([device.Line], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.True(result.Saved);
		Assert.Single(device.Commits());
	}

	#endregion

	#region Closing a session that committed

	/// <summary>
	/// Verifies that closing an IOS-XR session that committed and stayed in configuration mode changes nothing on the device: the cleanup
	/// leaves configuration mode without the uncommitted-changes question (there is nothing uncommitted), so nothing is discarded and the
	/// commit stays in effect. A session that never committed does get its candidate discarded, which shows the assertion can fail.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_OnXrAfterACommittedSend_LeavesTheCommittedConfigurationAlone()
	{
		// Arrange
		XrScript committed = new();
		ScriptedDeviceTransport committedTransport = committed.Attach(_time);
		XrScript uncommitted = new();
		ScriptedDeviceTransport uncommittedTransport = uncommitted.Attach(_time);

		// Act
		await using (DeviceSession session = await TestSessions.OpenAsync("cisco_xr", committedTransport, _time))
		{
			_ = await session.SendConfigAsync(["description uplink"], new ConfigOptions { CommitAfter = true, ExitConfigMode = false }, Ct);
			Assert.True(committed.InConfig);
		}

		await using (DeviceSession session = await TestSessions.OpenAsync("cisco_xr", uncommittedTransport, _time))
		{
			_ = await session.SendConfigAsync(["description uplink"], new ConfigOptions(), Ct);
		}

		// Assert
		Assert.False(committed.InConfig);
		Assert.Equal(["description uplink"], committed.Running);
		Assert.Empty(committed.Candidate);
		Assert.Single(committed.Commits);
		Assert.DoesNotContain("no\n", committedTransport.Writes);
		Assert.Contains("no\n", uncommittedTransport.Writes);
		Assert.Empty(uncommitted.Running);
	}

	/// <summary>
	/// Verifies that a failed step after an IOS-XR commit does not let the session cleanup undo the commit: the failure leaves the shell in a state
	/// the session cannot vouch for, so the close writes nothing, in particular no answer that discards, and the committed configuration is still there.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_OnXrAfterAFailureFollowingTheCommit_DoesNotDiscardTheCommit()
	{
		// Arrange
		XrScript xr = new();
		ScriptedDeviceTransport transport = xr.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = transport.Responder;
		bool fired = false;
		transport.Responder = data =>
		{
			if (!fired && xr.Commits.Count > 0)
			{
				fired = true;
				return [];
			}

			return inner?.Invoke(data);
		};

		// Act
		await using (DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time))
		{
			await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.SendConfigAsync(["description uplink"], new ConfigOptions { CommitAfter = true }, Ct));
		}

		// Assert
		Assert.Equal(["description uplink"], xr.Running);
		Assert.Empty(xr.Candidate);
		Assert.Single(xr.Commits);
		Assert.DoesNotContain("no\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that closing a VyOS session that committed and stayed in configuration mode does not send <c>exit discard</c>: the working
	/// configuration equals the committed one, so the exit is accepted and nothing is dropped.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_OnVyosAfterACommittedSend_DoesNotDiscardAnything()
	{
		// Arrange
		VyosScript vyos = new();
		ScriptedDeviceTransport transport = vyos.Attach(_time);

		// Act
		await using (DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time))
		{
			_ = await session.SendConfigAsync(["set system time-zone UTC"], new ConfigOptions { CommitAfter = true, ExitConfigMode = false }, Ct);
			Assert.True(vyos.InConfig);
		}

		// Assert
		Assert.False(vyos.InConfig);
		Assert.Equal(["set system time-zone UTC"], vyos.Running);
		Assert.Single(vyos.Commits);
		Assert.DoesNotContain("exit discard\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that closing an SR Linux session that committed and stayed in configuration mode does not send <c>discard stay</c>: the <c>*</c> flag is gone after the
	/// commit, so nothing is discarded and the committed configuration stays. A session that never committed does get its candidate discarded.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_OnNokiaSrlAfterACommittedSend_DoesNotDiscardAnything()
	{
		// Arrange
		NokiaSrlScript committed = new();
		ScriptedDeviceTransport committedTransport = committed.Attach(_time);
		NokiaSrlScript uncommitted = new();
		ScriptedDeviceTransport uncommittedTransport = uncommitted.Attach(_time);

		// Act
		await using (DeviceSession session = await TestSessions.OpenAsync("nokia_srl", committedTransport, _time))
		{
			_ = await session.SendConfigAsync(["set / interface ethernet-1/1 admin-state disable"], new ConfigOptions { CommitAfter = true, ExitConfigMode = false }, Ct);
			Assert.True(committed.InConfig);
		}

		await using (DeviceSession session = await TestSessions.OpenAsync("nokia_srl", uncommittedTransport, _time))
		{
			_ = await session.SendConfigAsync(["set / interface ethernet-1/1 admin-state disable"], new ConfigOptions(), Ct);
		}

		// Assert
		Assert.False(committed.InConfig);
		Assert.Equal(["set / interface ethernet-1/1 admin-state disable"], committed.Running);
		Assert.Single(committed.Commits);
		Assert.DoesNotContain("discard stay\n", committedTransport.Writes);
		Assert.Contains("discard stay\n", uncommittedTransport.Writes);
		Assert.Empty(uncommitted.Running);
		Assert.Empty(uncommitted.Candidate);
	}

	#endregion

	#region Through the client

	/// <summary>
	/// Verifies what a caller of the client sees when the last step after the commit fails: the exception with the confirmed commit, the
	/// bounded <c>commit_unknown</c> outcome in the metrics, the commit on the device, and the session and slot released.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenAStepFailsAfterTheCommit_ThrowsCommitConfirmedAndRecordsCommitUnknown()
	{
		// Arrange
		XrScript xr = new();
		FakeDeviceSessionFactory factory = new(_ =>
		{
			ScriptedDeviceTransport transport = xr.Attach(_time);
			Func<string, IReadOnlyList<ScriptChunk>?>? inner = transport.Responder;
			bool fired = false;
			transport.Responder = data =>
			{
				if (!fired && xr.Commits.Count > 0)
				{
					fired = true;
					return [];
				}

				return inner?.Invoke(data);
			};
			return transport;
		});
		ClientRig rig = new(options => options.DeviceType = "cisco_xr", sessions: factory, time: _time);
		_disposables.Add(rig);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => rig.Client.SendConfigAsync(new DeviceTarget(ClientRig.HOST), ["description uplink"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.True(failure.CommitConfirmed);
		Assert.Contains(CONFIRMED_PHRASE, failure.Message, StringComparison.Ordinal);
		ObservedMeasurement measurement = Assert.Single(rig.Observation.Of("nettiller.command.failures"));
		Assert.Equal("commit_unknown", measurement.Tags["outcome"]);
		Assert.Single(xr.Commits);
		Assert.True(factory.Transports[0].Disposed);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	#endregion
}
