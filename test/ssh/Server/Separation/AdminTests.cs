// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Launch;
using GoldBull.Ssh.Server.TestKit;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>What administration of a separated server does to the processes of its connections.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AdminTests : IDisposable
{
	// Windows has no command lines to read without more access, so the processes are found by the program they run.
	private readonly SeparationHostCopy? _copy = OperatingSystem.IsWindows() ? new SeparationHostCopy() : null;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _copy?.Dispose();

	/// <summary>TC-OPERATIONS-004: a disconnect ends the process of its connection and no other.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-OPERATIONS-004")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host and the clients own them.")]
	public async Task Disconnect_OneConnection_EndsItsNetworkProcessOnly()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		string marker = Marker();
		await using ServerHost host = await StartAsync(marker);
		await using ClientPeer first = await ConnectAsync(host);
		int[] one = Processes(marker);
		Assert.Single(one);
		await using ClientPeer second = await ConnectAsync(host);
		IReadOnlyList<SshServerConnectionInfo> listed = host.Connections.List();
		Assert.Equal(2, listed.Count);
		string oldest = listed.OrderBy(static entry => entry.Started).First().ConnectionId;

		Assert.True(await host.Connections.DisconnectAsync(oldest, cancellationToken: Token));
		await first.Connection.Closed.WaitAsync(Token);

		Assert.DoesNotContain(one[0], await UntilAsync(marker, 1));
		Assert.False(second.Connection.Closed.IsCompleted);
		Assert.Single(host.Connections.List());
	}

	/// <summary>TC-OPERATIONS-005: a drain ends every process of every connection.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-OPERATIONS-005")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host and the clients own them.")]
	public async Task Drain_TwoConnections_EndsEveryNetworkProcess()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		string marker = Marker();
		await using ServerHost host = await StartAsync(marker);
		await using ClientPeer first = await ConnectAsync(host);
		await using ClientPeer second = await ConnectAsync(host);
		Assert.Equal(2, Processes(marker).Length);
		using CancellationTokenSource deadline = new(TimeSpan.FromMilliseconds(200));

		await ((ISshServerControl)host.Connections).DrainAsync(deadline.Token).WaitAsync(Token);

		await first.Connection.Closed.WaitAsync(Token);
		await second.Connection.Closed.WaitAsync(Token);
		Assert.Empty(await UntilAsync(marker, 0));
		Assert.Empty(host.Connections.List());
	}

	// An argument no process knows marks the network processes of this server among those of other tests.
	private static string Marker() => "--marker=" + Guid.NewGuid().ToString("N");

	private Task<ServerHost> StartAsync(string marker) => ServerHost.StartAsync(Token, builder =>
	{
		builder.Services.Configure<SshServerSeparationOptions>(options =>
			options.Command = new SshNetworkCommand(_copy?.Program ?? Path.Combine(AppContext.BaseDirectory, "GoldBull.Ssh.SeparationHost"), [])
			{
				Suffix = [marker],
			});
		SeparatedTestServers.Separate(builder.Services);
	});

	private static async Task<ClientPeer> ConnectAsync(ServerHost host)
	{
		ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		ISshChannel channel = await client.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Command(TestCommands.WAIT), Token));

		return client;
	}

	private async Task<int[]> UntilAsync(string marker, int count)
	{
		int[] running;

		while ((running = Processes(marker)).Length > count)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(20), Token);
		}

		return running;
	}

	private int[] Processes(string marker) => _copy?.Processes() ??
	[
		.. Directory.GetDirectories("/proc")
			.Where(path => CommandLine(path).Contains(marker, StringComparison.Ordinal))
			.Select(static path => int.Parse(Path.GetFileName(path), CultureInfo.InvariantCulture)),
	];

	private static string CommandLine(string process)
	{
		if (!int.TryParse(Path.GetFileName(process), NumberStyles.None, CultureInfo.InvariantCulture, out _))
		{
			return "";
		}

		try
		{
			return File.ReadAllText(Path.Combine(process, "cmdline"));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// It ended meanwhile, or is another user's.
			return "";
		}
	}
}
