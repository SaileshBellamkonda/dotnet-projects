// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// A fake kernel for the hermetic tests of the kernel-backed PortDown suite: two or more nodes with the interfaces of a BusyBox <c>ip</c>, veth links between them, and the handful of commands the suite
/// runs (<c>ip -o link show [X]</c>, <c>ip link show X</c>, <c>ip link set dev X up|down</c>), answering in the format and with the flags that a real node printed (see <see cref="KernelCaptures"/>). It is a
/// <see cref="KernelExec"/>, so the same rig, state and scenario code runs on it as on a real lab.
/// </summary>
/// <remarks>
/// <para>
/// The carrier follows the veth rule the real kernel was seen to follow: an end is <c>UP</c> when it is administratively up; it has <c>LOWER_UP</c> when its peer is up too; an end that is up with a down
/// peer reads <c>NO-CARRIER</c>; an end that is down has neither flag. Every node also has <c>lo</c> and a management <c>eth0</c> that is always up. The fake is thread-safe and records every command.
/// </para>
/// </remarks>
internal sealed class FakeIpKernel
{
	private readonly Lock _sync = new();

	private readonly Dictionary<string, Node> _nodes = new(StringComparer.Ordinal);

	private readonly List<string> _commands = [];

	private int _nextIndex = 3700;

	/// <summary>Gets every command run, as <c>node: command</c>, in order.</summary>
	public IReadOnlyList<string> Commands
	{
		get { lock (_sync) { return [.. _commands]; } }
	}

	/// <summary>Gets or sets a command-level fault: when it returns a result for a node and command, that result is returned instead of running the command.</summary>
	public Func<string, string, KernelExecResult?>? Intercept { get; set; }

	/// <summary>Builds a kernel lab of two nodes joined by links <c>eth1</c> to <c>ethN</c>, the way <see cref="KernelLabFixture"/> declares the real one.</summary>
	/// <param name="linkCount">How many links.</param>
	/// <returns>The fake kernel.</returns>
	public static FakeIpKernel Lab(int linkCount)
	{
		FakeIpKernel kernel = new();
		_ = kernel.AddNode(KernelLabFixture.DEVICE_NODE).AddNode(KernelLabFixture.PEER_NODE);
		for (int link = 1; link <= linkCount; link++)
		{
			string name = string.Create(CultureInfo.InvariantCulture, $"eth{link}");
			_ = kernel.AddLink(KernelLabFixture.DEVICE_NODE, name, KernelLabFixture.PEER_NODE, name);
		}

		return kernel;
	}

	/// <summary>Gets the lab handle over this kernel, the way a test sees the real one.</summary>
	/// <param name="linkCount">How many links the lab hands out.</param>
	/// <returns>The lab.</returns>
	public KernelLab AsLab(int linkCount) => new(ExecAsync, KernelLabFixture.DEVICE_NODE, KernelLabFixture.PEER_NODE, linkCount);

	/// <summary>Adds a node with <c>lo</c> and a management <c>eth0</c>.</summary>
	/// <param name="name">The node name.</param>
	/// <returns>This kernel, for chaining.</returns>
	public FakeIpKernel AddNode(string name)
	{
		lock (_sync)
		{
			Node node = new();
			node.Interfaces.Add(new Iface(1, "lo", Peer: null) { Admin = true });
			node.Interfaces.Add(new Iface(_nextIndex++, "eth0", Peer: null) { Admin = true });
			_nodes[name] = node;
		}

		return this;
	}

	/// <summary>Adds a veth link between two nodes; both ends start administratively up.</summary>
	/// <param name="nodeA">The first node.</param>
	/// <param name="interfaceA">The interface on the first node.</param>
	/// <param name="nodeB">The second node.</param>
	/// <param name="interfaceB">The interface on the second node.</param>
	/// <returns>This kernel, for chaining.</returns>
	public FakeIpKernel AddLink(string nodeA, string interfaceA, string nodeB, string interfaceB)
	{
		lock (_sync)
		{
			Iface a = new(_nextIndex++, interfaceA, (nodeB, interfaceB)) { Admin = true };
			Iface b = new(_nextIndex++, interfaceB, (nodeA, interfaceA)) { Admin = true };
			_nodes[nodeA].Interfaces.Add(a);
			_nodes[nodeB].Interfaces.Add(b);
		}

		return this;
	}

