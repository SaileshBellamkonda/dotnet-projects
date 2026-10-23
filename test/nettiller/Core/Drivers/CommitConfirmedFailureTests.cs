// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Transcript tests of the failures that follow a confirmed commit: once the commit completed, a later step of the same send (leaving
/// configuration mode, saving) that fails is <see cref="DeviceCommitOutcomeUnknownException"/> with
/// <see cref="DeviceCommitOutcomeUnknownException.CommitConfirmed"/>, never an ordinary read or mode failure that a caller would retry or roll back.
/// </summary>
/// <remarks>
/// <para>
/// Each scripted device runs a successful send once to learn how many writes it takes, and the failure is then injected into one write of an
/// identical second run, so the injection point is the same step on every driver without hard-coding its dialog. Failures before the commit,
/// without a commit, and cancellation are checked to be unchanged. Time is fake.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommitConfirmedFailureTests : IDisposable
{
	private const string CONFIRMED_PHRASE = "commit completed but a later step failed";

	private readonly ManualTimeProvider _time = new();

	private readonly TestMeterFactory _meters = new();

	private readonly List<IDisposable> _disposables = [];

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>How the injected write fails.</summary>
	private enum Failure
	{
		/// <summary>The device echoes nothing and prints nothing, so the read times out.</summary>
		Silent,

		/// <summary>The device closes the channel while handling the write.</summary>
		Closed,
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}

		_meters.Dispose();
	}

	/// <summary>A scripted device with the facts the tests need.</summary>
	private sealed record Device(ScriptedDeviceTransport Transport, Func<IReadOnlyList<string>> Commits, Func<string> Prompt, string Line, string ExitCommand);

	/// <summary>Passes everything to the scripted device, but fails writes like the SSH transport does once the connection is gone.</summary>
	private sealed class LosingTransport(ScriptedDeviceTransport inner, Func<bool> connectionLost) : IDeviceTransport
	{
		public bool IsAlive => inner.IsAlive;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) =>
			connectionLost() ? throw new DeviceConnectionException("The device closed the connection.") : inner.WriteAsync(data, cancellationToken);

		public string ReadAvailable() => inner.ReadAvailable();

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => inner.WaitForDataAsync(timeout, cancellationToken);

		public ValueTask DisposeAsync() => inner.DisposeAsync();
	}

	private Device NewDevice(string deviceType)
	{
		switch (deviceType)
		{
			case "cisco_xr":
				XrScript xr = new();
				return new Device(xr.Attach(_time), () => xr.Commits, () => xr.Prompt, "description uplink", "end");
			case "juniper_junos":
				JunosScript junos = new();
				return new Device(junos.Attach(_time), () => junos.Commits, () => junos.Prompt, "set system ntp server 10.0.0.1", "exit configuration-mode");
			case "paloalto_panos":
				PanosScript panos = new();
				return new Device(panos.Attach(_time), () => panos.Commits, () => panos.Prompt, "set deviceconfig system hostname fw1", "exit");
			case "vyos":
				VyosScript vyos = new();
				return new Device(vyos.Attach(_time), () => vyos.Commits, () => vyos.Prompt, "set system time-zone UTC", "exit");
			case "huawei_vrpv8":
				HuaweiScript huawei = new(vrpv8: true);
				return new Device(huawei.Attach(_time), () => huawei.Commits, () => huawei.Prompt, "description uplink", "return");
			case "nokia_srl":
				NokiaSrlScript srl = new();
				return new Device(srl.Attach(_time), () => srl.Commits, () => srl.Prompt, "set / interface ethernet-1/1 admin-state disable", "enter running");
			default:
				throw new ArgumentOutOfRangeException(nameof(deviceType), deviceType, "Not a commit-capable device type.");
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session takes ownership of the transport and disposes it.")]
	private Task<DeviceSession> OpenAsync(string deviceType, Device device, Func<bool>? connectionLost = null) =>
		DeviceSession.CreateAsync(new LosingTransport(device.Transport, connectionLost ?? (() => false)), TestSessions.Options(deviceType, _time), Ct);

	/// <summary>Sends once without a failure and returns how many writes the whole session (login preparation included) made.</summary>
	private async Task<int> WriteCountOfASuccessfulSendAsync(string deviceType, ConfigOptions options)
	{
		Device device = NewDevice(deviceType);
		await using DeviceSession session = await OpenAsync(deviceType, device);
		_ = await session.SendConfigAsync([device.Line], options, Ct);
		return device.Transport.Writes.Count;
	}

	/// <summary>Fails one write, once. The device script handles every other write.</summary>
	private static void FailWrite(Device device, Func<string, int, bool> select, Failure failure, bool afterCommit = true, Action? onFire = null)
	{
		ScriptedDeviceTransport transport = device.Transport;
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = transport.Responder;
		bool fired = false;
		transport.Responder = data =>
		{
			if (!fired && (!afterCommit || device.Commits().Count > 0) && select(data, transport.Writes.Count))
			{
				fired = true;
				onFire?.Invoke();
				if (failure == Failure.Closed)
				{
					transport.Close();
				}

				return [];
			}

			return inner?.Invoke(data);
		};
	}

	private static void AssertConfirmed(DeviceCommitOutcomeUnknownException failure, Device device, string line)
	{
		Assert.True(failure.CommitConfirmed);
		Assert.Contains(CONFIRMED_PHRASE, failure.Message, StringComparison.Ordinal);
		Assert.Contains("do not retry", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain(line, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(device.Prompt(), failure.Message, StringComparison.Ordinal);
		Assert.NotNull(failure.InnerException);
		Assert.Single(device.Commits());
		Assert.False(typeof(DeviceReadException).IsAssignableFrom(failure.GetType()));
	}

	#region The exit after the commit

	/// <summary>
	/// Verifies that a device that stops answering in the last step after the commit is a confirmed commit whose later step failed, on every commit-capable
	/// driver. The last step of VyOS is the check of the mode after leaving it, a prompt search, so the failed prompt search is the inner exception; the last
	/// step of SR Linux is the reply to the command that leaves the candidate (its prompt is the mode), so the read timeout is.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task SendConfigAsync_WhenTheLastStepAfterTheCommitTimesOut_ThrowsCommitConfirmed(string deviceType)
	{
		// Arrange
		ConfigOptions options = new() { CommitAfter = true };
		int lastWrite = await WriteCountOfASuccessfulSendAsync(deviceType, options);
		Device device = NewDevice(deviceType);
		FailWrite(device, (_, count) => count == lastWrite, Failure.Silent);
		await using DeviceSession session = await OpenAsync(deviceType, device);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.SendConfigAsync([device.Line], options, Ct));

		// Assert
		AssertConfirmed(failure, device, device.Line);
		Assert.IsType(deviceType == "nokia_srl" ? typeof(DeviceReadTimeoutException) : typeof(DevicePromptNotFoundException), failure.InnerException);
		Assert.Contains("leaving configuration mode", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, failure.FailureKind);
	}

	/// <summary>
	/// Verifies that a channel that the device closes in the last step after the commit is a confirmed commit too, with the read failure that
	/// says the channel was closed as the inner exception.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task SendConfigAsync_WhenTheChannelClosesInTheLastStepAfterTheCommit_ThrowsCommitConfirmed(string deviceType)
	{
		// Arrange
		ConfigOptions options = new() { CommitAfter = true };
		int lastWrite = await WriteCountOfASuccessfulSendAsync(deviceType, options);
		Device device = NewDevice(deviceType);
		FailWrite(device, (_, count) => count == lastWrite, Failure.Closed);
		await using DeviceSession session = await OpenAsync(deviceType, device);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.SendConfigAsync([device.Line], options, Ct));

		// Assert
		AssertConfirmed(failure, device, device.Line);
		DeviceReadException inner = Assert.IsType<DeviceReadException>(failure.InnerException);
		Assert.Contains("closed", inner.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies where the boundary is: the first write after the commit is a step of the send on IOS-XR, Junos, and VyOS (the commit completed,
	/// so the failure is confirmed), but part of the commit dialog on PAN-OS and VRPv8, which leave configuration mode inside the commit (the
	/// result is not known yet, so it is not confirmed).
	/// </summary>
	/// <param name="deviceType">The commit-capable device type.</param>
	/// <param name="expectedConfirmed">Whether the commit counts as confirmed when the first write after it goes unanswered.</param>
	[Theory]
	[InlineData("cisco_xr", true)]
	[InlineData("juniper_junos", true)]
	[InlineData("vyos", true)]
	[InlineData("paloalto_panos", false)]
	[InlineData("huawei_vrpv8", false)]
	[InlineData("nokia_srl", true)]
	public async Task SendConfigAsync_WhenTheFirstWriteAfterTheCommitGoesUnanswered_SeparatesTheCommitDialogFromTheLaterSteps(string deviceType, bool expectedConfirmed)
	{
		// Arrange
		Device device = NewDevice(deviceType);
		FailWrite(device, (_, _) => true, Failure.Silent);
		await using DeviceSession session = await OpenAsync(deviceType, device);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.SendConfigAsync([device.Line], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(expectedConfirmed, failure.CommitConfirmed);
		Assert.IsType<DevicePromptNotFoundException>(failure.InnerException);
		Assert.Single(device.Commits());
		Assert.Equal(expectedConfirmed, failure.Message.Contains(CONFIRMED_PHRASE, StringComparison.Ordinal));
		Assert.DoesNotContain(device.Line, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a connection that is gone after the commit fails the next write with the connection exception of the SSH transport, and
	/// that this is never an ordinary connection failure (which would read as retriable): a confirmed commit for the steps of the send, an
	/// unknown one where the write is part of the commit dialog (PAN-OS and VRPv8 leave configuration mode inside the commit).
	/// </summary>
	/// <param name="deviceType">The commit-capable device type.</param>
	/// <param name="expectedConfirmed">Whether the commit counts as confirmed.</param>
	[Theory]
	[InlineData("cisco_xr", true)]
	[InlineData("juniper_junos", true)]
	[InlineData("vyos", true)]
	[InlineData("paloalto_panos", false)]
	[InlineData("huawei_vrpv8", false)]
	[InlineData("nokia_srl", true)]
	public async Task SendConfigAsync_WhenTheConnectionIsLostAfterTheCommit_IsNeverAnOrdinaryConnectionFailure(string deviceType, bool expectedConfirmed)
	{
		// Arrange
		Device device = NewDevice(deviceType);
		await using DeviceSession session = await OpenAsync(deviceType, device, () => device.Commits().Count > 0);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.SendConfigAsync([device.Line], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(expectedConfirmed, failure.CommitConfirmed);
		Assert.IsType<DeviceConnectionException>(failure.InnerException);
		Assert.Single(device.Commits());
		Assert.DoesNotContain(device.Line, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an exit that the device ignores, so that the session is still in configuration mode afterwards, is a confirmed commit whose
	/// later step failed and not a mode failure (a rejected configuration to a caller that maps mode failures).
	/// </summary>
	/// <param name="deviceType">The device type whose session stays in configuration mode after the commit.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("vyos")]
	[InlineData("nokia_srl")]
	public async Task SendConfigAsync_WhenTheExitIsIgnoredAfterTheCommit_ThrowsCommitConfirmedInsteadOfAModeFailure(string deviceType)
	{
		// Arrange
		Device device = NewDevice(deviceType);
		ScriptedDeviceTransport transport = device.Transport;
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = transport.Responder;
		transport.Responder = data =>
			device.Commits().Count > 0 && data.TrimEnd('\r', '\n') == device.ExitCommand
				? [new ScriptChunk(data.TrimEnd('\r', '\n') + "\r\n" + device.Prompt())]
				: inner?.Invoke(data);
		await using DeviceSession session = await OpenAsync(deviceType, device);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.SendConfigAsync([device.Line], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		AssertConfirmed(failure, device, device.Line);
		Assert.IsType<DeviceModeException>(failure.InnerException);
	}

	/// <summary>
	/// Verifies the same for Junos, whose commit (<c>and-quit</c>) already left configuration mode: when the mode check afterwards claims
	/// that the session is still in configuration mode and the device ignores the exit, the exit does not leave the mode, which is a
	/// confirmed commit whose later step failed too, not a mode failure that a caller would map to a rejected configuration.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenJunosStillReportsConfigurationModeAndIgnoresTheExit_ThrowsCommitConfirmed()
	{
		// Arrange
		const string CONFIG_PROMPT = "[edit]\r\nnetops@junos1# ";
		Device device = NewDevice("juniper_junos");
		ScriptedDeviceTransport transport = device.Transport;
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = transport.Responder;
		transport.Responder = data => device.Commits().Count > 0 && data.TrimEnd('\r', '\n') is "" or "exit configuration-mode"
			? [new ScriptChunk(data.TrimEnd('\r', '\n') + "\r\n" + CONFIG_PROMPT)]
			: inner?.Invoke(data);
		await using DeviceSession session = await OpenAsync("juniper_junos", device);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.SendConfigAsync([device.Line], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		AssertConfirmed(failure, device, device.Line);
		Assert.IsType<DeviceModeException>(failure.InnerException);
	}

	/// <summary>
	/// Verifies that text the device printed in the last step, which is a search for the prompt, is neither in the message nor in the data of the exception: the search reports a missing prompt with a fixed
	/// message and no text of the device (the partial output of a read that ran out of time is covered for the step before it).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheLastReadTimesOutWithPartialOutput_CarriesItAsDataOnly()
	{
		// Arrange
		const string PARTIAL = "banner-text-without-a-prompt";
		ConfigOptions options = new() { CommitAfter = true };
		int lastWrite = await WriteCountOfASuccessfulSendAsync("cisco_xr", options);
		Device device = NewDevice("cisco_xr");
		ScriptedDeviceTransport transport = device.Transport;
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = transport.Responder;
		transport.Responder = data => transport.Writes.Count == lastWrite ? [new ScriptChunk(PARTIAL)] : inner?.Invoke(data);
		await using DeviceSession session = await OpenAsync("cisco_xr", device);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.SendConfigAsync([device.Line], options, Ct));

		// Assert
		Assert.True(failure.CommitConfirmed);
		Assert.IsType<DevicePromptNotFoundException>(failure.InnerException);
		Assert.Null(failure.PartialOutput);
		Assert.DoesNotContain(PARTIAL, failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a commit-only send (no lines, as the standalone commit activity makes it) gets the same treatment when leaving configuration
	/// mode fails afterwards.
	/// </summary>
	/// <param name="deviceType">The device type whose candidate configuration outlives the session, so that a commit-only send is meaningful.</param>
	[Theory]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	public async Task SendConfigAsync_WithoutLinesAndTheLastStepFailing_ThrowsCommitConfirmed(string deviceType)
	{
		// Arrange
		ConfigOptions options = new() { CommitAfter = true };
		Device measured = NewDevice(deviceType);
		int lastWrite;
		await using (DeviceSession probe = await OpenAsync(deviceType, measured))
		{
			_ = await probe.SendConfigAsync([], options, Ct);
			lastWrite = measured.Transport.Writes.Count;
		}

		Device device = NewDevice(deviceType);
		FailWrite(device, (_, count) => count == lastWrite, Failure.Silent);
		await using DeviceSession session = await OpenAsync(deviceType, device);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.SendConfigAsync([], options, Ct));

		// Assert
		Assert.True(failure.CommitConfirmed);
		Assert.Single(device.Commits());
	}

	#endregion

	#region The save after the commit

	/// <summary>
	/// Verifies that a save that the device reports as failed after a commit that completed is a confirmed commit whose later step failed: the
	/// save failure is the inner exception, and the change is on the device.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheSaveFailsAfterTheCommit_ThrowsCommitConfirmedOnVyos()
	{
		// Arrange
		VyosScript vyos = new() { FailSave = true };
		await using DeviceSession session = await DeviceSession.CreateAsync(vyos.Attach(_time), TestSessions.Options("vyos", _time), Ct);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => session.SendConfigAsync(["set system time-zone UTC"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct));

		// Assert
		Assert.True(failure.CommitConfirmed);
		Assert.IsType<DeviceConfigException>(failure.InnerException);
		Assert.Contains("saving the configuration", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Done", failure.Message, StringComparison.Ordinal);
		Assert.Single(vyos.Commits);
		Assert.Equal(["set system time-zone UTC"], vyos.Running);
	}

	/// <summary>
	/// Verifies that a save that the device never answers after a commit that completed is a confirmed commit whose later step failed, on the
	/// platforms that have a save command.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type with a save command.</param>
	[Theory]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task SendConfigAsync_WhenTheSaveTimesOutAfterTheCommit_ThrowsCommitConfirmed(string deviceType)
	{
		// Arrange
		Device device = NewDevice(deviceType);
		FailWrite(device, (data, _) => data.StartsWith("save", StringComparison.Ordinal), Failure.Silent);
		await using DeviceSession session = await OpenAsync(deviceType, device);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => session.SendConfigAsync([device.Line], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct));

		// Assert
		AssertConfirmed(failure, device, device.Line);
		Assert.IsType<DeviceReadTimeoutException>(failure.InnerException);
		Assert.Contains("saving the configuration", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a save that the platform does not have, requested together with a commit on a session that is not guarded, is refused before anything is written: nothing is committed.
	/// </summary>
	/// <param name="deviceType">The commit-capable device type without a save command.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	public async Task SendConfigAsync_WithASaveAndACommitWhereThereIsNoSaveCommand_RefusesAndCommitsNothing(string deviceType)
	{
		// Arrange
		Device device = NewDevice(deviceType);
		await using DeviceSession session = await OpenAsync(deviceType, device);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => session.SendConfigAsync([device.Line], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.Empty(device.Commits());
		Assert.True(session.IsShellStateKnown);
	}

	#endregion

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
