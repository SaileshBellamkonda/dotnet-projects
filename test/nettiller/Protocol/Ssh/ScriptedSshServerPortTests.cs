// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.ContainerLab.Testing;
using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// How the scripted SSH server of the test kit finds the port it listens on: it asks the operating system for a free loopback port with a throwaway listener, releases it and starts on it, retries a bounded number of times when the
/// start fails, and claims the ports that servers hold, in a set of the process and with a locked file for other processes, so that two servers never take the same one. No test here needs an SSH client: a raw TCP connection reads the banner the server sends first.
/// </summary>
/// <remarks>
/// A port that another socket holds is made with a plain listening socket, which refuses every later bind of the same port; the free ports the tests hand to a server are probed the way the server probes them. The candidates a server tries
/// are supplied by the test, so that every outcome is reproduced without depending on what else listens on the machine.
/// </remarks>
public sealed class ScriptedSshServerPortTests
{
	// GoldBull.Ssh.Server greets with its own version, which the version of its transport assembly names.
	private static readonly string BANNER = InProcessSshHost.Identification;

	// The candidates of these tests lie below the ephemeral ports of Linux and Windows. The system never offers such a port to a server that asks for a free one, so no server of another test takes a candidate between its choice and its use.
	private const int FIRST_CANDIDATE = 20000;

	private const int CANDIDATES = 10000;

	private static int _chosen = Environment.ProcessId % CANDIDATES;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static ScriptedDevice NoShell() => throw new NotSupportedException("These tests open no shell.");

	private static Task<ScriptedSshServer> ConstructAsync(Func<int> probe, CancellationToken cancellationToken = default) => ScriptedSshServer.StartAsync(NoShell, null, probe, cancellationToken);

	// A candidate port on which nothing listens, another one at each call.
	private static int FreePort()
	{
		for (int attempt = 0; attempt < CANDIDATES; attempt++)
		{
			int port = FIRST_CANDIDATE + (Interlocked.Increment(ref _chosen) % CANDIDATES);
			try
			{
				using TcpListener probe = new(IPAddress.Loopback, port);
				probe.Start();
				return port;
			}
			catch (SocketException)
			{
				// Something else on this computer holds the port.
			}
		}

		throw new InvalidOperationException("No candidate port is free.");
	}

	private static async Task<string> ReadBannerAsync(int port, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(TimeSpan.FromSeconds(20));
		using TcpClient client = new();
		await client.ConnectAsync(IPAddress.Loopback, port, deadline.Token);
		byte[] buffer = new byte[64];
		int read = await client.GetStream().ReadAsync(buffer, deadline.Token);

		return Encoding.ASCII.GetString(buffer, 0, read).TrimEnd('\r', '\n');
	}

	private static async Task AssertNothingListensAsync(int port)
	{
		using TcpClient client = new();
		SocketException refused = await Assert.ThrowsAsync<SocketException>(async () => await client.ConnectAsync(IPAddress.Loopback, port, Ct));
		Assert.Equal(SocketError.ConnectionRefused, refused.SocketErrorCode);
	}

	/// <summary>
	/// Verifies that a server asked for no particular port listens on a loopback port that the operating system chose and that a client reaching that port is greeted with the banner of the server: nothing here reads a private field of
	/// the SSH library to learn the port.
	/// </summary>
	[Fact]
	public async Task Server_WithTheDefaultProbe_ListensOnItsPortAndGreetsWithItsBanner()
	{
		// Arrange
		await using ScriptedSshServer server = await ScriptedSshServer.StartAsync(NoShell, cancellationToken: Ct);

		// Act
		string banner = await ReadBannerAsync(server.Port, Ct);

		// Assert
		Assert.InRange(server.Port, 1, 65535);
		Assert.Equal(BANNER, banner);
		Assert.Equal($"127.0.0.1:{server.Port}", server.Endpoint);
	}