	/// <summary>Runs a command inside a node, the way <c>DeployedContainerLab.ExecAsync</c> does.</summary>
	/// <param name="node">The node.</param>
	/// <param name="command">The command line.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The result.</returns>
	public Task<KernelExecResult> ExecAsync(string node, string command, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		lock (_sync)
		{
			_commands.Add($"{node}: {command}");
			if (Intercept?.Invoke(node, command) is { } intercepted)
			{
				return Task.FromResult(intercepted);
			}

			return Task.FromResult(Run(node, command));
		}
	}

	private static KernelExecResult Ok(string stdout) => new(0, stdout, string.Empty);

	private static KernelExecResult Fail(long code, string stderr) => new(code, string.Empty, stderr);

	private KernelExecResult Run(string node, string command)
	{
		if (!_nodes.TryGetValue(node, out Node? target))
		{
			return Fail(1, $"no such node {node}");
		}

		string[] words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		switch (words)
		{
			case ["ip", "-o", "link", "show"]:
				return Ok(string.Concat(target.Interfaces.Select(iface => Line(target, iface) + "\n")));
			case ["ip", "-o", "link", "show", string name]:
				return Find(target, name) is { } one ? Ok(Line(target, one) + "\n") : Fail(2, $"ip: can't find device '{name}'");
			case ["ip", "link", "show", string name]:
				return Find(target, name) is { } shown ? Ok(string.Join('\n', Line(target, shown).Split('\\')) + "\n") : Fail(2, $"ip: can't find device '{name}'");
			case ["ip", "link", "set", "dev", string name, "up" or "down"]:
				if (Find(target, name) is not { } changed)
				{
					return Fail(2, "ip: ioctl 0x8913 failed: No such device");
				}

				changed.Admin = words[5] == "up";
				return Ok(string.Empty);
			default:
				return new KernelExecResult(127, $"OCI runtime exec failed: exec failed: unable to start container process: exec: \"{words.FirstOrDefault()}\": executable file not found in $PATH\n", string.Empty);
		}
	}

	private static Iface? Find(Node node, string name) => node.Interfaces.FirstOrDefault(iface => string.Equals(iface.Name, name, StringComparison.Ordinal));

	private (bool Up, bool PeerUp, int PeerIndex) Describe(Iface iface)
	{
		if (iface.Peer is not { } peer)
		{
			return (iface.Admin, true, 0);
		}

		Iface? other = Find(_nodes[peer.Node], peer.Interface);
		return (iface.Admin, other?.Admin ?? false, other?.Index ?? 0);
	}

	/// <summary>Renders an interface the way BusyBox <c>ip -o link show</c> does (the multi-line form of <c>ip link show</c> is this line split at the backslash).</summary>
	private string Line(Node node, Iface iface)
	{
		_ = node;
		if (iface.Name == "lo")
		{
			return "1: lo: <LOOPBACK,UP,LOWER_UP> mtu 65536 qdisc noqueue state UNKNOWN qlen 1000\\    link/loopback 00:00:00:00:00:00 brd 00:00:00:00:00:00";
		}

		(bool up, bool peerUp, int peerIndex) = Describe(iface);
		string flags = !up ? "BROADCAST,MULTICAST,M-DOWN" : peerUp ? "BROADCAST,MULTICAST,UP,LOWER_UP,M-DOWN" : "NO-CARRIER,BROADCAST,MULTICAST,UP,M-DOWN";
		string state = up && peerUp ? "UP" : "DOWN";
		string link = peerIndex == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"@if{peerIndex}");
		return string.Create(
			CultureInfo.InvariantCulture,
			$"{iface.Index}: {iface.Name}{link}: <{flags}> mtu 9500 qdisc noqueue state {state} \\    link/ether aa:c1:ab:00:{iface.Index / 256 % 256:x2}:{iface.Index % 256:x2} brd ff:ff:ff:ff:ff:ff");
	}

	private sealed class Node
	{
		public List<Iface> Interfaces { get; } = [];
	}

	private sealed record Iface(int Index, string Name, (string Node, string Interface)? Peer)
	{
		public bool Admin { get; set; }
	}
}
