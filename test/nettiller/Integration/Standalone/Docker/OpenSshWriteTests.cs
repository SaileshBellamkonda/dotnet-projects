// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T2: the public-API tests that change the real OpenSSH server: SCP uploads, overwrites and downloads, <c>sudo</c> elevation, and a jump host through a container to itself. They
/// always run against the Testcontainers container; against a bring-your-own host they run only with <c>NETTILLER_IT_ALLOW_WRITES=1</c> (the jump host test never, because it reconfigures
/// <c>sshd</c>, and then only against a container of its own, never the shared server the other classes use at the same time).
/// </summary>
/// <param name="fixture">The shared SSH server.</param>
/// <param name="bastion">The dedicated bastion of the jump host test.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the round trip reproducible; nothing here is security related.")]
public sealed class OpenSshWriteTests(SshTargetFixture fixture, JumpHostBastionFixture bastion)
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	#region SCP

	/// <summary>
	/// Verifies a real SCP round trip through <see cref="INetTillerClient.TransferFileAsync"/>: an in-memory upload is verified by the device's SHA-256, an identical second upload is
	/// skipped, and the file downloads again byte for byte into the transfer root.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_UploadVerifyThenDownload_RoundTripsOverRealScp()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		using TempDirectory root = new();
		using TargetClient host = TargetClient.Create(target, options => options.FileTransferRoot = root.Path);
		byte[] content = RandomContent(200 * 1024);
		string sha256 = Convert.ToHexString(SHA256.HashData(content));
		string remotePath = RemotePath();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			// Act
			FileTransferResult upload = await host.Client.TransferFileAsync(host.DeviceTarget, Put(remotePath, content), testToken);
			FileTransferResult repeated = await host.Client.TransferFileAsync(host.DeviceTarget, Put(remotePath, content), testToken);
			FileTransferResult download = await host.Client.TransferFileAsync(
				host.DeviceTarget,
				new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = remotePath, LocalPath = "roundtrip.bin" },
				testToken);

			// Assert
			Assert.True(upload.Verified);
			Assert.False(upload.Skipped);
			Assert.Equal(content.Length, upload.BytesTransferred);
			Assert.Equal(sha256, upload.Sha256);
			Assert.True(repeated.Skipped);
			Assert.True(repeated.Verified);
			Assert.Equal(0, repeated.BytesTransferred);
			Assert.True(download.Verified);
			Assert.Equal(content, await File.ReadAllBytesAsync(Path.Combine(root.Path, "roundtrip.bin"), testToken));
		}
		finally
		{
			await RemoveAsync(host, remotePath);
		}
	}

	/// <summary>
	/// Verifies that an existing remote file is refused without <c>Overwrite</c> and replaced, verified, with it.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_ToAnExistingFile_RefusesUnlessOverwriteIsSet()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		using TargetClient host = TargetClient.Create(target);
		byte[] original = RandomContent(2048);
		byte[] replacement = RandomContent(4096);
		string remotePath = RemotePath();
		CancellationToken testToken = TestContext.Current.CancellationToken;

		try
		{
			await host.Client.TransferFileAsync(host.DeviceTarget, Put(remotePath, original), testToken);

			// Act
			DeviceFileTransferException refused = await Assert.ThrowsAsync<DeviceFileTransferException>(
				() => host.Client.TransferFileAsync(host.DeviceTarget, Put(remotePath, replacement), testToken));
			FileTransferResult replaced = await host.Client.TransferFileAsync(host.DeviceTarget, Put(remotePath, replacement) with { Overwrite = true }, testToken);
			CommandResult onDevice = await host.Client.SendCommandAsync(host.DeviceTarget, $"sha256sum '{remotePath}'", cancellationToken: testToken);

			// Assert
			Assert.Equal(NetTillerFailureKind.FileTransferFailed, refused.FailureKind);
			Assert.True(replaced.Verified);
			Assert.Equal(Convert.ToHexString(SHA256.HashData(replacement)), replaced.Sha256);
			Assert.StartsWith(Convert.ToHexString(SHA256.HashData(replacement)), onDevice.Output.Trim().ToUpperInvariant(), StringComparison.Ordinal);
		}
		finally
		{
			await RemoveAsync(host, remotePath);
		}
	}

	/// <summary>
	/// Verifies that a download of a file that does not exist fails with a <see cref="DeviceFileTransferException"/> and leaves no local file behind.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_DownloadOfAMissingFile_FailsAndLeavesNoLocalFile()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		using TempDirectory root = new();
		using TargetClient host = TargetClient.Create(target, options => options.FileTransferRoot = root.Path);

		// Act
		await Assert.ThrowsAsync<DeviceFileTransferException>(() => host.Client.TransferFileAsync(
			host.DeviceTarget,
			new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = RemotePath(), LocalPath = "missing.bin" },
			TestContext.Current.CancellationToken));

		// Assert
		Assert.False(File.Exists(Path.Combine(root.Path, "missing.bin")));
	}

	#endregion

	#region sudo

	/// <summary>
	/// Verifies privilege elevation on the real server: with a secret the client runs <c>sudo -s</c> and answers the password prompt on every connection, three times
	/// in a row (each on a new connection, the first one printing the sudo lecture), and is root each time; without the secret it stays the login user.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithASudoSecret_ElevatesOnEveryConnection()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		if (target.Secret is null)
		{
			Assert.Skip("The target has no sudo secret (set NETTILLER_IT_SECRET for a bring-your-own host).");
		}

		using TargetClient elevated = TargetClient.Create(target, options => options.PrivilegedModeSecret = target.Secret);
		using TargetClient plain = TargetClient.Create(target);
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		List<string> ids = [];
		for (int run = 1; run <= 3; run++)
		{
			ids.Add((await elevated.Client.SendCommandAsync(elevated.DeviceTarget, "id -u", cancellationToken: testToken)).Output.Trim());
		}

		CommandResult unprivileged = await plain.Client.SendCommandAsync(plain.DeviceTarget, "id -u", cancellationToken: testToken);

		// Assert
		Assert.Equal(["0", "0", "0"], ids);
		Assert.NotEqual("0", unprivileged.Output.Trim());
	}

	#endregion

	#region Jump host

	/// <summary>
	/// Verifies a jump host end to end: a container of its own is the bastion (its <c>sshd</c> is switched to <c>AllowTcpForwarding yes</c> and reloaded, never the shared server the
	/// other tests use), and the client reaches the server again through it, as <c>127.0.0.1:2222</c> from the inside, with both host keys pinned; a wrong pin for the bastion is
	/// refused before the device is reached.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_ThroughAJumpHost_ReachesTheDeviceAndPinsTheBastionKey()
	{
		// Arrange
		SshTarget target = await bastion.RequireAsync();
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);
		using TargetClient pinned = TargetClient.Create(target, configureSsh: ssh => JumpHostBastionFixture.ThroughTheBastion(target, ssh));
		using TargetClient wrongBastionPin = TargetClient.Create(target, configureSsh: ssh =>
		{
			JumpHostBastionFixture.ThroughTheBastion(target, ssh);
			ssh.HostKeyFingerprints[target.PinKey] = new string('B', 43);
		});

		// Act
		CommandResult viaBastion = await pinned.Client.SendCommandAsync(JumpHostBastionFixture.InsideTarget, "echo through-the-bastion", cancellationToken: limit.Token);
		DeviceHostKeyException refused = await Assert.ThrowsAsync<DeviceHostKeyException>(
			() => wrongBastionPin.Client.SendCommandAsync(JumpHostBastionFixture.InsideTarget, "echo never", cancellationToken: limit.Token));

		// Assert
		Assert.Equal("through-the-bastion", viaBastion.Output.Trim());
		Assert.Equal(target.HostKeyFingerprintSha256, refused.PresentedFingerprintSha256);
	}

	#endregion

	private static FileTransferRequest Put(string remotePath, byte[] content) =>
		new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = content };

	private static byte[] RandomContent(int length)
	{
		byte[] content = new byte[length];
		new Random(20260926).NextBytes(content);
		return content;
	}

	private static string RemotePath() => $"/tmp/nettiller-it-{Guid.NewGuid():N}.bin";

	// Best effort: the file is the test's own, and a cleanup that fails (a dropped connection, a timeout) must not replace the assertion that failed before it in the finally block.
	private static async Task RemoveAsync(TargetClient host, string remotePath)
	{
		using CancellationTokenSource limit = new(TimeSpan.FromSeconds(30));
		try
		{
			_ = await host.Client.SendCommandAsync(host.DeviceTarget, $"rm -f '{remotePath}'", cancellationToken: limit.Token);
		}
		catch (Exception ex) when (ex is NetTillerException or OperationCanceledException)
		{
			_ = ex;
		}
	}

	/// <summary>A self-deleting local directory that is the transfer root of a test.</summary>
	private sealed class TempDirectory : IDisposable
	{
		public TempDirectory()
		{
			Path = Directory.CreateTempSubdirectory("nettiller-it-").FullName;
		}

		public string Path { get; }

		public void Dispose() => Directory.Delete(Path, recursive: true);
	}
}
