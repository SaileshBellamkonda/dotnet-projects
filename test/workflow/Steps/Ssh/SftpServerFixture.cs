// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

using DotNet.Testcontainers.Configurations;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>Starts one OpenSSH server in a container, with the files and links the tests of a class read.</summary>
/// <remarks>Without a Docker engine nothing starts and every test that asks for the server skips; with one, a failure to start fails the tests.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
public sealed class SftpServerFixture : IAsyncLifetime
{
	// OpenSSH 10.3p1 as LinuxServer.io packages it (the image files are GPL-3.0-only, OpenSSH has a BSD-style licence), pinned by
	// digest, the same image as the SSH interop tests. The image is run, never redistributed.
	private const string IMAGE = "lscr.io/linuxserver/openssh-server:10.3_p1-r1-ls237@sha256:946fa26105e0ec212fdf821b9ddc59aab65f2c2d07c02b25ff0f5001fc332ff0";

	private const int PORT = 2222;

	internal const string USER = "sftp";

	// What the tests read, below the home folder of the user. The links lead to files and folders inside and beside the listed
	// one, to nothing, below nothing, to themselves and back to the folder that holds them.
	private const string CONTENT = """
		set -e
		cd /config
		mkdir -p tree/data/sub/deeper tree/outside tree/many tree/links
		printf abc > tree/data/a.csv
		printf hello > tree/data/sub/b.txt
		printf x > tree/data/sub/deeper/c.csv
		printf secret > tree/outside/secret.txt
		ln -s ../outside tree/data/to-outside
		ln -s a.csv tree/data/to-file
		ln -s nowhere tree/data/dangling
		ln -s . tree/data/sub/loop
		for i in $(seq 1 300); do : > tree/many/f$i; done
		ln -s ../outside/secret.txt tree/links/file
		ln -s ../outside tree/links/folder
		ln -s no-folder/nothing tree/links/broken
		ln -s circle tree/links/circle
		chown -R sftp tree
		""";

	private IContainer? _container;
	private string? _skipReason;
	private string? _fingerprint;

	/// <summary>Gets the password of <see cref="USER"/>, made for this run.</summary>
	internal string Password { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync().ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		_container = new ContainerBuilder(IMAGE)
			.WithEnvironment("USER_NAME", USER)
			.WithEnvironment("PASSWORD_ACCESS", "true")
			.WithEnvironment("USER_PASSWORD", Password)
			.WithPortBinding(PORT, assignRandomHostPort: true)
			.WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new Answers(), static strategy => strategy.WithTimeout(TimeSpan.FromMinutes(1))))
			.Build();
		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(5));
		await _container.StartAsync(limit.Token).ConfigureAwait(false);

		ExecResult written = await _container.ExecAsync(["sh", "-c", CONTENT.ReplaceLineEndings("\n")], limit.Token).ConfigureAwait(false);
		if (written.ExitCode != 0)
		{
			throw new InvalidOperationException("The files of the tests were not written: " + written.Stderr);
		}

		// The image makes its host keys at the first start, so the fingerprint is read from this container
		string key = Encoding.ASCII.GetString(await _container.ReadFileAsync("/config/ssh_host_keys/ssh_host_ed25519_key.pub", limit.Token).ConfigureAwait(false));
		_fingerprint = Convert.ToBase64String(SHA256.HashData(Convert.FromBase64String(key.Split(' ')[1])));
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>Runs a shell script below the home folder of the user, or skips the calling test when no Docker engine answers.</summary>
	internal async Task<string> RunAsync(string script, CancellationToken cancellationToken)
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		ExecResult result = await _container!.ExecAsync(["sh", "-c", "cd /config && " + script.ReplaceLineEndings("\n")], cancellationToken).ConfigureAwait(false);
		Assert.True(result.ExitCode == 0, result.Stderr);
		return result.Stdout.Trim();
	}

	/// <summary>Builds options that reach the server and trust only its host key, or skips the calling test when no Docker engine answers.</summary>
	internal SshOptions RequireOptions()
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		SshOptions options = new()
		{
			Host = _container!.Hostname,
			Port = _container.GetMappedPublicPort(PORT),
			Username = USER,
			Password = Password,
		};
		options.HostKeyFingerprints[options.Host] = _fingerprint!;
		return options;
	}

	// The published port can be open before the server behind it answers
	private sealed class Answers : IWaitUntil
	{
		public async Task<bool> UntilAsync(IContainer container)
		{
			using CancellationTokenSource limit = new(TimeSpan.FromSeconds(5));
			try
			{
				using TcpClient client = new();
				await client.ConnectAsync(container.Hostname, container.GetMappedPublicPort(PORT), limit.Token).ConfigureAwait(false);
				using StreamReader reader = new(client.GetStream(), Encoding.ASCII);
				return await reader.ReadLineAsync(limit.Token).ConfigureAwait(false) is { } line && line.StartsWith("SSH-", StringComparison.Ordinal);
			}
			catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException)
			{
				return false;
			}
		}
	}
}
