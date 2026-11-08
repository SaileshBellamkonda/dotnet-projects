// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The row of <see cref="ScriptedTelnetLoginTests"/> about the refusal of a file transfer over Telnet.
/// </summary>
public sealed partial class ScriptedTelnetLoginTests
{
	/// <summary>
	/// Verifies that <see cref="INetTillerClient.TransferFileAsync"/> refuses a Telnet device type unconditionally, even with
	/// <see cref="TelnetOptions.Allow"/> set (SCP needs SSH), proving the separate, unconditional refusal of the transfer
	/// end to end.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_WithAllowTelnetTrue_IsStillRefusedBecauseScpNeedsSsh()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("cisco_ios");
		CancellationToken testToken = TestContext.Current.CancellationToken;
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = "flash:/uplink.cfg", Content = (byte[])[1, 2, 3] };

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => rig.Client.TransferFileAsync(rig.Target, request, testToken));

		// Assert
		Assert.Contains("which has no file channel", failure.Message, StringComparison.Ordinal);
	}
}
