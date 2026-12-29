// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Root;

/// <summary>A network process has nothing of the server or of another connection, and cannot get it.</summary>
/// <remarks>
/// <para>Looking at the descriptors of a process that is not dumpable needs root with CAP_SYS_PTRACE (ptrace(2)).</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
public sealed class ProcessIsolationTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-SEPARATION-074: a network process inherits its channel and its client and nothing else.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-074")]
	public async Task ProcessIsolation_Descriptors_AreItsOwn()
	{
		RootSupport.SkipUnlessRoot();
		using Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		listener.Listen();
		using Socket firstPeer = await ConnectAsync(listener);
		using Socket firstClient = await listener.AcceptAsync(Token);
		using Socket secondPeer = await ConnectAsync(listener);
		using Socket secondClient = await listener.AcceptAsync(Token);

		// What the server holds without close-on-exec must not reach either process.
		string secret = Path.Combine(AppContext.BaseDirectory, "secret-" + Guid.NewGuid().ToString("N"));
		using SafeFileHandle held = File.OpenHandle(secret, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Inheritable);

		try
		{
			await using SshNetworkProcess first = await RootSupport.StartNetworkProcessAsync(firstClient, Token);
			await using SshNetworkProcess second = await RootSupport.StartNetworkProcessAsync(secondClient, Token);

			Dictionary<int, string> mine = Descriptors(Environment.ProcessId);
			Dictionary<int, string> ofFirst = Descriptors(first.Id);
			Dictionary<int, string> ofSecond = Descriptors(second.Id);

			Assert.DoesNotContain(secret, ofFirst.Values);
			Assert.DoesNotContain(secret, ofSecond.Values);
			Assert.All([0, 1, 2], number => Assert.Equal("/dev/null", ofFirst[number]));

			// Sockets and pipes are named by their inode: the one thing shared with the server is the client's socket.
			Assert.Equal([ofFirst[4]], Endpoints(ofFirst).Intersect(Endpoints(mine)));
			Assert.Equal([ofSecond[4]], Endpoints(ofSecond).Intersect(Endpoints(mine)));
			Assert.Empty(Endpoints(ofFirst).Intersect(Endpoints(ofSecond)));
		}
		finally
		{
			File.Delete(secret);
		}
	}

	/// <summary>TC-SEPARATION-075: the service account cannot look into a network process, and can still signal it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-SEPARATION-075")]
	public async Task ProcessIsolation_SameAccount_CannotReadButCanSignal()
	{
		RootSupport.SkipUnlessRoot();
		await using SshNetworkProcess process = await RootSupport.StartNetworkProcessAsync(client: null, Token);
		using Process ordinary = Process.Start("setpriv", [.. AsService(), "sleep", "60"]);

		try
		{
			// The control: a process of the same account that is dumpable is open to it, once it runs as that account.
			Stopwatch waited = Stopwatch.StartNew();

			while (await LookAsync("environ", ordinary.Id) != 0 && waited.Elapsed < TimeSpan.FromSeconds(10))
			{
				await Task.Delay(50, Token);
			}

			Assert.Equal(0, await LookAsync("environ", ordinary.Id));
			Assert.Equal(0, await LookAsync("fd/0", ordinary.Id));

			// Both ask for the access that reading memory and ptrace(2) ask for (proc(5), ptrace(2) "access mode checking").
			Assert.NotEqual(0, await LookAsync("environ", process.Id));
			Assert.NotEqual(0, await LookAsync("fd/0", process.Id));
			Assert.NotEqual(0, await LookAsync("mem", process.Id));

			// An accepted limit: kill(2) needs no more than the same user, so one network process can end another.
			Assert.Equal(0, await RootSupport.RunAsync("setpriv", [.. AsService(), "sh", "-c", $"kill -0 {process.Id}"], Token));
		}
		finally
		{
			ordinary.Kill();
			await ordinary.WaitForExitAsync(Token);
		}
	}

	private static string[] AsService() =>
		["--reuid=" + RootSupport.SERVICE_ACCOUNT, "--regid=" + RootSupport.SERVICE_ACCOUNT, "--clear-groups", "--"];

	// Opens a file of /proc as the service account, without reading it.
	private static Task<int> LookAsync(string file, int process) => RootSupport.RunAsync(
		"setpriv",
		[.. AsService(), "sh", "-c", string.Create(CultureInfo.InvariantCulture, $"exec 9< /proc/{process}/{file}")],
		Token);

	private static async Task<Socket> ConnectAsync(Socket listener)
	{
		Socket peer = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		await peer.ConnectAsync(listener.LocalEndPoint!, Token);

		return peer;
	}

	private static IEnumerable<string> Endpoints(Dictionary<int, string> descriptors) => descriptors.Values
		.Where(static target => target.StartsWith("socket:", StringComparison.Ordinal) || target.StartsWith("pipe:", StringComparison.Ordinal))
		.Distinct(StringComparer.Ordinal);

	private static Dictionary<int, string> Descriptors(int process)
	{
		Dictionary<int, string> descriptors = [];

		foreach (string link in Directory.GetFileSystemEntries($"/proc/{process}/fd"))
		{
			// One that was closed meanwhile has no target.
			if (new FileInfo(link).LinkTarget is { } target)
			{
				descriptors[int.Parse(Path.GetFileName(link), CultureInfo.InvariantCulture)] = target;
			}
		}

		return descriptors;
	}
}
