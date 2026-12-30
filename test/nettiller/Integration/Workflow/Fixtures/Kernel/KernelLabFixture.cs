// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Berth.Builders;
using GoldBull.Berth.Containers;
using GoldBull.ContainerLab;
using GoldBull.ContainerLab.Exec;

using Xunit.Sdk;

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The containerlab lab of the hybrid PortDown suite: two Alpine nodes (<c>n1</c>, the device, and <c>n2</c>, its peer) with <c>NET_ADMIN</c>, no published ports, and <see cref="LINK_COUNT"/> veth links
/// (<c>n1:ethK</c> to <c>n2:ethK</c>), one per test. It is an assembly fixture: one lab for every class of the suite, deployed lazily on the first <see cref="RequireAsync"/>, torn down when the assembly's
/// tests are done.
/// </summary>
/// <remarks>
/// <para>
/// Skip or fail, as for every Docker-backed fixture: when no Docker engine answers (<see cref="DockerEngineProbe"/>), <see cref="RequireAsync"/> skips the test with the probe's reason. When an engine
/// answers, a lab that cannot be deployed is a failure for every test that asks (the failure is cached; the lab is not redeployed per test). The deploy runs under the machine-wide deploy lock
/// (<see cref="ContainerLabDeployLock"/>), because other test processes deploy labs on the same daemon, and on its own bounded token, not the first test's, so one cancelled test cannot poison the lab.
/// </para>
/// <para>
/// The nodes need no SSH server and publish nothing: the vendor CLI is played in this process (an FxSsh scripted server on 127.0.0.1), and the lab is reached only through
/// <c>DeployedContainerLab.ExecAsync</c>, the one channel that works on this repository's reference box (Rancher Desktop on WSL).
/// </para>
/// <para>
/// On Windows there is no lab of containerlab, which drives the engine from this machine. One privileged container stands in for both nodes, through Berth: the
/// device has its network namespace and the peer a second one inside it, joined by the same veth links, and each command runs in the namespace of its node.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects an assembly fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class KernelLabFixture : IAsyncLifetime
{
	/// <summary>How many veth links the lab declares: one per test row, with room to spare. A test that finds none left fails and says so.</summary>
	internal const int LINK_COUNT = 64;

	/// <summary>The node the simulated vendor CLI is backed by.</summary>
	internal const string DEVICE_NODE = "n1";

	/// <summary>The other node, whose end of a link is taken down to make the device's port genuinely operationally down.</summary>
	internal const string PEER_NODE = "n2";

	/// <summary>The pinned image of both nodes (BusyBox <c>ip</c>; no <c>tc</c>, no <c>ethtool</c>).</summary>
	internal const string NODE_IMAGE = "alpine:3.20";

	// The second namespace lives as long as the process that made it; its number is how the commands find it.
	private const string HOLD_PEER_NAMESPACE = "unshare -n sh -c 'echo $$ > /tmp/peer; exec sleep infinity' & wait";

	// The ip of BusyBox ignores a name for the other end of a veth pair, so the script reads the one it took.
	private const string MAKE_LINKS = "set -e; until [ -s /tmp/peer ]; do sleep 0.1; done; peer=$(cat /tmp/peer); i=1; while [ $i -le $1 ]; do "
		+ "ip link add eth$i type veth; other=$(ip -o link show eth$i | sed 's/^[0-9]*: [^@]*@\\([^:]*\\):.*/\\1/'); "
		+ "ip link set dev $other netns $peer; nsenter -t $peer -n ip link set dev $other name eth$i; "
		+ "nsenter -t $peer -n ip link set dev eth$i up; ip link set dev eth$i up; i=$((i+1)); done";

	private static readonly TimeSpan _deployDeadline = TimeSpan.FromMinutes(10);

	private readonly Func<CancellationToken, Task<DockerEngineStatus>> _engineProbe;

	private readonly Func<CancellationToken, Task<KernelLabHandle>> _deploy;

	private readonly Lock _sync = new();

	private Task<KernelLabHandle>? _lab;

	/// <summary>Initializes a new instance of the <see cref="KernelLabFixture"/> class that asks the real Docker engine and deploys a real lab, under the machine-wide deploy lock.</summary>
	public KernelLabFixture()
		: this(DockerEngineProbe.CheckAsync, DeployUnderLockAsync)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="KernelLabFixture"/> class with its engine probe and deploy supplied, so the skip-or-fail rules are testable without Docker.</summary>
	/// <param name="engineProbe">Reports whether a Docker engine answers.</param>
	/// <param name="deploy">Deploys the lab; it is given a token that is cancelled when the deploy deadline passes.</param>
	internal KernelLabFixture(Func<CancellationToken, Task<DockerEngineStatus>> engineProbe, Func<CancellationToken, Task<KernelLabHandle>> deploy)
	{
		ArgumentNullException.ThrowIfNull(engineProbe);
		ArgumentNullException.ThrowIfNull(deploy);

		_engineProbe = engineProbe;
		_deploy = deploy;
	}

	/// <inheritdoc/>
	/// <remarks>Deliberately empty: nothing is deployed before a test asks via <see cref="RequireAsync"/>, so a run that filters the Docker tier out never touches Docker.</remarks>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	/// <summary>
	/// Gets the lab for the calling test, deploying it on the first call: skips the test when no Docker engine answers, fails it when the lab cannot be brought up, otherwise returns the lab that every
	/// test shares.
	/// </summary>
	/// <returns>The lab. It is owned by the fixture.</returns>
	internal async Task<KernelLab> RequireAsync()
	{
		Task<KernelLabHandle> lab;
		lock (_sync)
		{
			_lab ??= Task.Run(DeployAsync, CancellationToken.None);
			lab = _lab;
		}

		return (await lab.WaitAsync(TestContext.Current.CancellationToken)).Lab;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Task<KernelLabHandle>? lab;
		lock (_sync)
		{
			lab = _lab;
			_lab = null;
		}

		if (lab is null)
		{
			return;
		}

		try
		{
			KernelLabHandle handle = await lab;
			await handle.DisposeAsync();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// The deploy failed or was skipped: it disposed whatever it had started, so there is nothing to tear down.
			_ = ex;
		}
	}

	/// <summary>Describes the lab: two Alpine nodes with <c>NET_ADMIN</c> and nothing published, joined by <paramref name="linkCount"/> veth links.</summary>
	/// <param name="linkCount">How many links to declare.</param>
	/// <returns>The topology.</returns>
	internal static ContainerLabTopology BuildTopology(int linkCount)
	{
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("clab-nt-kernel")
			.AddNode(DEVICE_NODE, kind: "linux", image: NODE_IMAGE, capAdd: ["NET_ADMIN"])
			.AddNode(PEER_NODE, kind: "linux", image: NODE_IMAGE, capAdd: ["NET_ADMIN"]);
		for (int link = 1; link <= linkCount; link++)
		{
			_ = builder.AddLink(
				string.Create(CultureInfo.InvariantCulture, $"{DEVICE_NODE}:eth{link}"),
				string.Create(CultureInfo.InvariantCulture, $"{PEER_NODE}:eth{link}"));
		}

		return builder.Build();
	}

	private static async Task<KernelLabHandle> DeployUnderLockAsync(CancellationToken cancellationToken)
	{
		if (OperatingSystem.IsWindows())
		{
			return await DeployInOneContainerAsync(cancellationToken);
		}

		DeployedContainerLab deployed = await ContainerLabDeployLock.RunAsync(() => ContainerLabEnvironment.DeployAsync(BuildTopology(LINK_COUNT), cancellationToken: cancellationToken), cancellationToken);
		KernelExec exec = async (node, command, token) =>
		{
			ContainerLabExecResult result = await deployed.ExecAsync(node, command, token);
			return new KernelExecResult(result.ExitCode, result.Stdout, result.Stderr);
		};

		return new KernelLabHandle(new KernelLab(exec, DEVICE_NODE, PEER_NODE, LINK_COUNT), deployed.DisposeAsync);
	}

	private static async Task<KernelLabHandle> DeployInOneContainerAsync(CancellationToken cancellationToken)
	{
		GoldBull.Berth.Containers.IContainer container = new ContainerBuilder(NODE_IMAGE)
			.WithPrivileged(true)
			.WithEntrypoint("sh", "-c")
			.WithCommand(HOLD_PEER_NAMESPACE)
			.Build();
		try
		{
			await container.StartAsync(cancellationToken);
			ExecResult links = await container.ExecAsync(["sh", "-c", MAKE_LINKS, "links", LINK_COUNT.ToString(CultureInfo.InvariantCulture)], cancellationToken);
			Assert.True(links.ExitCode == 0, $"The veth links could not be made: {links.Stderr}");
		}
		catch
		{
			await container.DisposeAsync();
			throw;
		}

		KernelExec exec = async (node, command, token) =>
		{
			IList<string> arguments = node == PEER_NODE ? ["sh", "-c", "exec nsenter -t $(cat /tmp/peer) -n sh -c \"$1\"", "peer", command] : ["sh", "-c", command];
			ExecResult result = await container.ExecAsync(arguments, token);
			return new KernelExecResult(checked((int)result.ExitCode.GetValueOrDefault(-1)), result.Stdout, result.Stderr);
		};

		return new KernelLabHandle(new KernelLab(exec, DEVICE_NODE, PEER_NODE, LINK_COUNT), container.DisposeAsync);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever goes wrong bringing the lab up must fail every test that asks, with its message; a skip passes through unchanged.")]
	private async Task<KernelLabHandle> DeployAsync()
	{
		DockerEngineStatus engine = await _engineProbe(CancellationToken.None);
		Assert.SkipUnless(engine.IsAvailable, engine.Reason ?? "No Docker engine is reachable.");

		using CancellationTokenSource limit = new(_deployDeadline);
		try
		{
			return await _deploy(limit.Token);
		}
		catch (Exception ex) when (ex is not SkipException)
		{
			// A failed assertion already says what is wrong: it passes through as it is.
			if (ex is XunitException)
			{
				throw;
			}

			string reason = ex is OperationCanceledException ? $"it did not finish within {_deployDeadline.TotalMinutes:F0} minutes" : $"{ex.GetType().Name}: {ex.Message}";
			throw new XunitException(
				$"The containerlab lab of the kernel-backed PortDown suite could not be brought up on a Docker engine that answers, so every test that needs it fails: {reason}. If published ports or the resource reaper cannot be reached from this machine (WSL with a Docker socket shared from Windows, for example Rancher Desktop), set {DockerEngineProbe.HOST_OVERRIDE_HINT} in the environment.",
				ex);
		}
	}
}

/// <summary>A deployed kernel lab and how to tear it down.</summary>
/// <param name="Lab">The lab as a test uses it.</param>
/// <param name="Dispose">Tears the lab down.</param>
internal sealed record KernelLabHandle(KernelLab Lab, Func<ValueTask> Dispose)
{
	/// <summary>Tears the lab down.</summary>
	/// <returns>A task that completes when the lab is gone.</returns>
	public ValueTask DisposeAsync() => Dispose();
}
