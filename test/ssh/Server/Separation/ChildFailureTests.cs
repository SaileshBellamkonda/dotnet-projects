// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// A network process that dies, one that cannot be started and one too many take their own connection with them and
/// nothing else.
/// </summary>
/// <remarks>
/// <para>
/// The network processes are the separation test host. On Linux it is started through a link of the test's own, which a
/// test can point elsewhere after the server has started, and with an argument of the test's own, by which its processes
/// are found. Windows needs a privilege for a link and more access to read a command line, so there the test has a copy
/// of the host of its own, by whose path its processes are found.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
[SupportedOSPlatform("windows")]
public sealed class ChildFailureTests : IDisposable
{
	private const string HOST = "GoldBull.Ssh.SeparationHost";
	private const string USER = "alice";
	private const string COMMAND = "still here";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly string _marker = "--test-" + Guid.NewGuid().ToString("N");
	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("goldbull-ssh-");
	private readonly SeparationHostCopy? _copy = OperatingSystem.IsWindows() ? new SeparationHostCopy() : null;
	private readonly AuditRecorder _audit = new();
	private readonly SshEcdsaPrivateKey _userKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

	public ChildFailureTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(60));

	private CancellationToken Token => _timeout.Token;

	private string Link => _copy?.Program ?? Path.Combine(_folder.FullName, HOST);

	// While this file exists, a network process of the Windows copy says nothing.
	private string Silence => Path.Combine(_folder.FullName, "silence");

	public void Dispose()
	{
		_userKey.Dispose();
		_timeout.Dispose();
		_folder.Delete(recursive: true);
		_copy?.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-051")]
	public async Task KilledProcess_EndsItsConnectionOnly()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsWindows(), "Linux and Windows.");
		await using ServerHost host = await StartAsync();
		await using StoreClient client = Client(host);
		await using ISshConnection first = await ConnectAsync(client);
		int process = Assert.Single(Processes());
		await using ISshConnection second = await ConnectAsync(client);

		// Mid-session: a command of the first connection runs while its network process is killed.
		await using ISshChannel session = await first.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command(TestCommands.WAIT), Token));
		TestCommands.Program program = Assert.Single(host.Commands.Started);
		using (Process killed = Process.GetProcessById(process))
		{
			killed.Kill();
		}

		await first.Closed.WaitAsync(Token);
		await program.Disposed.WaitAsync(Token);

		Assert.Equal(COMMAND, await RunAsync(second));
		SshAuditEvent ended = await RecordedAsync("network-process-ended");
		Assert.Equal(SshAuditOutcome.Failure, ended.Outcome);
		// Linux: 128 and the number of the signal. Windows: the code that Process.Kill ends a process with.
		Assert.Equal(OperatingSystem.IsWindows() ? "-1" : "137", ended.Properties["exit"]);
		Assert.Single(_audit.Events, static entry => entry.Action == "network-process-ended");
	}

	// A connection that ends by the client leaving is no crash.
	[Fact]
	[Trait("Case", "TC-SEPARATION-052")]
	public async Task ClientThatLeaves_IsNoAbnormalEnd()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsWindows(), "Linux and Windows.");
		await using ServerHost host = await StartAsync();
		await using StoreClient client = Client(host);
		ISshConnection connection = await ConnectAsync(client);
		Assert.Equal(COMMAND, await RunAsync(connection));

		await connection.DisposeAsync();

		_ = await RecordedAsync(entry => entry.Type == SshAuditEventTypes.DISCONNECT);
		Assert.DoesNotContain(_audit.Events, static entry => entry.Action == "network-process-ended");
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-053")]
	public async Task ProcessThatCannotStart_ClosesTheConnectionOnly()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsWindows(), "Linux and Windows.");
		await using ServerHost host = await StartAsync();
		await using StoreClient client = Client(host);
		File.Delete(Link);

		await Assert.ThrowsAnyAsync<Exception>(async () => await ConnectAsync(client));

		SshAuditEvent failed = await RecordedAsync("network-process-failed");
		Assert.Equal(SshAuditOutcome.Failure, failed.Outcome);
		Restore();
		await using ISshConnection connection = await ConnectAsync(client);
		Assert.Equal(COMMAND, await RunAsync(connection));
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-054")]
	public async Task ProcessThatSaysNothing_IsEndedAfterTheStartTime()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsWindows(), "Linux and Windows.");
		await using ServerHost host = await StartAsync(options => options.StartTimeout = TimeSpan.FromSeconds(10));
		await using StoreClient client = Client(host);
		if (OperatingSystem.IsWindows())
		{
			await File.WriteAllTextAsync(Silence, "", Token);
		}
		else
		{
			string silent = Path.Combine(_folder.FullName, "silent");
			await File.WriteAllTextAsync(silent, "#!/bin/sh\nexec sleep 60\n", Token);
			File.SetUnixFileMode(silent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			PointAt(silent);
		}

		await Assert.ThrowsAnyAsync<Exception>(async () => await ConnectAsync(client));

		_ = await RecordedAsync("network-process-failed");
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-055")]
	public async Task ProcessOverTheLimit_IsNotStarted()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsWindows(), "Linux and Windows.");
		await using ServerHost host = await StartAsync(options => options.MaximumProcesses = 1);
		await using StoreClient client = Client(host);
		ISshConnection first = await ConnectAsync(client);

		await Assert.ThrowsAnyAsync<Exception>(async () => await ConnectAsync(client));

		Assert.Single(Processes());
		SshAuditEvent refused = await RecordedAsync(static entry => entry.DisconnectReason == SshDisconnectReason.TooManyConnections);
		Assert.Equal(SshAuditEventTypes.DISCONNECT, refused.Type);
		Assert.Equal(COMMAND, await RunAsync(first));
		await first.DisposeAsync();

		// The place is free once the process of the first connection is reaped, which is before it leaves the list.
		while (host.Connections.List().Count != 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(20), Token);
		}

		await using ISshConnection next = await ConnectAsync(client);
		Assert.Equal(COMMAND, await RunAsync(next));
	}

	private async Task<ServerHost> StartAsync(Action<SshServerSeparationOptions>? configure = null)
	{
		if (!OperatingSystem.IsWindows())
		{
			Restore();
		}

		MemoryKeyStore authorized = new MemoryKeyStore().With(USER, _userKey.PublicKey);

		return await ServerHost.StartAsync(Token, builder =>
		{
			builder.WithKeys(authorized);
			_ = builder.Services.Configure<SshServerOptions>(static options => options.PumpInProcessCarriers = true);
			builder.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "test", _audit));
			_ = builder.Services.Configure<SshServerSeparationOptions>(options =>
			{
				options.Enabled = true;
				options.KeepsIdentity = true;
				options.Command = new SshNetworkCommand(Link, [])
				{
					Suffix = OperatingSystem.IsWindows() ? [_marker, SeparationHostCopy.SILENT_WHILE + Silence] : [_marker],
				};
				configure?.Invoke(options);
			});
		});
	}

	// Makes the program the server starts the test host again.
	private void Restore()
	{
		if (_copy is not null)
		{
			_copy.Restore();
		}
		else
		{
			PointAt(Path.Combine(AppContext.BaseDirectory, HOST));
		}
	}

	private void PointAt(string target)
	{
		File.Delete(Link);
		_ = File.CreateSymbolicLink(Link, target);
	}

	private static StoreClient Client(ServerHost host) => new(
		host.Listener,
		new MemoryKnownHosts(new SshKnownHost { HostName = "server.example", Port = 22, Kind = SshKnownHostKind.Trusted, Key = host.HostKey }));

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The signer owns the key it is given.")]
	private ValueTask<ISshConnection> ConnectAsync(StoreClient client) =>
		client.ConnectAsync(USER, new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(_userKey)] }, Token);

	// The test command writes its command line back and ends.
	private async Task<string> RunAsync(ISshConnection connection)
	{
		await using ISshChannel session = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command(COMMAND), Token));
		using MemoryStream output = new();
		await session.Stream.CopyToAsync(output, Token);

		return Encoding.UTF8.GetString(output.ToArray());
	}

	// The processes that were started with this test's argument, or from this test's copy.
	private List<int> Processes()
	{
		if (_copy is not null)
		{
			return [.. _copy.Processes()];
		}

		List<int> found = [];

		foreach (string directory in Directory.EnumerateDirectories("/proc"))
		{
			if (int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out int process)
				&& Arguments(directory).Contains(_marker))
			{
				found.Add(process);
			}
		}

		return found;
	}

	private static string[] Arguments(string directory)
	{
		try
		{
			return File.ReadAllText(Path.Combine(directory, "cmdline")).Split('\0');
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A process that has ended meanwhile, or one of another account.
			return [];
		}
	}

	private Task<SshAuditEvent> RecordedAsync(string action) => RecordedAsync(entry => entry.Action == action);

	// The record of an end comes after the client has seen it.
	private async Task<SshAuditEvent> RecordedAsync(Func<SshAuditEvent, bool> wanted)
	{
		while (true)
		{
			if (_audit.Events.FirstOrDefault(wanted) is { } found)
			{
				return found;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(20), Token);
		}
	}
}
