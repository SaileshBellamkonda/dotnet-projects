// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Berth.Builders;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Images;

using IContainer = GoldBull.Berth.Containers.IContainer;

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>An SSH server with the PowerShell subsystem, with a client key and host keys made for the run.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
public sealed class PowerShellSshServerFixture : IAsyncLifetime
{
	private const string IMAGE = "goldbull-it-pwsh-ssh";

	private IContainer? _container;
	private DirectoryInfo? _folder;
	private string? _skipReason;

	/// <summary>Gets the private key of the account <c>deploy</c>.</summary>
	internal string KeyFile => Local("id_client");

	/// <summary>Gets a known hosts file with the key of the server.</summary>
	internal string KnownHosts => Local("known_hosts");

	/// <summary>Gets a known hosts file with another key under the address of the server.</summary>
	internal string WrongKnownHosts => Local("known_hosts_wrong");

	internal IContainer Container => _container ?? Skip();

	internal string Host => Container.Hostname;

	internal int Port => Container.GetMappedPublicPort(22);

	public async ValueTask InitializeAsync()
	{
		if (OperatingSystem.IsWindows())
		{
			_skipReason = "The test writes key files the Unix way.";
			return;
		}

		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync().ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(10));
		// A folder of its own, so that the build sends the Dockerfile only and not the output of the tests
		_folder = Directory.CreateTempSubdirectory("pwsh-ssh-");
		string context = Directory.CreateDirectory(Path.Join(_folder.FullName, "image")).FullName;
		File.Copy(Path.Join(AppContext.BaseDirectory, "PowerShellSsh.Dockerfile"), Path.Join(context, "Dockerfile"));
		// Tagged by the content of the Dockerfile, so that an image of an older one is not taken
		byte[] dockerfile = await File.ReadAllBytesAsync(Path.Join(context, "Dockerfile")).ConfigureAwait(false);
		string tag = Convert.ToHexStringLower(SHA256.HashData(dockerfile))[..12];
		IFutureDockerImage image = new ImageFromDockerfileBuilder()
			.WithName(IMAGE + ":" + tag)
			.WithDockerfileDirectory(context)
			.WithDockerfile("Dockerfile")
			.WithDeleteIfExists(false)
			.WithCleanUp(false)
			.Build();
		await image.CreateAsync(limit.Token).ConfigureAwait(false);

		_container = new ContainerBuilder(image)
			.WithPortBinding(22, assignRandomHostPort: true)
			.WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(22))
			.Build();
		await _container.StartAsync(limit.Token).ConfigureAwait(false);

		_ = await ExecAsync(
			"mkdir -p ~deploy/.ssh && ssh-keygen -q -t ed25519 -N '' -f /tmp/client && cp /tmp/client.pub ~deploy/.ssh/authorized_keys"
			+ " && chown -R deploy:deploy ~deploy/.ssh && chmod 700 ~deploy/.ssh && ssh-keygen -q -t ed25519 -N '' -f /tmp/other",
			limit.Token).ConfigureAwait(false);

		string key = await ExecAsync("cat /tmp/client", limit.Token).ConfigureAwait(false);
		await File.WriteAllTextAsync(KeyFile, key, limit.Token).ConfigureAwait(false);
		File.SetUnixFileMode(KeyFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);

		string address = $"[{Host}]:{Port}";
		string host = await ExecAsync("cat /etc/ssh/ssh_host_*_key.pub", limit.Token).ConfigureAwait(false);
		await File.WriteAllTextAsync(
			KnownHosts, string.Concat(host.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => $"{address} {line}\n")), limit.Token)
			.ConfigureAwait(false);
		string other = await ExecAsync("cat /tmp/other.pub", limit.Token).ConfigureAwait(false);
		await File.WriteAllTextAsync(WrongKnownHosts, $"{address} {other}", limit.Token).ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}

		_folder?.Delete(recursive: true);
	}

	internal async Task<string> ExecAsync(string command, CancellationToken cancellationToken)
	{
		ExecResult result = await Container.ExecAsync(["sh", "-c", command], cancellationToken).ConfigureAwait(false);
		return result.ExitCode == 0 ? result.Stdout : throw new InvalidOperationException($"'{command}' failed: {result.Stderr}");
	}

	private string Local(string name)
		=> _folder is null ? Skip<string>() : Path.Join(_folder.FullName, name);

	private IContainer Skip() => Skip<IContainer>();

	private T Skip<T>()
	{
		Assert.Skip(_skipReason ?? "The SSH server did not start.");
		throw new InvalidOperationException();
	}
}
