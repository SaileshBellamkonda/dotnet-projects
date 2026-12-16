// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core;

public sealed partial class ScpSshIntegrationTests
{
	#region Host key policy of the file channel

	/// <summary>
	/// Verifies that a transfer verifies the host key like the shell does, because it rides on the shell's own connection: the server's fingerprint is accepted (pinned by the host name, also
	/// written with the <c>SHA256:</c> prefix and padding), another one is rejected with the real one reported and nothing transferred, and <c>Strict</c> without any entry is refused
	/// before a socket is opened.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ScpClientFactory_VerifiesTheHostKeyLikeTheShellConnection()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		string fingerprint = target.HostKeyFingerprintSha256;
		INetTillerClient matching = CreateClient(target, configureSsh: ssh => IntegrationEnvironment.PinHost(ssh, target, "SHA256:" + fingerprint + "="));
		INetTillerClient mismatching = CreateClient(target, configureSsh: ssh => IntegrationEnvironment.PinHost(ssh, target, new string('A', 43)));
		INetTillerClient unlisted = CreateClient(target, configureSsh: static ssh => ssh.HostKeyFingerprints.Clear());
		string accepted = RemotePath();
		string rejectedPath = RemotePath();
		FileTransferRequest Put(string path) => new() { Direction = FileTransferDirection.Put, RemotePath = path, Content = RandomContent(512) };

		try
		{
			// Act
			FileTransferResult result = await matching.TransferFileAsync(target.ToDeviceTarget(), Put(accepted), TestContext.Current.CancellationToken);
			DeviceHostKeyException rejected = await Assert.ThrowsAsync<DeviceHostKeyException>(
				() => mismatching.TransferFileAsync(target.ToDeviceTarget(), Put(rejectedPath), TestContext.Current.CancellationToken));
			DeviceHostKeyException notConfigured = await Assert.ThrowsAsync<DeviceHostKeyException>(
				() => unlisted.TransferFileAsync(target.ToDeviceTarget(), Put(rejectedPath), TestContext.Current.CancellationToken));

			// Assert
			Assert.True(result.Verified);
			Assert.Equal(fingerprint, rejected.PresentedFingerprintSha256);
			Assert.Contains(fingerprint, rejected.Message, StringComparison.Ordinal);
			Assert.NotNull(rejected.HostKeyName);
			Assert.Contains(target.Host, notConfigured.Message, StringComparison.Ordinal);
		}
		finally
		{
			await RemoveAsync(matching, target.ToDeviceTarget(), accepted);
		}
	}

	/// <summary>
	/// Verifies that a full transfer through the client works with Strict verification and the real fingerprint.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_WithStrictHostKeyVerification_Works()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		INetTillerClient strict = CreateClient(target, configureSsh: ssh => IntegrationEnvironment.PinHost(ssh, target, target.HostKeyFingerprintSha256));
		string remotePath = RemotePath();

		try
		{
			// Act
			FileTransferResult result = await strict.TransferFileAsync(
				target.ToDeviceTarget(),
				new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = RandomContent(1024) },
				TestContext.Current.CancellationToken);

			// Assert
			Assert.True(result.Verified);
		}
		finally
		{
			await RemoveAsync(strict, target.ToDeviceTarget(), remotePath);
		}
	}

	#endregion

	#region Jump host

	/// <summary>
	/// Verifies that the transfer goes through the jump host like the shell does: the device is reached through the
	/// bastion, and the bastion's host key is verified against its own fingerprint (a wrong bastion fingerprint is rejected).
	/// </summary>
	/// <remarks>
	/// Runs against the container of the <see cref="BastionFixture"/> only. The container is its own bastion, so the two hops present the same key; they are told apart by their pin keys
	/// (<c>host:port</c> of the bastion, <c>127.0.0.1:2222</c> of the device), and only the bastion's pin is wrong in the rejection case.
	/// </remarks>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_ThroughAJumpHost_ReachesTheDeviceAndVerifiesTheBastionKey()
	{
		// Arrange
		SshTarget target = await bastion.RequireAsync();
		string fingerprint = target.HostKeyFingerprintSha256;
		INetTillerClient strict = CreateClient(target, configureSsh: ssh => IntegrationEnvironment.UseJumpHost(ssh, target));
		DeviceTarget tunnelled = IntegrationEnvironment.JumpTarget;
		string remotePath = RemotePath();
		byte[] content = RandomContent(64 * 1024);

		try
		{
			// Act
			FileTransferResult result = await strict.TransferFileAsync(
				tunnelled,
				new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = content },
				TestContext.Current.CancellationToken);

			// Assert
			Assert.True(result.Verified);
			Assert.Equal(Convert.ToHexString(SHA256.HashData(content)), result.Sha256);
		}
		finally
		{
			await RemoveAsync(strict, tunnelled, remotePath);
		}

		// A wrong fingerprint for the bastion is rejected at the jump host, before the device is reached.
		INetTillerClient wrongBastion = CreateClient(target, configureSsh: ssh =>
		{
			IntegrationEnvironment.UseJumpHost(ssh, target);
			ssh.HostKeyFingerprints[target.PinKey] = new string('B', 43);
		});
		DeviceHostKeyException rejected = await Assert.ThrowsAsync<DeviceHostKeyException>(
			() => wrongBastion.TransferFileAsync(tunnelled, new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = RemotePath(), Content = content }, TestContext.Current.CancellationToken));
		Assert.Equal(fingerprint, rejected.PresentedFingerprintSha256);
		Assert.Contains(target.PinKey, rejected.Message, StringComparison.Ordinal); // The bastion's endpoint, not the device's, is the one whose pin failed.
	}

	#endregion
}
