// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of how the save of Cisco IOS judges the reply of the router: which replies are a success, which are a rejection, and how the question of the copy form is answered.
/// </summary>
/// <remarks>
/// The save is judged by the rejection words of the family and by a line that starts with the error word (see <see cref="CiscoFamilySaveErrorTests"/>); the router prints no marker of success that every release shares.
/// A reply with another percent-sign error is therefore not a failure today, and the tests record that as the present behaviour.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosSaveBehaviourTests
{
	private const string COPY_COMMAND = "copy running-config startup-config";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that the question of the copy form is answered once, with the Enter key, and that the save then ends at the prompt.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithTheCopyFormAndTheConfirmOption_AnswersTheQuestionOnce()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await session.SaveConfigAsync(COPY_COMMAND, confirm: true, cancellationToken: Ct);

		// Assert
		Assert.Equal(["\n", "\n", COPY_COMMAND + "\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that a question which the router asks again after the answer is not answered a second time, and that the save then fails with a read timeout after the fixed wait of the save, whatever the read
	/// timeout of the session is.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenTheQuestionIsAskedAgain_FailsWithAReadTimeoutAfterTheSaveWait()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		bool asked = false;
		transport.Responder = write =>
		{
			if (write == COPY_COMMAND + "\n")
			{
				asked = true;
			}
			else if (asked && write == "\n")
			{
				return [new ScriptChunk("\r\nDestination filename [startup-config]? ")];
			}

			return inner(write);
		};
		int writesAfterOpen = transport.Writes.Count;
		TimeSpan started = _time.Elapsed;

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SaveConfigAsync(COPY_COMMAND, confirm: true, cancellationToken: Ct));

		// Assert
		Assert.Equal(["\n", "\n", COPY_COMMAND + "\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.InRange(_time.Elapsed - started, TimeSpan.FromSeconds(100), TimeSpan.FromSeconds(102));
		Assert.Equal(NetTillerFailureKind.ReadTimeout, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that the question of the copy form is not answered when the caller does not say the router asks it: the save ends in a read timeout after the fixed wait of the save.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithTheCopyFormAndNoConfirmOption_FailsWithAReadTimeoutAfterTheSaveWait()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		TimeSpan started = _time.Elapsed;

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SaveConfigAsync(COPY_COMMAND, confirm: false, cancellationToken: Ct));

		// Assert
		Assert.InRange(_time.Elapsed - started, TimeSpan.FromSeconds(100), TimeSpan.FromSeconds(102));
		Assert.Equal(0, device.SaveCount);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, failure.FailureKind);
	}

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenAsync()
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		return (session, transport);
	}
}
