// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what a failure of a batch of commands, or of an operation of the caller's own, says once something was sent to the device: it is not retriable, even when it came before the write of the step that failed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClientCommandFailureTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestSessions.Token;

	private static DeviceTarget Target => ClientRig.Target;

	private ClientRig NewRig(Action<ScriptedDeviceTransport>? configure = null)
	{
		FakeDeviceSessionFactory sessions = new(_ =>
		{
			CiscoIosScript device = new("router", startPrivileged: true);
			device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
			ScriptedDeviceTransport transport = device.Attach(_time);
			configure?.Invoke(transport);
			return transport;
		});
		return new ClientRig(static options => options.DeviceType = "cisco_ios", sessions: sessions, time: _time);
	}

	/// <summary>
	/// Verifies that a later command of a batch that fails before its own write is not retriable: the commands before it ran.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_WhenALaterCommandFailsBeforeItsWrite_IsNotRetriable()
	{
		// Arrange
		bool firstRan = false;
		using ClientRig rig = NewRig(transport =>
		{
			Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
			transport.Responder = data =>
			{
				// The Enter that finds the prompt of the second command: the channel closes before that command is written.
				if (firstRan && data == "\n")
				{
					transport.Close();
					return [];
				}

				firstRan |= data == "show clock\n";
				return inner(data);
			};
		});

		// Act
		Exception? failure = await Record.ExceptionAsync(() => rig.Client.SendCommandsAsync(Target, ["show clock", "show version"], cancellationToken: Token));

		// Assert
		NetTillerException classified = Assert.IsAssignableFrom<NetTillerException>(failure);
		Assert.True(firstRan);
		Assert.False(classified.IsRetriable);
		Assert.NotEqual(DeviceStateImpact.None, classified.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that an operation of the caller's own that fails after it sent a command is not retriable, whatever failed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_WhenItFailsAfterACommand_IsNotRetriable()
	{
		// Arrange
		using ClientRig rig = NewRig();

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.Client.ExecuteAsync<string>(
			Target,
			async (session, token) =>
			{
				_ = await session.SendCommandAsync("show clock", cancellationToken: token);
				throw new DeviceConnectionException("The connection was lost.");
			},
			Token));

		// Assert
		Assert.False(failure.IsRetriable);
		Assert.NotEqual(DeviceStateImpact.None, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that an operation of the caller's own that only read the configuration, with a command of the caller, stays retriable: the call says that it reads.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_WhenItFailsAfterAConfigurationRetrieval_StaysRetriable()
	{
		// Arrange
		using ClientRig rig = NewRig();
		bool read = false;

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.Client.ExecuteAsync<string>(
			Target,
			async (session, token) =>
			{
				_ = await session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "show clock" }, token);
				read = true;
				throw new DeviceConnectionException("The connection was lost.");
			},
			Token));

		// Assert
		Assert.True(read);
		Assert.True(failure.IsRetriable);
	}

	/// <summary>
	/// Verifies that an operation of the caller's own that fails before it sent anything stays retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_WhenItFailsBeforeAnythingIsSent_StaysRetriable()
	{
		// Arrange
		using ClientRig rig = NewRig();

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.Client.ExecuteAsync<string>(
			Target,
			static (_, _) => throw new DeviceConnectionException("The connection was lost."),
			Token));

		// Assert
		Assert.True(failure.IsRetriable);
	}
}
