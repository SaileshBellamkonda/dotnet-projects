// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Security.Cryptography;

using GoldBull.Berth.Builders;
using GoldBull.Berth.Containers;

using IContainer = GoldBull.Berth.Containers.IContainer;

namespace GoldBull.NetTiller.FileTransfer;

/// <summary>Entry point of the file-transfer sample: a verified upload and download over SCP against an OpenSSH server.</summary>
[SuppressMessage("Globalization", "CA1303:Do not pass literals as localized parameters", Justification = "A console sample prints English text.")]
internal static class Program
{
	// The image and the settings that the integration tests of the repository use, at a pinned tag.
	private const string IMAGE = "lscr.io/linuxserver/openssh-server:10.3_p1-r1-ls237";

	private const string USER = "nt";

	private const int SSH_PORT = 2222;

	private const string HOST_KEY_FILE = "/config/ssh_host_keys/ssh_host_ecdsa_key.pub";

	private static async Task<int> Main()
	{
		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(5));
		DirectoryInfo directory = Directory.CreateTempSubdirectory("nettiller-transfer-");
		try
		{
			return await RunAsync(directory.FullName, limit.Token).ConfigureAwait(false) ? 0 : 1;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			await Console.Error.WriteLineAsync($"{exception.GetType().Name}: {exception.Message}").ConfigureAwait(false);
			return 1;
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	private static async Task<bool> RunAsync(string root, CancellationToken cancellationToken)
	{
		// The password exists for this run only.
		string password = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));

		Console.WriteLine($"Starting {IMAGE} ...");
		IContainer container = new ContainerBuilder(IMAGE)
			.WithEnvironment("PUID", "1000")
			.WithEnvironment("PGID", "1000")
			.WithEnvironment("PASSWORD_ACCESS", "true")
			.WithEnvironment("USER_NAME", USER)
			.WithEnvironment("USER_PASSWORD", password)
			.WithPortBinding(SSH_PORT, assignRandomHostPort: true)
			.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("\\[ls\\.io-init\\] done\\."))
			.Build();
		await using ConfiguredAsyncDisposable removal = container.ConfigureAwait(false);
		await container.StartAsync(cancellationToken).ConfigureAwait(false);

		// The host key is read inside the container and pinned, so the first connection is verified too.
		ExecResult key = await container.ExecAsync(["ssh-keygen", "-lf", HOST_KEY_FILE], cancellationToken).ConfigureAwait(false);
		string fingerprint = key.Stdout.Split(' ', StringSplitOptions.RemoveEmptyEntries).First(static part => part.StartsWith("SHA256:", StringComparison.Ordinal));
		string host = container.Hostname;
		int port = container.GetMappedPublicPort(SSH_PORT);

		ServiceCollection services = new();
		_ = services
			.AddNetTiller(options =>
			{
				options.DeviceType = "linux";
				options.Username = USER;
				options.Password = password;
				options.FileTransferRoot = root;
			})
			.UseSshProtocol(ssh => ssh.HostKeyFingerprints[$"{host}@{port}"] = fingerprint)
			.ConfigureDrivers(static drivers => drivers.AddLinuxDriver());

		ServiceProvider provider = services.BuildServiceProvider();
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(false);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		DeviceTarget target = new(host, port);

		byte[] content = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(1, 2000).Select(static line => $"setting-{line} = value\n")));
		FileTransferRequest upload = new() { Direction = FileTransferDirection.Put, RemotePath = "/tmp/app.conf", Content = content };

		Console.WriteLine("1. Upload from memory. The device hashes the staged file before it takes its place.");
		FileTransferResult put = await client.TransferFileAsync(target, upload, cancellationToken).ConfigureAwait(false);
		Print(put);

		Console.WriteLine("2. The same upload again moves nothing: the destination holds that content.");
		FileTransferResult repeated = await client.TransferFileAsync(target, upload, cancellationToken).ConfigureAwait(false);
		Print(repeated);

		Console.WriteLine("3. Download into the transfer root.");
		FileTransferResult get = await client.TransferFileAsync(
			target,
			new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = "/tmp/app.conf", LocalPath = "app.conf" },
			cancellationToken).ConfigureAwait(false);
		Print(get);

		byte[] downloaded = await File.ReadAllBytesAsync(Path.Combine(root, "app.conf"), cancellationToken).ConfigureAwait(false);
		bool same = downloaded.AsSpan().SequenceEqual(content);
		Console.WriteLine($"Downloaded file equals what was uploaded: {same}");

		return same && put is { Verified: true, Skipped: false } && repeated.Skipped && get.Verified && put.Sha256 == Convert.ToHexString(SHA256.HashData(content));
	}

	private static void Print(FileTransferResult result) =>
		Console.WriteLine($"   bytes={result.BytesTransferred} verified={result.Verified} skipped={result.Skipped} sha256={result.Sha256?[..16]}...");
}
