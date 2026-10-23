// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Docker-tier integration tests of the SCP file transfer against a real OpenSSH server: the whole stack (client, shell session,
/// hashing over the shell, the SCP codec of the SSH package on an exec channel of the shell's connection) with the <c>linux</c> platform, the host key policy of that connection,
/// and the jump host tunnel.
/// </summary>
/// <remarks>
/// <para>
/// The server comes from the shared <see cref="SshTargetFixture"/> (a bring-your-own host of <c>NETTILLER_IT_HOST</c>, else a throwaway Testcontainers
/// OpenSSH container on the Docker engine that answers, else the tests skip with a reason; a container that cannot be started on an engine that answers fails them), see <see cref="IntegrationEnvironment"/>.
/// The tests that upload or overwrite (<c>writes: true</c>) run against a bring-your-own host only with <c>NETTILLER_IT_ALLOW_WRITES=1</c>; the jump host
/// test always runs against a container of its own. What the transfer itself needs on the server is <c>scp</c> (the legacy <c>scp -t</c>/<c>scp -f</c> exec that
/// the codec speaks), <c>sh</c> (the existence check, the creation of the private staging directory, the permission step, the move, and the deletes run as <c>sh -c</c> scripts), and
/// coreutils-style <c>test</c>, <c>mkdir</c> (<c>-m</c>), <c>stat</c> (<c>-L -c %a</c>, which GNU coreutils and BusyBox understand), <c>chmod</c>, <c>mv</c>, <c>rmdir</c>, <c>rm</c>, <c>sha256sum</c>,
/// <c>df</c>, and <c>wc</c> on the path, and a writable <c>/tmp</c>.
/// The transfer no longer runs <c>ls</c>; the tests themselves still use <c>mkdir</c>, <c>ls -A</c> and <c>ls -1A</c>, <c>stat</c>, <c>chmod</c>, and <c>rm -rf</c> over the shell to prepare
/// and inspect the server. The <c>linuxserver/openssh-server</c> image has all of them. The tests create files under <c>/tmp</c> with random names and remove them.
/// </para>
/// </remarks>
/// <param name="fixture">The shared SSH server.</param>
/// <param name="bastion">The bastion of the jump host test.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the round trip reproducible; nothing here is security related.")]
public sealed class ScpSshIntegrationTests(SshTargetFixture fixture, BastionFixture bastion) : IDisposable
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	private readonly List<ServiceProvider> _providers = [];

	private readonly List<TempDirectory> _directories = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}

		foreach (TempDirectory directory in _directories)
		{
			directory.Dispose();
		}
	}

	private static Action<NetTillerOptions> WithFileTransfer(Action<NetTillerOptions>? configure) => options =>
	{
		options.FileTransferTimeout = TimeSpan.FromMinutes(2);
		configure?.Invoke(options);
	};

	private INetTillerClient CreateClient(SshTarget target, Action<NetTillerOptions>? configure = null, Action<SshOptions>? configureSsh = null)
	{
		ServiceProvider provider = IntegrationEnvironment.CreateProvider(target, WithFileTransfer(configure), configureSsh);
		_providers.Add(provider);
		return provider.GetRequiredService<INetTillerClient>();
	}

	private static byte[] RandomContent(int length)
	{
		byte[] content = new byte[length];
		new Random(20260925).NextBytes(content);
		return content;
	}

	private static string RemotePath() => $"/tmp/nettiller-scp-{Guid.NewGuid():N}.bin";

	private static async Task RemoveAsync(INetTillerClient client, DeviceTarget target, string remotePath) =>
		await client.SendCommandAsync(target, $"rm -f '{remotePath}'", cancellationToken: CancellationToken.None);

	#region Transfers

	/// <summary>
	/// Verifies a real round trip: an in-memory upload is verified by the device's SHA-256, an identical second upload is skipped,
	/// and the file is downloaded again byte for byte into the transfer root.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_UploadThenDownload_RoundTripsOverRealScp()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		TempDirectory root = new();
		_directories.Add(root);
		INetTillerClient client = CreateClient(target, o => o.FileTransferRoot = root.Path);
		byte[] content = RandomContent(300 * 1024);
		string sha256 = Convert.ToHexString(SHA256.HashData(content));
		string remotePath = RemotePath();

		try
		{
			// Act
			FileTransferResult upload = await client.TransferFileAsync(
				target.ToDeviceTarget(),
				new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = content },
				TestContext.Current.CancellationToken);
			FileTransferResult repeated = await client.TransferFileAsync(
				target.ToDeviceTarget(),
				new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = content },
				TestContext.Current.CancellationToken);
			FileTransferResult download = await client.TransferFileAsync(
				target.ToDeviceTarget(),
				new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = remotePath, LocalPath = "roundtrip.bin" },
				TestContext.Current.CancellationToken);

			// Assert
			Assert.True(upload.Verified);
			Assert.False(upload.Skipped);
			Assert.Equal(content.Length, upload.BytesTransferred);
			Assert.Equal(sha256, upload.Sha256);
			Assert.True(repeated.Skipped);
			Assert.True(repeated.Verified);
			Assert.Equal(0, repeated.BytesTransferred);
			Assert.True(download.Verified);
			Assert.Equal(content.Length, download.BytesTransferred);
			Assert.Equal(content, await File.ReadAllBytesAsync(root.Combine("roundtrip.bin"), TestContext.Current.CancellationToken));
		}
		finally
		{
			await RemoveAsync(client, target.ToDeviceTarget(), remotePath);
		}
	}

	/// <summary>
	/// Verifies that an upload from a file inside the transfer root works, that an existing remote file is refused without <c>Overwrite</c>, that the overwriting
	/// upload replaces it, and that the staged file it went through is gone afterwards (the directory holds exactly the destination).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_UploadFromTheTransferRoot_RefusesToReplaceUnlessAllowed()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		TempDirectory root = new();
		_directories.Add(root);
		INetTillerClient client = CreateClient(target, o => o.FileTransferRoot = root.Path);
		root.WriteFile("config.txt", RandomContent(2048));
		byte[] replacement = RandomContent(4096);
		root.WriteFile("replacement.txt", replacement);

		// A directory of its own, so that the listing below sees only what this test's transfers left.
		string directory = $"/tmp/nettiller-scp-{Guid.NewGuid():N}";
		string remotePath = $"{directory}/config.txt";
		await client.SendCommandAsync(target.ToDeviceTarget(), $"mkdir '{directory}'", cancellationToken: TestContext.Current.CancellationToken);

		try
		{
			await client.TransferFileAsync(target.ToDeviceTarget(), new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = remotePath, LocalPath = "config.txt" }, TestContext.Current.CancellationToken);

			// Act
			DeviceFileTransferException refused = await Assert.ThrowsAsync<DeviceFileTransferException>(
				() => client.TransferFileAsync(target.ToDeviceTarget(), new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = remotePath, LocalPath = "replacement.txt" }, TestContext.Current.CancellationToken));
			FileTransferResult replaced = await client.TransferFileAsync(
				target.ToDeviceTarget(),
				new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = remotePath, LocalPath = "replacement.txt", Overwrite = true },
				TestContext.Current.CancellationToken);

			// The test's own inspection of the server (the transfer itself runs no ls): -A lists hidden entries too, so a staging directory .nettiller-*.part left behind would show.
			CommandResult listing = await client.SendCommandAsync(target.ToDeviceTarget(), $"ls -A '{directory}'", cancellationToken: TestContext.Current.CancellationToken);

			// Assert
			Assert.Equal(NetTillerFailureKind.FileTransferFailed, refused.FailureKind);
			Assert.True(replaced.Verified);
			Assert.Equal(Convert.ToHexString(SHA256.HashData(replacement)), replaced.Sha256);
			Assert.Equal("config.txt", listing.Output.Trim());
		}
		finally
		{
			await client.SendCommandAsync(target.ToDeviceTarget(), $"rm -rf '{directory}'", cancellationToken: CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies, against a real server, that the private staging directory is what it claims to be: created with mode 700 whatever umask the account has (a permissive <c>umask 000</c>
	/// included), refused when its name is taken (no <c>-p</c>), and removed with its file by the cleanup, which leaves a directory that holds something else alone.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task StagingDirectory_OnARealServer_IsPrivateWhateverTheUmaskAndIsRemovedByTheCleanup()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		INetTillerClient client = CreateClient(target);
		string directory = $"/tmp/nettiller-scp-{Guid.NewGuid():N}";
		FileTransferCommandSet platform = LinuxShell.CommandSet();
		string staged = platform.GetStagingPath($"{directory}/it's.bin", "t0k");
		string staging = $"{directory}/.nettiller-t0k.part";
		Assert.Equal($"{staging}/upload", staged);
		await client.SendCommandAsync(target.ToDeviceTarget(), $"mkdir '{directory}'", cancellationToken: TestContext.Current.CancellationToken);

		try
		{
			// Act
			(string mode, bool takenRefused, string afterCleanup, string otherSurvives) = await client.ExecuteAsync(
				target.ToDeviceTarget(),
				async (session, token) =>
				{
					_ = await session.SendCommandAsync("umask 000", cancellationToken: token);
					await platform.PrepareStagingAsync(session, staged, token);
					string stagingMode = (await session.SendCommandAsync($"stat -c %a '{staging}'", cancellationToken: token)).Output.Trim();
					bool refused = await Assert.ThrowsAsync<DeviceFileTransferException>(() => platform.PrepareStagingAsync(session, staged, token)) is not null;

					_ = await session.SendCommandAsync($"echo x > '{staged}'", cancellationToken: token);
					await platform.DeleteStagedFileAsync(session, staged, token);
					string listing = (await session.SendCommandAsync($"ls -A '{directory}'", cancellationToken: token)).Output.Trim();

					await platform.PrepareStagingAsync(session, staged, token);
					_ = await session.SendCommandAsync($"echo x > '{staging}/other'", cancellationToken: token);
					await platform.DeleteStagedFileAsync(session, staged, token);
					string survivors = (await session.SendCommandAsync($"ls -A '{staging}'", cancellationToken: token)).Output.Trim();
					return (stagingMode, refused, listing, survivors);
				},
				TestContext.Current.CancellationToken);

			// Assert
			Assert.Equal("700", mode);
			Assert.True(takenRefused);
			Assert.Empty(afterCleanup);
			Assert.Equal("other", otherSurvives);
		}
		finally
		{
			await client.SendCommandAsync(target.ToDeviceTarget(), $"rm -rf '{directory}'", cancellationToken: CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies, against a real server, that overwriting a file keeps its permissions: the upload is staged and moved over the destination, which is a new file, so the
	/// mode of the old file must be carried over before the move (a private file must not come back readable by everyone, an executable must stay executable), and
	/// the directory holds only the destination afterwards.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_OverwritingAFile_KeepsItsPermissions()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		INetTillerClient client = CreateClient(target);
		string directory = $"/tmp/nettiller-scp-{Guid.NewGuid():N}";
		await client.SendCommandAsync(target.ToDeviceTarget(), $"mkdir '{directory}'", cancellationToken: TestContext.Current.CancellationToken);

		try
		{
			foreach (string mode in (string[])["600", "750"])
			{
				string remotePath = $"{directory}/mode-{mode}.bin";
				await client.TransferFileAsync(
					target.ToDeviceTarget(),
					new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = RandomContent(1024) },
					TestContext.Current.CancellationToken);
				_ = await client.SendCommandAsync(target.ToDeviceTarget(), $"chmod {mode} '{remotePath}'", cancellationToken: TestContext.Current.CancellationToken);
				CommandResult before = await client.SendCommandAsync(target.ToDeviceTarget(), $"stat -c %a '{remotePath}'", cancellationToken: TestContext.Current.CancellationToken);
				byte[] replacement = RandomContent(2048);

				// Act
				FileTransferResult replaced = await client.TransferFileAsync(
					target.ToDeviceTarget(),
					new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = replacement, Overwrite = true },
					TestContext.Current.CancellationToken);
				CommandResult after = await client.SendCommandAsync(target.ToDeviceTarget(), $"stat -c %a '{remotePath}'", cancellationToken: TestContext.Current.CancellationToken);

				// Assert
				Assert.Equal(mode, before.Output.Trim());
				Assert.True(replaced.Verified);
				Assert.Equal(mode, after.Output.Trim());
			}

			CommandResult listing = await client.SendCommandAsync(target.ToDeviceTarget(), $"ls -1A '{directory}'", cancellationToken: TestContext.Current.CancellationToken);
			Assert.Equal(["mode-600.bin", "mode-750.bin"], listing.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Order(StringComparer.Ordinal));
		}
		finally
		{
			await client.SendCommandAsync(target.ToDeviceTarget(), $"rm -rf '{directory}'", cancellationToken: CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies, against a real server, that an overwriting upload into a very long directory works: the commands of the transfer name the paths several times, so their
	/// lines are far longer than the 511 columns of the terminal, and the echo of a long command must still be read.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_OverwritingInAVeryLongDirectory_ReadsTheEchoOfTheLongCommands()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		INetTillerClient client = CreateClient(target);
		string directory = $"/tmp/nettiller-scp-{Guid.NewGuid():N}";
		string deep = $"{directory}/{new string('d', 200)}";
		await client.SendCommandAsync(target.ToDeviceTarget(), $"mkdir -p '{deep}'", cancellationToken: TestContext.Current.CancellationToken);

		try
		{
			string remotePath = $"{deep}/file.bin";
			await client.TransferFileAsync(
				target.ToDeviceTarget(),
				new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = RandomContent(1024) },
				TestContext.Current.CancellationToken);
			byte[] replacement = RandomContent(2048);

			// Act
			FileTransferResult replaced = await client.TransferFileAsync(
				target.ToDeviceTarget(),
				new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = replacement, Overwrite = true },
				TestContext.Current.CancellationToken);

			// Assert
			Assert.True(replaced.Verified);
			Assert.Equal(Convert.ToHexString(SHA256.HashData(replacement)), replaced.Sha256);
		}
		finally
		{
			await client.SendCommandAsync(target.ToDeviceTarget(), $"rm -rf '{directory}'", cancellationToken: CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies, against a real shell, that a name a terminal shows quoted (a space and a quote) is found: the second upload of the same content is skipped as identical
	/// (it needs the existence check and the hash to agree on the name), a different content is refused without <c>Overwrite</c>, and the file downloads again.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_WithASpaceAndAQuoteInTheName_FindsTheExistingFile()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		TempDirectory root = new();
		_directories.Add(root);
		INetTillerClient client = CreateClient(target, o => o.FileTransferRoot = root.Path);
		byte[] content = RandomContent(4096);
		string directory = $"/tmp/nettiller-scp-{Guid.NewGuid():N}";
		string remotePath = $"{directory}/it's my file.bin";
		await client.SendCommandAsync(target.ToDeviceTarget(), $"mkdir '{directory}'", cancellationToken: TestContext.Current.CancellationToken);

		try
		{
			FileTransferRequest put = new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = content };

			// Act
			FileTransferResult first = await client.TransferFileAsync(target.ToDeviceTarget(), put, TestContext.Current.CancellationToken);
			FileTransferResult repeated = await client.TransferFileAsync(target.ToDeviceTarget(), put, TestContext.Current.CancellationToken);
			DeviceFileTransferException refused = await Assert.ThrowsAsync<DeviceFileTransferException>(
				() => client.TransferFileAsync(target.ToDeviceTarget(), put with { Content = RandomContent(2048) }, TestContext.Current.CancellationToken));
			FileTransferResult download = await client.TransferFileAsync(
				target.ToDeviceTarget(),
				new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = remotePath, LocalPath = "quoted.bin" },
				TestContext.Current.CancellationToken);

			// Assert
			Assert.True(first.Verified);
			Assert.True(repeated.Skipped);
			Assert.Equal(NetTillerFailureKind.FileTransferFailed, refused.FailureKind);
			Assert.True(download.Verified);
			Assert.Equal(content, await File.ReadAllBytesAsync(root.Combine("quoted.bin"), TestContext.Current.CancellationToken));
		}
		finally
		{
			await client.SendCommandAsync(target.ToDeviceTarget(), $"rm -rf '{directory}'", cancellationToken: CancellationToken.None);
		}
	}

	/// <summary>
	/// Verifies that a download of a file that does not exist fails with a transfer exception that carries no device output.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_DownloadOfAMissingFile_FailsWithATransferException()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(); // A download changes nothing on the server, so it also runs against a bring-your-own host.
		TempDirectory root = new();
		_directories.Add(root);
		INetTillerClient client = CreateClient(target, o => o.FileTransferRoot = root.Path);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => client.TransferFileAsync(target.ToDeviceTarget(), new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = RemotePath(), LocalPath = "missing.bin" }, TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("not found", exception.Message, StringComparison.Ordinal);
		Assert.False(File.Exists(root.Combine("missing.bin")));
	}

	#endregion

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
