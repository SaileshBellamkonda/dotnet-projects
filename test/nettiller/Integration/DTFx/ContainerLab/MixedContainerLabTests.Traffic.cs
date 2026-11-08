// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <content>A traffic check across the whole line (<c>h1</c>, SR Linux, FRR, <c>h2</c>) with static routes pushed by NetTiller.</content>
public sealed partial class MixedContainerLabTests
{
	private const string PING_ERROR_PATTERN = @"100% packet loss|unreachable";

	private const string SRL_NEXT_HOP_GROUP = "nt-m4-via-frr";

	/// <summary>
	/// The TTL of an echo reply that crossed the line: BusyBox's initial TTL (64) less the two routers (FRR and SR Linux) the reply passes on its way from <c>h2</c> back to <c>h1</c>. A reachability check alone
	/// proves nothing in this environment: Rancher Desktop's network proxy answers an echo request to ANY address that leaves the machine through the management default route, with a TTL of 63, so a ping from
	/// <c>h1</c> to <c>h2</c> "succeeds" with no route at all. A reply is accepted as having come through the lab only when it carries this TTL.
	/// </summary>
	private const int LINE_REPLY_TTL = 62;

	private static readonly Regex _pingReceived = new(@"(?<received>\d+) packets received", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	private static readonly Regex _replyTtl = new(@"bytes from \S+: seq=\d+ ttl=(?<ttl>\d+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	#region Traffic across the line

	/// <summary>
	/// The static routes are what carries the traffic. With only the addressing the class setup left, a ping from <c>h1</c> to <c>h2</c> does not go through SR Linux and FRR (see <see cref="LINE_REPLY_TTL"/>: in
	/// this environment the ping may still get an answer, from the machine's network proxy, and the TTL of the reply tells the two apart); four <c>Config/Push</c> runs that start together then give every hop its route (SR Linux
	/// and FRR, which also needs IP forwarding switched on in its kernel because the image ships it off, and the two hosts) and the same ping, run as a <c>Device/RunCommands</c> with an error pattern, is answered through
	/// the two routers; four removals take the routes out again, the replies stop coming through the line, and every device's configuration is what it was before the test.
	/// </summary>
	[Fact]
	public async Task Traffic_StaticRoutesOnEveryHop_LetHostOnePingHostTwoAndTheirRemovalStopsIt()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, cancellationToken: cancellationToken);
		DeviceTargetV2 source = MixedLab.Target(lab, MixedLab.H1);
		string destination = MixedLinks.End(labFixture, "LINK3", MixedLab.H2).Address;
		StaticRoutes routes = await StaticRoutes.CaptureAsync(lab, labFixture, cancellationToken);
		bool completed = false;

		try
		{
			// Act
			DeviceRunResultV2 without = await PingAsync(host, source, destination, cancellationToken);
			Stopwatch stopwatch = Stopwatch.StartNew();
			IReadOnlyList<BgpRun> applied = await PushConcurrentlyAsync(host, routes.Pushes(lab, remove: false), cancellationToken);
			TimeSpan applyDuration = stopwatch.Elapsed;
			DeviceRunResultV2 with = await PingAsync(host, source, destination, cancellationToken);
			stopwatch.Restart();
			IReadOnlyList<BgpRun> removed = await PushConcurrentlyAsync(host, routes.Pushes(lab, remove: true), cancellationToken);
			TimeSpan removeDuration = stopwatch.Elapsed;
			DeviceRunResultV2 after = await PingAsync(host, source, destination, cancellationToken);
			Note($"Static routes: applied by four pushes in {applyDuration.TotalSeconds:F1} s, removed in {removeDuration.TotalSeconds:F1} s; ping {source.Name} -> {destination}: without routes {Summary(without)}, with routes {Summary(with)}, after removal {Summary(after)}.");

			// Assert
			AssertPingNotThroughTheLine(without, "before any route was pushed");
			Assert.All(applied.Concat(removed), run => Assert.True(run.Result.Outcome == ConfigPushOutcome.Applied, $"{run.Push.Name}: {Describe(run.Result)}"));
			Assert.Equal([MixedLab.H1, MixedLab.SRL, MixedLab.FRR, MixedLab.H2], applied.Select(static run => run.Push.Name));
			AssertPingThroughTheLine(with, "with a static route on every hop");
			AssertPingNotThroughTheLine(after, "after the static routes were removed");
			await routes.RestoreForwardingAsync(cancellationToken);
			await routes.AssertRestoredAsync(lab, cancellationToken);
			completed = true;
		}
		finally
		{
			if (!completed)
			{
				await routes.ForceRestoreAsync();
			}
		}
	}

