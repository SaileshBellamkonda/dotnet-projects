// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Resume;
using GoldBull.Ssh.Server.Features;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>What the drain of a server with accounts leaves of its connections.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(nameof(KeyHomes))]
public sealed class DrainTests
{
	// Ignores the hang-up, so that only a kill ends it, and names itself and the process of the account.
	private const string LASTING = "sh -c 'trap \"\" HUP TERM; exec sleep 300' >/dev/null 2>&1 & echo $! $PPID\n";

	/// <summary>TC-OPERATIONS-006: a drain ends every process of a live and of a held connection.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-OPERATIONS-006")]
	public async Task Drain_LiveAndHeldConnections_LeavesNoProcess()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		await using LoginServer server = await LoginServer.StartAsync(
			more: static builder =>
			{
				_ = builder.UseTerminalHandler("test");
				_ = builder.AddSessionResumeServer("test", static options => options.HeldSessionLifetime = TimeSpan.FromMinutes(5));
			},
			childOptions: ["--resume"]);

		ISshConnection connection = await UserSessions.LoginAsync(server);
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: token);
		await using ISshRemoteProgram live = await new SshSessionClient().StartShellAsync(channel, cancellationToken: token);
		int[] first = await StartAsync(live.Channel.Stream);

		await using ISshResumableSession session = await server.ResumableShellAsync(PamSessions.USER, PamSessions.PASSWORD);
		int[] second = await StartAsync(session.Stream);
		int[] ids = [.. first, .. second];
		Assert.All(ids, static id => Assert.True(Running(id)));

		// Only the resumable connection is held; the other has no session that could be.
		server.Cut();
		await server.StopAsync();

		using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(token);
		bound.CancelAfter(TimeSpan.FromSeconds(60));

		while (ids.Any(Running))
		{
			await Task.Delay(50, bound.Token);
		}
	}

	private static async Task<int[]> StartAsync(Stream shell)
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		await shell.WriteAsync(Encoding.UTF8.GetBytes(LASTING), token);
		await shell.FlushAsync(token);
		using StreamReader reader = new(shell, Encoding.UTF8, leaveOpen: true);
		string? line = await reader.ReadLineAsync(token).AsTask().WaitAsync(TimeSpan.FromSeconds(60));
		Assert.NotNull(line);

		return [.. line.Split(' ').Select(static id => int.Parse(id, CultureInfo.InvariantCulture))];
	}

	private static bool Running(int id) => Directory.Exists("/proc/" + id.ToString(CultureInfo.InvariantCulture));
}
