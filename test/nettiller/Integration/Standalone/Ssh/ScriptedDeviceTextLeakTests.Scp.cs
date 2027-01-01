// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The part of <see cref="ScriptedDeviceTextLeakTests"/> with the rows that call <see cref="INetTillerClient.TransferFileAsync"/> over SCP.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ScriptedDeviceTextLeakTests
{
	#region SCP

	/// <summary>
	/// Verifies that an SCP server which answers a download with an error line (the byte 2, the marker, a line feed) fails <see cref="INetTillerClient.TransferFileAsync"/> with a
	/// <see cref="DeviceFileTransferException"/> that carries the marker nowhere. The device reports that the file exists, so the transfer really reaches SCP.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_WhenTheScpServerAnswersWithAnErrorLine_TheFailureAndTheLogsCarryNoDeviceText()
	{
		// Arrange
		ScriptedFault fault = Fault(ScriptedFaultStage.ScpErrorLine);
		await using LeakRig control = await LeakRig.StartAsync(fault, cancellationToken: TestContext.Current.CancellationToken);
		Exception raw = await DeviceTextProbe.RawScpFailureAsync(control.Server, TestContext.Current.CancellationToken);

		// Act, Assert
		await AssertTransferFailureIsCleanAsync(fault, raw, "The SCP download failed.", TestContext.Current.CancellationToken);
	}

	/// <summary>
	/// Verifies the same for an SCP server that disconnects with the marker in the description when the exec request of the transfer arrives.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_WhenTheScpServerDisconnectsOnTheExecRequest_TheFailureAndTheLogsCarryNoDeviceText()
	{
		// Arrange
		ScriptedFault fault = Fault(ScriptedFaultStage.ScpDisconnect);
		await using LeakRig control = await LeakRig.StartAsync(fault, cancellationToken: TestContext.Current.CancellationToken);
		Exception raw = await DeviceTextProbe.RawScpFailureAsync(control.Server, TestContext.Current.CancellationToken);

		// Act, Assert
		await AssertTransferFailureIsCleanAsync(fault, raw, "The connection to the device closed while a channel was being opened.", TestContext.Current.CancellationToken);
	}

	/// <summary>
	/// Verifies the connect step of the second connection of a transfer. A platform that accepts no further channel on the connection of its shell (Cisco IOS) gets a connection of its own for the file
	/// channel: the shell connection of the transfer works, and the second connection is disconnected by the server right after the key exchange with the marker in the description. The failure of the
	/// transfer is a connection failure that carries the marker nowhere.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_WhenTheScpConnectionIsDisconnectedDuringTheConnect_TheFailureAndTheLogsCarryNoDeviceText()
	{
		// Arrange
		ScriptedFault fault = Fault(ScriptedFaultStage.KeyExchange, connections: position => position >= 2);
		await using LeakRig control = await LeakRig.StartAsync(Fault(ScriptedFaultStage.KeyExchange), cancellationToken: TestContext.Current.CancellationToken);
		Exception raw = await DeviceTextProbe.RawConnectFailureAsync(control.Server, TestContext.Current.CancellationToken);
		DirectoryInfo root = Directory.CreateTempSubdirectory("nettiller-leak-");
		try
		{
			await using LeakRig rig = await LeakRig.StartAsync(fault, CreateIosTransferDevice, (options, _) => options.FileTransferRoot = root.FullName, cancellationToken: TestContext.Current.CancellationToken);
			using CancellationTokenSource bound = TestTime.Bound(TestContext.Current.CancellationToken);
			DeviceTarget target = new(rig.Target.Host, rig.Target.Port, "cisco_ios");
			FileTransferRequest request = new() { Direction = FileTransferDirection.Get, RemotePath = "flash:/leak-test.bin", LocalPath = "leak-test.bin", VerifyHash = false };

			// Act
			DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.Client.TransferFileAsync(target, request, bound.Token));

			// Assert
			AssertControlCarriesMarker(raw, ScriptedFaultStage.KeyExchange);
			Assert.Single(rig.Server.Faults);
			Assert.NotEmpty(rig.Logs.Entries);
			DeviceTextProbe.AssertAbsent(MARKER, failure, rig.Logs);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	private static async Task AssertTransferFailureIsCleanAsync(ScriptedFault fault, Exception raw, string expectedMessage, CancellationToken testToken)
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("nettiller-leak-");
		try
		{
			await using LeakRig rig = await LeakRig.StartAsync(fault, CreateTransferDevice, (options, _) => options.FileTransferRoot = root.FullName, cancellationToken: testToken);
			using CancellationTokenSource bound = TestTime.Bound(testToken);
			FileTransferRequest request = new() { Direction = FileTransferDirection.Get, RemotePath = "/var/tmp/leak-test.bin", LocalPath = "leak-test.bin", VerifyHash = false };

			// Act
			NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => rig.Client.TransferFileAsync(rig.Target, request, bound.Token));

			// Assert
			Assert.Contains(MARKER, raw.Message, StringComparison.Ordinal);
			Assert.Single(rig.Server.Faults);
			Assert.Contains(expectedMessage, failure.Message, StringComparison.Ordinal);
			Assert.NotEmpty(rig.Logs.Entries);
			DeviceTextProbe.AssertAbsent(MARKER, failure, rig.Logs);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// The Linux device of the scenario catalogue, plus the answers the download of a file needs before SCP starts (the file exists, its size), so that the tests can reach the
	/// SCP connection. The commands carry quoted paths and scripts, so they are recognized by their fixed parts and not compared as a whole.
	/// </summary>
	private static ScriptedDevice CreateTransferDevice()
	{
		LinuxShellScript script = new(ScriptedCredentials.USER, "linux01", ScriptedCredentials.SECRET);
		return new ScriptedDevice(
			time =>
			{
				ScriptedDeviceTransport transport = script.Attach(time);
				Func<string, IReadOnlyList<ScriptChunk>?> linux = transport.Responder!;
				transport.Responder = data => AnswerTransferCommand(data, script.Prompt) ?? linux(data);
				return transport;
			},
			() => [],
			() => [],
			() => [],
			() => 0,
			() => script.LoggedOut,
			script.Outputs,
			null);
	}

	/// <summary>
	/// The Cisco IOS device of the scenario catalogue, plus the listing of the file the download names, so that the tests can reach the second connection of the transfer (a platform that accepts
	/// no further channel on the connection of its shell opens one of its own).
	/// </summary>
	private static ScriptedDevice CreateIosTransferDevice()
	{
		ScriptedDevice device = DeviceScenarios.For("cisco_ios").Create();
		device.Outputs["dir flash:/leak-test.bin"] =
		[
			"Directory of flash:/leak-test.bin",
			string.Empty,
			"   14  -rw-        1024  Jan  1 2024 00:00:00 +00:00  leak-test.bin",
			string.Empty,
			"1651507200 bytes total (1200000000 bytes free)",
		];
		return device;
	}

	private static IReadOnlyList<ScriptChunk>? AnswerTransferCommand(string data, string prompt)
	{
		string line = data.TrimEnd('\r', '\n');
		string? output = line switch
		{
			_ when line.Contains("""NETTILLER_""EXISTS""", StringComparison.Ordinal) => "NETTILLER_EXISTS",
			_ when line.StartsWith("wc -c <", StringComparison.Ordinal) => "1024",
			_ => null,
		};
		return output is null ? null : [new ScriptChunk(line + "\r\n" + output + "\r\n" + prompt)];
	}

	#endregion
}
