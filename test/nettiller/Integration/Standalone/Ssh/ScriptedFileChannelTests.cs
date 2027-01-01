// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// File transfer against a scripted device that accepts one channel per connection, as a Cisco IOS device does: the client opens the file channel on a connection of its own,
/// and that connection carries no shell, so the exec of the SCP transfer is the only channel it has.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedFileChannelTests
{
	private const int TIMEOUT_MILLISECONDS = 120_000;

	/// <summary>
	/// Verifies that a transfer on a platform that does not multiplex channels reaches the SCP server of a device that accepts one channel per connection: the failure is the fixed refusal
	/// of the SCP server (the exec was agreed), the server never refused a channel, and it started a single shell, the one of the command connection. A second connection that carried a
	/// shell would have its exec refused, which the client reports as a busy device.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_OnADeviceWithOneChannelPerConnection_OpensTheFileChannelOnAConnectionWithoutAShell()
	{
		// Arrange
		DeviceScenario ios = DeviceScenarios.For("cisco_ios");
		ScriptedServerOptions serverOptions = new()
		{
			MaxChannelsPerConnection = 1,
			Fault = new ScriptedFault { Text = "device-text-marker", Stage = ScriptedFaultStage.ScpErrorLine },
		};
		await using ScriptedSshServer server = await ios.StartServerAsync(serverOptions, static device => device.Outputs["dir flash:/image.bin"] =
		[
			"Directory of flash:/image.bin",
			string.Empty,
			"   14  -rw-        1024  Jan  1 2024 00:00:00 +00:00  image.bin",
			string.Empty,
			"1651507200 bytes total (1200000000 bytes free)",
		], cancellationToken: TestContext.Current.CancellationToken);
		DirectoryInfo root = Directory.CreateTempSubdirectory("nettiller-channels-");
		try
		{
			using ScriptedClient host = ScriptedClient.Create(server, ios, options => options.FileTransferRoot = root.FullName);
			using CancellationTokenSource bound = TestTime.Bound(TestContext.Current.CancellationToken);
			FileTransferRequest request = new() { Direction = FileTransferDirection.Get, RemotePath = "flash:/image.bin", LocalPath = "image.bin", VerifyHash = false };

			// Act
			DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => host.Client.TransferFileAsync(host.Target, request, bound.Token));

			// Assert
			Assert.Equal("The SCP download failed. The device refused the transfer.", failure.Message);
			Assert.Equal(2, server.AcceptedSessions);
			Assert.Single(server.Devices);
			Assert.Empty(server.RefusedChannels);
			Assert.Single(server.Faults);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}
}
