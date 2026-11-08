// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The shared lab of <see cref="FleetContainerLabTests"/>: three OpenSSH Linux nodes (<c>n1</c>, <c>n2</c>, <c>n3</c>), each publishing its SSH port, no links, no <c>NET_ADMIN</c> (a fleet needs no network
/// control), one shared login and <c>sudo</c> password. The nodes are the devices of a fleet; every endpoint has the lab host's name and its own Docker-assigned port.
/// </summary>
/// <remarks>
/// The tests of the class share the nodes, so each owns its own files (see the constants below): the push-success test <see cref="PUSH_OK_FILE"/>, the canary-halt test <see cref="PUSH_HALT_FILE"/>, the backup test
/// <see cref="BACKUP_FILE"/> (seeded here, once, because it is the running configuration the <c>linux</c> driver reads).
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class FleetLab : ClabLabFixture
{
	/// <summary>The marker file the push-success test writes on every node.</summary>
	internal const string PUSH_OK_FILE = "/var/tmp/nt-marker";

	/// <summary>The path the canary-halt test turns into a directory on the canary, so that writing it as a file fails; it must stay absent on every other node.</summary>
	internal const string PUSH_HALT_FILE = "/var/tmp/nt-marker-halt";

	/// <summary>The running-configuration file the backup test reads on every node (the <c>linux</c> driver's running-config command is <c>cat</c> of it).</summary>
	internal const string BACKUP_FILE = "/var/tmp/nt-running.conf";

	/// <summary>The names of the nodes, in fleet order.</summary>
	internal static readonly IReadOnlyList<string> Nodes = ["n1", "n2", "n3"];

	/// <summary>Gets the login (and <c>sudo</c>) password of every node, generated per fixture.</summary>
	public string Password { get; } = ClabLabs.NewPassword();

	/// <summary>Builds the options of the credential domain: the login and <c>sudo</c> secret, <c>AcceptAny</c> host keys (the pin tests are in <see cref="FleetPinsContainerLabTests"/>), the endpoint of <c>n1</c> as its default.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <returns>The options; targets carry their own endpoints.</returns>
	internal NetTillerOptions Options(DeployedContainerLab lab) => ClabLabs.DeviceOptions(lab, Nodes[0], Password);

	/// <summary>Builds the fleet's targets, in node order.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <returns>One <c>linux</c> target per node, named like the node.</returns>
	internal static List<DeviceTargetV2> Targets(DeployedContainerLab lab) => [.. Nodes.Select(node => ClabLabs.Target(lab, node))];

	/// <inheritdoc/>
	protected override ContainerLabTopology BuildTopology()
	{
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("clab-nt-fleet");
		foreach (string node in Nodes)
		{
			_ = builder.AddOpenSshNode(node, Password, netAdmin: false);
		}

		return builder.Build();
	}

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		foreach (string node in Nodes)
		{
			_ = await ClabLabs.WaitForSshAsync(lab, node, cancellationToken: cancellationToken).ConfigureAwait(false);
			await FleetLabs.SeedConfigAsync(lab, node, BACKUP_FILE, revision: 1, cancellationToken).ConfigureAwait(false);
		}
	}
}