	/// <summary>
	/// With the cause and effect of the link tests. With the routes in place the ping gets through; SR Linux then disables <c>ethernet-1/2</c> (the link between the two routers) by a NetTiller push, and when <c>Port/Down</c> on FRR has
	/// shut its own end as well, the link is provably down and the SAME ping fails; SR Linux is enabled again during FRR's bounce delay and the run ends <c>Restored</c>; the ping then gets through again (it is retried for up to
	/// a minute, because the router needs a moment to resolve the next hop after the link returns). All routes are removed afterwards and every configuration is what it was before the test.
	/// </summary>
	[Fact]
	public async Task Traffic_PingFailsWhileTheMiddleLinkIsDisabledAndWorksAgainAfterPortDownRestoresIt()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, extraOrchestrations: [typeof(LinkFaultOrchestration)], cancellationToken: cancellationToken);
		DeviceTargetV2 source = MixedLab.Target(lab, MixedLab.H1);
		string destination = MixedLinks.End(labFixture, "LINK3", MixedLab.H2).Address;
		StaticRoutes routes = await StaticRoutes.CaptureAsync(lab, labFixture, cancellationToken);
		DeviceRunResultV2? during = null;
		DeviceRunResultV2? duringControl = null;
		bool completed = false;

		try
		{
			IReadOnlyList<BgpRun> applied = await PushConcurrentlyAsync(host, routes.Pushes(lab, remove: false), cancellationToken);
			Assert.All(applied, run => Assert.True(run.Result.Outcome == ConfigPushOutcome.Applied, $"{run.Push.Name}: {Describe(run.Result)}"));
			DeviceRunResultV2 before = await PingAsync(host, source, destination, cancellationToken);
			AssertPingThroughTheLine(before, "with the routes in place and the link up");

			// Act
			LinkFaultRun fault = await ExerciseLinkAsync(
				lab,
				"LINK2",
				causeNode: MixedLab.SRL,
				effectNode: MixedLab.FRR,
				restoreCause: true,
				host: host,
				whileDown: async (active, token) =>
				{
					// The link is down on both ends right now (FRR has shut its port, SR Linux has its port disabled).
					during = await PingAsync(active, source, destination, token);
					duringControl = await PingAsync(active, source, MixedLinks.End(labFixture, "LINK1", MixedLab.SRL).Address, token);
				},
				cancellationToken: cancellationToken);
			int attempts = 0;
			DeviceRunResultV2 recovered = await NetTillerWorkerHost.PollAsync(
				async () =>
				{
					attempts++;
					return await PingAsync(host, source, destination, cancellationToken);
				},
				static result => result.Outcome == DeviceOutcome.Succeeded && ReplyTtls(result).Contains(LINE_REPLY_TTL),
				TimeSpan.FromSeconds(60),
				$"the ping {source.Name} -> {destination} to get through after the link was restored",
				cancellationToken);

			// Assert
			Assert.NotNull(during);
			Assert.NotNull(duringControl);
			Note($"Link fault: ping while the link was down {Summary(during!)} (the first hop, {source.Name} -> SR Linux: {Summary(duringControl!)}); after Restored it got through on attempt {attempts} with {Summary(recovered)}; run {fault.Elapsed.TotalSeconds:F1} s.");
			AssertPingFailed(during!, "while the link between the routers was disabled");
			AssertPingReplied(duringControl!, "to SR Linux's own address while the link beyond it was down (the first hop is fine)");
			Assert.Equal(PortDownOutcome.Restored, Assert.Single(fault.Result.Remediated!.Interfaces).Outcome);
			AssertPingThroughTheLine(recovered, "after the link was restored");
			_ = await PushConcurrentlyAsync(host, routes.Pushes(lab, remove: true), cancellationToken);
			await routes.RestoreForwardingAsync(cancellationToken);
			await routes.AssertRestoredAsync(lab, cancellationToken);
			completed = true;
		}
		finally
		{
			if (!completed)
			{
				await routes.ForceRestoreAsync();
			}
		}
	}

	#endregion

	private static string PingOutput(DeviceRunResultV2 result) => string.Join('\n', result.Commands?.Results.Select(static command => command.Output) ?? []);

	private static List<int> ReplyTtls(DeviceRunResultV2 result) =>
		[.. _replyTtl.Matches(PingOutput(result)).Select(static match => int.Parse(match.Groups["ttl"].Value, CultureInfo.InvariantCulture))];

	private static string Summary(DeviceRunResultV2 result)
	{
		Match received = _pingReceived.Match(PingOutput(result));
		return $"{(received.Success ? received.Groups["received"].Value : "?")} received, reply TTLs [{string.Join(", ", ReplyTtls(result))}]";
	}

	/// <summary>Runs <c>ping -c 3 -W 1</c> from a Linux host through <c>Device/RunCommands</c>, the output matched against <see cref="PING_ERROR_PATTERN"/> (total loss or an unreachable network is a failed command).</summary>
	private static async Task<DeviceRunResultV2> PingAsync(NetTillerWorkerHost host, DeviceTargetV2 source, string address, CancellationToken cancellationToken)
	{
		DeviceRunInputV2 input = new(source, new CommandRunSpecV2([$"ping -c 3 -W 1 {address}"]) { ErrorPattern = PING_ERROR_PATTERN }) { Retry = _singleAttempt };
		(OrchestrationState state, DeviceRunResultV2? result) = await host.RunAsync<DeviceRunInputV2, DeviceRunResultV2>(
			NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, input, cancellationToken);
		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		return result!;
	}

	/// <summary>Asserts that the ping succeeded and EVERY reply carries <see cref="LINE_REPLY_TTL"/>: it went through SR Linux and FRR (and back), not out of the machine.</summary>
	private static void AssertPingThroughTheLine(DeviceRunResultV2 result, string when)
	{
		AssertPingReplied(result, when);
		List<int> ttls = ReplyTtls(result);
		Assert.True(ttls.All(static ttl => ttl == LINE_REPLY_TTL), $"A reply {when} did not come through the two routers (expected TTL {LINE_REPLY_TTL}, got [{string.Join(", ", ttls)}]): {PingOutput(result)}");
	}

	/// <summary>Asserts that no reply came back through the line: the ping failed, or its replies carry another TTL (they came from the machine's own network proxy, see <see cref="LINE_REPLY_TTL"/>).</summary>
	private static void AssertPingNotThroughTheLine(DeviceRunResultV2 result, string when)
	{
		List<int> ttls = ReplyTtls(result);
		Assert.True(!ttls.Contains(LINE_REPLY_TTL), $"A reply came through the two routers {when} (TTL {LINE_REPLY_TTL}): {PingOutput(result)}");
	}

	/// <summary>Asserts that the ping got at least one reply (the command did not match the error pattern).</summary>
	private static void AssertPingReplied(DeviceRunResultV2 result, string when)
	{
		Assert.True(result.Outcome == DeviceOutcome.Succeeded, $"The ping failed {when}: {result.ErrorCode}: {result.Error}\n{PingOutput(result)}");
		Match match = _pingReceived.Match(PingOutput(result));
		Assert.True(match.Success && int.Parse(match.Groups["received"].Value, CultureInfo.InvariantCulture) >= 1, $"The ping did not receive a reply {when}: {PingOutput(result)}");
	}

	/// <summary>Asserts that the ping failed because every packet was lost (the command matched the error pattern and the output says why).</summary>
	private static void AssertPingFailed(DeviceRunResultV2 result, string when)
	{
		Assert.True(result.Outcome == DeviceOutcome.Failed, $"The ping got through {when}: {PingOutput(result)}");
		string output = PingOutput(result);
		Assert.True(output.Contains("100% packet loss", StringComparison.Ordinal) || output.Contains("unreachable", StringComparison.Ordinal), $"The ping failed {when}, but not because of the network: {result.ErrorCode}: {result.Error}");
	}

	/// <summary>
	/// The four static routes of the traffic test (SR Linux and FRR for the far subnets, <c>h1</c> and <c>h2</c> for the subnet on the other side), FRR's kernel IP forwarding, and the way back: a snapshot of every device's configuration
	/// taken before the test, an independent removal of whatever a failed test left, and the comparison afterwards.
	/// </summary>
	private sealed class StaticRoutes
	{
		private readonly MixedLab _fixture;

		private readonly DeployedContainerLab _lab;

		private readonly Dictionary<string, string> _before = [];

		private string _forwardingBefore = "0";

		private StaticRoutes(DeployedContainerLab lab, MixedLab fixture)
		{
			_lab = lab;
			_fixture = fixture;
		}

		/// <summary>Snapshots the four devices and switches IP forwarding on in FRR's kernel (the image has it off; it is not part of any backup).</summary>
		public static async Task<StaticRoutes> CaptureAsync(DeployedContainerLab lab, MixedLab fixture, CancellationToken cancellationToken)
		{
			StaticRoutes routes = new(lab, fixture);
			foreach (string node in (string[])[MixedLab.H1, MixedLab.SRL, MixedLab.FRR, MixedLab.H2])
			{
				routes._before[node] = await MixedLinks.SnapshotAsync(lab, node, cancellationToken);
			}

			routes._forwardingBefore = await ReadForwardingAsync(lab, cancellationToken);
			_ = await MixedAddressing.LinuxAsync(lab, MixedLab.FRR, "sysctl -w net.ipv4.ip_forward=1", cancellationToken);
			return routes;
		}

		/// <summary>Builds the four pushes that apply (or remove) the routes, in line order.</summary>
		public IReadOnlyList<BgpPush> Pushes(DeployedContainerLab lab, bool remove)
		{
			MixedPort srlWest = MixedLinks.End(_fixture, "LINK1", MixedLab.SRL);
			MixedPort srlEast = MixedLinks.End(_fixture, "LINK2", MixedLab.SRL);
			MixedPort frrWest = MixedLinks.End(_fixture, "LINK2", MixedLab.FRR);
			MixedPort frrEast = MixedLinks.End(_fixture, "LINK3", MixedLab.FRR);
			string east = Subnet(_fixture, "LINK3");
			string west = Subnet(_fixture, "LINK1");
			return
			[
				new BgpPush(MixedLab.H1, MixedLab.Target(lab, MixedLab.H1), Linux(remove ? $"ip route del {east}" : $"ip route add {east} via {srlWest.Address}")),
				new BgpPush(
					MixedLab.SRL,
					MixedLab.Target(lab, MixedLab.SRL),
					Commit(remove
						? [$"delete / network-instance default static-routes", "delete / network-instance default next-hop-groups"]
						: [$"set / network-instance default static-routes route {east} next-hop-group {SRL_NEXT_HOP_GROUP}", $"set / network-instance default next-hop-groups group {SRL_NEXT_HOP_GROUP} nexthop 1 ip-address {frrWest.Address}"])),
				new BgpPush(MixedLab.FRR, MixedLab.Target(lab, MixedLab.FRR), Plain(remove ? $"no ip route {west} {srlEast.Address}" : $"ip route {west} {srlEast.Address}")),
				new BgpPush(MixedLab.H2, MixedLab.Target(lab, MixedLab.H2), Linux(remove ? $"ip route del {west}" : $"ip route add {west} via {frrEast.Address}")),
			];

			static ConfigChangeV2 Linux(string command) => new([command]) { ErrorPattern = MixedLinks.LINUX_ERROR_PATTERN, BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None };
			static ConfigChangeV2 Plain(string command) => new([command]) { BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None };
			static ConfigChangeV2 Commit(IReadOnlyList<string> commands) => new(commands) { CommitAfter = true, BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None };
		}

		/// <summary>Puts FRR's kernel IP forwarding back to what it was (part of the test's normal clean-up, before the configurations are compared).</summary>
		public async Task RestoreForwardingAsync(CancellationToken cancellationToken) =>
			_ = await MixedAddressing.LinuxAsync(_lab, MixedLab.FRR, $"sysctl -w net.ipv4.ip_forward={_forwardingBefore}", cancellationToken);

		/// <summary>Removes whatever a failed test left, with each device's own tool, and puts FRR's kernel forwarding back; a failure is noted, not thrown.</summary>
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Restoring the lab runs in a finally block: whatever goes wrong there must not replace the failure of the test.")]
		public async Task ForceRestoreAsync()
		{
			CancellationToken none = CancellationToken.None;
			try
			{
				string east = Subnet(_fixture, "LINK3");
				string west = Subnet(_fixture, "LINK1");
				if ((await MixedAddressing.LinuxAsync(_lab, MixedLab.H1, "ip -4 route", none)).Contains(east, StringComparison.Ordinal))
				{
					_ = await MixedAddressing.LinuxAsync(_lab, MixedLab.H1, $"ip route del {east}", none);
				}

				if ((await MixedAddressing.LinuxAsync(_lab, MixedLab.H2, "ip -4 route", none)).Contains($"{west} via", StringComparison.Ordinal))
				{
					_ = await MixedAddressing.LinuxAsync(_lab, MixedLab.H2, $"ip route del {west}", none);
				}

				if ((await MixedAddressing.FrrRunAsync(_lab, MixedLab.FRR, "show running-config", none)).Contains("ip route", StringComparison.Ordinal))
				{
					_ = await MixedAddressing.FrrConfigAsync(_lab, MixedLab.FRR, [$"no ip route {west} {MixedLinks.End(_fixture, "LINK1", MixedLab.SRL).Address}"], none);
				}

				string srl = await MixedAddressing.SrlRunAsync(_lab, MixedLab.SRL, "info from running / network-instance default", none);
				if (srl.Contains("static-routes", StringComparison.Ordinal) || srl.Contains("next-hop-groups", StringComparison.Ordinal))
				{
					_ = await MixedAddressing.SrlScriptAsync(_lab, MixedLab.SRL, ["enter candidate private", "delete / network-instance default static-routes", "delete / network-instance default next-hop-groups", "commit now"], none);
				}
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				Note($"Removing the static routes after a failed test did not work: {ex.GetType().Name}: {ex.Message}");
			}

			try
			{
				_ = await MixedAddressing.LinuxAsync(_lab, MixedLab.FRR, $"sysctl -w net.ipv4.ip_forward={_forwardingBefore}", none);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				Note($"Putting FRR's IP forwarding back after a failed test did not work: {ex.GetType().Name}: {ex.Message}");
			}
		}

		/// <summary>Asserts that every device's configuration is byte-identical to the snapshot of <see cref="CaptureAsync"/> and that FRR's kernel forwarding is what it was.</summary>
		public async Task AssertRestoredAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
		{
			foreach ((string node, string before) in _before)
			{
				AssertSameConfiguration(before, await MixedLinks.SnapshotAsync(lab, node, cancellationToken), node);
			}

			Assert.Equal(_forwardingBefore, await ReadForwardingAsync(lab, cancellationToken));
		}

		/// <summary>
		/// Reads FRR's kernel IP forwarding switch (<c>0</c> or <c>1</c>) with <c>sysctl</c>. <c>containerlab exec --format json</c> embeds the output of a command that prints only a number as a JSON number
		/// (<c>cat /proc/sys/net/ipv4/ip_forward</c> gives <c>"stdout": 0</c>); <c>ContainerLab</c>'s exec parser now keeps that as text (<c>ContainerLabExecTextConverter</c>), but this helper was written
		/// and verified with <c>sysctl</c>, whose <c>net.ipv4.ip_forward = 0</c> output is an ordinary string, so it stays.
		/// </summary>
		private static async Task<string> ReadForwardingAsync(DeployedContainerLab lab, CancellationToken cancellationToken) =>
			(await MixedAddressing.LinuxAsync(lab, MixedLab.FRR, "sysctl net.ipv4.ip_forward", cancellationToken)).Split('=')[^1].Trim();

		private static string Subnet(MixedLab fixture, string link)
		{
			MixedLink entry = fixture.ActiveLinks.Single(candidate => candidate.Name == link);
			string[] octets = entry.A.Address.Split('.');
			int hostBits = 32 - entry.PrefixLength;
			uint address = (uint.Parse(octets[0], CultureInfo.InvariantCulture) << 24) | (uint.Parse(octets[1], CultureInfo.InvariantCulture) << 16) | (uint.Parse(octets[2], CultureInfo.InvariantCulture) << 8) | uint.Parse(octets[3], CultureInfo.InvariantCulture);
			uint network = address >> hostBits << hostBits;
			return string.Create(CultureInfo.InvariantCulture, $"{network >> 24}.{(network >> 16) & 255}.{(network >> 8) & 255}.{network & 255}/{entry.PrefixLength}");
		}
	}
}