	/// <summary>
	/// Verifies that a server starts on the first port its probe offers when that port is free, and asks the probe once.
	/// </summary>
	[Fact]
	public async Task Server_WhenTheFirstCandidateIsFree_ListensOnItAfterOneProbe()
	{
		// Arrange
		int free = FreePort();
		Queue<int> offered = new([free]);
		int probes = 0;

		// Act
		await using ScriptedSshServer server = await ConstructAsync(() =>
		{
			probes++;
			return offered.Dequeue();
		}, Ct);
		string banner = await ReadBannerAsync(free, Ct);

		// Assert
		Assert.Equal(free, server.Port);
		Assert.Equal(1, probes);
		Assert.Equal(BANNER, banner);
	}

	/// <summary>
	/// Verifies that a candidate port that another socket holds does not fail the start: the server takes a fresh server instance and the next candidate, and the number of probes is the number of candidates it needed.
	/// </summary>
	/// <param name="occupied">How many of the first candidates another socket holds.</param>
	/// <param name="expectedProbes">The probes the server needs: one per occupied candidate and one for the free port.</param>
	[Theory]
	[InlineData(1, 2)]
	[InlineData(2, 3)]
	[InlineData(4, 5)]
	public async Task Server_WhenTheFirstCandidatesAreOccupied_ListensOnTheNextOne(int occupied, int expectedProbes)
	{
		// Arrange
		using HeldPorts held = new();
		List<int> candidates = [.. Enumerable.Range(0, occupied).Select(_ => held.Hold())];
		int free = FreePort();
		candidates.Add(free);
		Queue<int> offered = new(candidates);
		int probes = 0;

		// Act
		await using ScriptedSshServer server = await ConstructAsync(() =>
		{
			probes++;
			return offered.Dequeue();
		}, Ct);
		string banner = await ReadBannerAsync(free, Ct);

		// Assert
		Assert.Equal(free, server.Port);
		Assert.Equal(expectedProbes, probes);
		Assert.Equal(BANNER, banner);
	}

	/// <summary>
	/// Verifies that a port the closed-port helper holds (bound, never listening) does not fail the start either: the server cannot start on it, takes a fresh server instance and the next candidate. A probe of the server that is
	/// offered such a port, because the helper reserved it in the moment between the probe and the start, therefore ends in a retry and not in a failed test.
	/// </summary>
	[Fact]
	public async Task Server_WhenTheFirstCandidateIsAPortOfTheClosedPortHelper_ListensOnTheNextOne()
	{
		// Arrange
		int closed = ClosedPorts.Reserve();
		int free = FreePort();
		Queue<int> offered = new([closed, free]);
		int probes = 0;

		// Act
		await using ScriptedSshServer server = await ConstructAsync(() =>
		{
			probes++;
			return offered.Dequeue();
		}, Ct);
		string banner = await ReadBannerAsync(free, Ct);

		// Assert
		Assert.Equal(free, server.Port);
		Assert.Equal(2, probes);
		Assert.Equal(BANNER, banner);
	}

	/// <summary>
	/// Verifies that the retry is bounded: when every candidate is held the start ends after exactly five attempts with the exception of the last one (address in use), and a sixth candidate that is free is never tried.
	/// </summary>
	[Fact]
	public async Task Server_WhenEveryCandidateIsOccupied_ThrowsTheLastSocketExceptionAfterFiveAttempts()
	{
		// Arrange
		using HeldPorts held = new();
		List<int> candidates = [.. Enumerable.Range(0, 5).Select(_ => held.Hold()), FreePort()];
		Queue<int> offered = new(candidates);
		int probes = 0;

		// Act
		SocketException failure = await Assert.ThrowsAsync<SocketException>(() => ConstructAsync(() =>
		{
			probes++;
			return offered.Dequeue();
		}, Ct));

		// Assert
		Assert.Equal(SocketError.AddressAlreadyInUse, failure.SocketErrorCode);
		Assert.Equal(5, probes);
	}

