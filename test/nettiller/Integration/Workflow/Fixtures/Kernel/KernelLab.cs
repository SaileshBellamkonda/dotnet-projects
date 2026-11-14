// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The kernel lab as a test uses it: two nodes joined by a number of veth links, a command runner, and an allocator that gives each test a link of its own. It knows nothing about Docker, so the
/// hermetic tests give it a fake kernel and the live tests the real one (<see cref="KernelLabFixture"/>).
/// </summary>
/// <remarks>
/// Each test (each row of a theory) takes one link with <see cref="NextLink"/> and owns its two interfaces, <c>ethK</c> on both nodes, for the whole test: the lab is shared, so tests can never
/// depend on each other's state or on their order. Running out of links is a failure that says how many were declared.
/// </remarks>
internal sealed class KernelLab
{
	private readonly int _linkCount;

	private int _taken;

	/// <summary>Initializes a new instance of the <see cref="KernelLab"/> class.</summary>
	/// <param name="exec">Runs a command inside a node of the lab.</param>
	/// <param name="deviceNode">The node the simulated vendor CLI is backed by.</param>
	/// <param name="peerNode">The other node.</param>
	/// <param name="linkCount">How many links (<c>eth1</c> to <c>ethN</c>, on both nodes) the lab declares.</param>
	public KernelLab(KernelExec exec, string deviceNode, string peerNode, int linkCount)
	{
		ArgumentNullException.ThrowIfNull(exec);
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceNode);
		ArgumentException.ThrowIfNullOrWhiteSpace(peerNode);
		ArgumentOutOfRangeException.ThrowIfLessThan(linkCount, 1);

		Exec = exec;
		DeviceNode = deviceNode;
		PeerNode = peerNode;
		_linkCount = linkCount;
	}

	/// <summary>Gets the command runner of the lab.</summary>
	public KernelExec Exec { get; }

	/// <summary>Gets the node the simulated vendor CLI is backed by.</summary>
	public string DeviceNode { get; }

	/// <summary>Gets the other node.</summary>
	public string PeerNode { get; }

	/// <summary>Gets how many links were taken so far.</summary>
	public int LinksTaken => Volatile.Read(ref _taken);

	/// <summary>Takes the next link no test has taken.</summary>
	/// <returns>The link.</returns>
	/// <exception cref="InvalidOperationException">Every declared link is taken.</exception>
	public LinkWithPeer NextLink()
	{
		int number = Interlocked.Increment(ref _taken);
		if (number > _linkCount)
		{
			throw new InvalidOperationException($"The kernel lab declares {_linkCount} links and a test asked for link {number}: raise KernelLabFixture.LINK_COUNT.");
		}

		string name = string.Create(CultureInfo.InvariantCulture, $"eth{number}");
		return new LinkWithPeer(Exec, DeviceNode, name, PeerNode, name);
	}
}