	/// <summary>
	/// Verifies that only a failure to bind is retried: a start that fails for another reason (a port number no listener accepts) reaches the caller at once, after one probe, although a further candidate is on offer.
	/// </summary>
	[Fact]
	public async Task Server_WhenTheStartFailsForAnotherReason_DoesNotRetry()
	{
		// Arrange
		Queue<int> offered = new([70000, FreePort()]);
		int probes = 0;

		// Act
		_ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ConstructAsync(() =>
		{
			probes++;
			return offered.Dequeue();
		}, Ct));

		// Assert
		Assert.Equal(1, probes);
	}

	/// <summary>
	/// Verifies that a failed start leaves nothing behind: after the five attempts of a start that failed, no listener remains on any of the candidate ports once their holders are gone, and the same ports can be handed to a
	/// server again (the failed attempts gave their ports back).
	/// </summary>
	[Fact]
	public async Task Server_AfterAFailedStart_LeavesNoListenerAndReleasesTheCandidatePorts()
	{
		// Arrange
		HeldPorts held = new();
		List<int> candidates = [.. Enumerable.Range(0, 5).Select(_ => held.Hold())];
		Queue<int> failing = new(candidates);
		await Assert.ThrowsAsync<SocketException>(() => ConstructAsync(failing.Dequeue, Ct));
		held.Dispose();

		// Act
		foreach (int candidate in candidates)
		{
			await AssertNothingListensAsync(candidate);
		}

		await using ScriptedSshServer again = await ConstructAsync(new Queue<int>([candidates[0], FreePort()]).Dequeue, Ct);

		// Assert
		Assert.Equal(candidates[0], again.Port);
		Assert.Equal(BANNER, await ReadBannerAsync(again.Port, Ct));
	}

	/// <summary>
	/// Verifies that a port a running server holds is not handed to a second server of the process: the probe offers the same port again, the server rejects it without trying to start on it and takes the next candidate. (Two servers of the
	/// SSH library can bind one port without an error, so without the set the second one would share the port silently.)
	/// </summary>
	[Fact]
	public async Task Server_WhenTheProbeOffersThePortOfARunningServer_TakesTheNextCandidate()
	{
		// Arrange
		int first = FreePort();
		int second = FreePort();
		await using ScriptedSshServer running = await ConstructAsync(new Queue<int>([first]).Dequeue, Ct);
		Queue<int> offered = new([first, second]);
		int probes = 0;

		// Act
		await using ScriptedSshServer other = await ConstructAsync(() =>
		{
			probes++;
			return offered.Dequeue();
		}, Ct);
		string banner = await ReadBannerAsync(second, Ct);

		// Assert
		Assert.Equal(first, running.Port);
		Assert.Equal(second, other.Port);
		Assert.Equal(2, probes);
		Assert.Equal(BANNER, banner);
	}

	/// <summary>
	/// Verifies that disposing a server gives its port back: a server started afterwards can take the same port, and nothing listens on it between the two.
	/// </summary>
	[Fact]
	public async Task Dispose_ReleasesThePortSoThatItCanBeHandedOutAgain()
	{
		// Arrange
		int port = FreePort();
		int spare = FreePort();
		ScriptedSshServer first = await ConstructAsync(new Queue<int>([port]).Dequeue, Ct);
		await first.DisposeAsync();
		await AssertNothingListensAsync(port);

		// Act
		await using ScriptedSshServer again = await ConstructAsync(new Queue<int>([port, spare]).Dequeue, Ct);

		// Assert
		Assert.Equal(port, again.Port);
		Assert.Equal(BANNER, await ReadBannerAsync(port, Ct));
	}

	/// <summary>
	/// Verifies that servers started at the same moment get different ports even when the probe offers the same free port to all of them: one server wins the port and the others reject it and probe again.
	/// </summary>
	[Fact]
	public async Task Servers_StartedTogetherWhileTheProbeOffersOnePort_GetDifferentPorts()
	{
		// Arrange
		const int SERVERS = 4;
		int shared = FreePort();
		int calls = 0;
		int Probe() => Interlocked.Increment(ref calls) <= SERVERS ? shared : FreePort();

		// Act
		ScriptedSshServer[] servers = await Task.WhenAll(Enumerable.Range(0, SERVERS).Select(_ => Task.Run(() => ConstructAsync(Probe, Ct), Ct)));
		try
		{
			int[] ports = [.. servers.Select(static server => server.Port)];

			// Assert
			Assert.Equal(SERVERS, ports.Distinct().Count());
			Assert.Single(ports, shared);
		}
		finally
		{
			foreach (ScriptedSshServer server in servers)
			{
				await server.DisposeAsync();
			}
		}
	}

	/// <summary>
	/// Verifies that a port whose claim another holder has locked, as a server of another test process does, is not taken: the server rejects it without trying to start on it and takes the next candidate. (A second server of the SSH
	/// library would bind the port without an error and take part of the connections of the first, with its own host key.)
	/// </summary>
	[Fact]
	public async Task Server_WhenAnotherHolderHasTheClaimOfAPort_TakesTheNextCandidate()
	{
		// Arrange
		int claimed = FreePort();
		int free = FreePort();
		Directory.CreateDirectory(Path.GetDirectoryName(ScriptedSshServer.PortClaimPath(claimed))!);
		using FileStream other = new(ScriptedSshServer.PortClaimPath(claimed), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
		Queue<int> offered = new([claimed, free]);

		// Act
		await using ScriptedSshServer server = await ConstructAsync(offered.Dequeue, Ct);

		// Assert
		Assert.Equal(free, server.Port);
		Assert.Equal(BANNER, await ReadBannerAsync(free, Ct));
		await AssertNothingListensAsync(claimed);
	}

	/// <summary>
	/// Verifies that a running server keeps the claim of its port locked, so that another process cannot take it, and that disposing the server unlocks it.
	/// </summary>
	[Fact]
	public async Task Server_LocksTheClaimOfItsPortUntilItIsDisposed()
	{
		// Arrange
		ScriptedSshServer server = await ScriptedSshServer.StartAsync(NoShell, cancellationToken: Ct);
		string path = ScriptedSshServer.PortClaimPath(server.Port);

		// Act
		Exception? whileRunning = Record.Exception(() => new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None).Dispose());
		await server.DisposeAsync();
		Exception? afterDisposal = Record.Exception(() => new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None).Dispose());

		// Assert
		Assert.IsType<IOException>(whileRunning);
		Assert.Null(afterDisposal);
	}

	/// <summary>
	/// Verifies that the search for a port that no server of the process holds is bounded too: a probe that keeps offering the port of a running server ends the constructor after twenty probes with an invalid-operation exception, and no
	/// attempt to start on that port is made.
	/// </summary>
	[Fact]
	public async Task Server_WhenTheProbeKeepsOfferingAPortThatIsHeld_GivesUpAfterTwentyProbes()
	{
		// Arrange
		int held = FreePort();
		await using ScriptedSshServer running = await ConstructAsync(new Queue<int>([held]).Dequeue, Ct);
		int probes = 0;

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(() => ConstructAsync(() =>
		{
			probes++;
			return held;
		}, Ct));

		// Assert
		Assert.Equal(20, probes);
		Assert.Equal(held, running.Port);
		Assert.Contains("20", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Plain listening sockets, each bound to a loopback port the operating system chose: no other listener can bind a port while one of them holds it.</summary>
	private sealed class HeldPorts : IDisposable
	{
		private readonly List<Socket> _sockets = [];

		public int Hold()
		{
			Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
			_sockets.Add(socket);
			int port = FreePort();
			socket.Bind(new IPEndPoint(IPAddress.Loopback, port));
			socket.Listen(1);

			return port;
		}

		public void Dispose()
		{
			foreach (Socket socket in _sockets)
			{
				socket.Dispose();
			}

			_sockets.Clear();
		}
	}
}
