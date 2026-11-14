// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The shared lab of <see cref="FleetPinsContainerLabTests"/>: four OpenSSH Linux nodes (<c>n1</c> to <c>n4</c>) that publish their SSH ports, no links, one shared login and <c>sudo</c> password. <c>n1</c> to
/// <c>n3</c> are the fleet every test uses; <c>n4</c> is reserved for the host key rotation test (<see cref="ROTATED_NODE"/>), which replaces its SSH host keys and so would invalidate the pin of any other test.
/// </summary>
/// <remarks>
/// <para>
/// Every endpoint of the lab has the host name of the lab and its own Docker-assigned port, so a host key pin is always keyed <c>host:port</c>; the pins are read from the nodes inside each test
/// (<see cref="ReadPinsAsync"/>), never cached here, because a pin read before a rotation is a stale one.
/// </para>
/// <para>
/// The tests of the class share the nodes, so each owns its own files: <see cref="DRIFT_FILE"/>, <see cref="SCHEDULE_FILE"/> and <see cref="CANARY_FILE"/>.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class FleetPinsLab : ClabLabFixture
{
	/// <summary>The node whose SSH host keys the rotation test replaces. No other test uses it.</summary>
	internal const string ROTATED_NODE = "n4";

	/// <summary>The running-configuration file of the drift test.</summary>
	internal const string DRIFT_FILE = "/var/tmp/nt-running-drift.conf";

	/// <summary>The running-configuration file of the scheduled-backup test.</summary>
	internal const string SCHEDULE_FILE = "/var/tmp/nt-running-schedule.conf";

	/// <summary>The path the pinned canary test turns into a directory on the canary; it must stay absent on every other node.</summary>
	internal const string CANARY_FILE = "/var/tmp/nt-marker-pinned";

	/// <summary>The nodes of the fleet every test but the rotation test uses, in fleet order.</summary>
	internal static readonly IReadOnlyList<string> FleetNodes = ["n1", "n2", "n3"];

	/// <summary>Gets the login (and <c>sudo</c>) password of every node, generated per fixture.</summary>
	public string Password { get; } = ClabLabs.NewPassword();

	/// <summary>Builds the fleet's targets.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="nodes">The nodes, in fleet order.</param>
	/// <returns>One <c>linux</c> target per node, named like the node.</returns>
	internal static List<DeviceTargetV2> Targets(DeployedContainerLab lab, IEnumerable<string> nodes) => [.. nodes.Select(node => ClabLabs.Target(lab, node))];

	/// <summary>Reads the SHA-256 host key fingerprint every given node serves right now (from its key file inside the node).</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="nodes">The nodes.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The fingerprint per node name.</returns>
	internal static async Task<Dictionary<string, string>> ReadPinsAsync(DeployedContainerLab lab, IEnumerable<string> nodes, CancellationToken cancellationToken)
	{
		Dictionary<string, string> pins = new(StringComparer.Ordinal);
		foreach (string node in nodes)
		{
			pins[node] = await ClabLabs.ReadFingerprintAsync(lab, node, cancellationToken: cancellationToken).ConfigureAwait(false);
		}

		return pins;
	}

	/// <summary>
	/// Builds the options of a domain that verifies every host key with <see cref="SshHostKeyVerificationMode.Strict"/>: the login and <c>sudo</c> secret, the endpoint of <c>n1</c> as the default one, and EXACTLY the given
	/// pins, each under its own <c>host:port</c> key (and nothing under a bare host name, which would pin every port at once).
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="pins">The fingerprint to pin per node name; <c>n1</c> must be among them (the options validator requires a pin for the domain's own endpoint).</param>
	/// <returns>The options.</returns>
	internal NetTillerOptions StrictOptions(DeployedContainerLab lab, IReadOnlyDictionary<string, string> pins)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(pins);

		NetTillerOptions options = ClabLabs.DeviceOptions(lab, FleetNodes[0], Password);
		SshOptions ssh = LabSshSettings.For(options);
		ssh.HostKeyVerification = SshHostKeyVerificationMode.Strict;
		ssh.HostKeyFingerprints.Clear();
		foreach ((string node, string fingerprint) in pins)
		{
			ContainerLabNodeEndpoint endpoint = lab.GetNodeEndpoint(node, ClabLabs.OPEN_SSH_PORT);
			ssh.HostKeyFingerprints[$"{endpoint.Host}:{endpoint.Port}"] = fingerprint;
		}

		return options;
	}

	/// <inheritdoc/>
	protected override ContainerLabTopology BuildTopology()
	{
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("clab-nt-fleetpins");
		foreach (string node in FleetNodes.Append(ROTATED_NODE))
		{
			_ = builder.AddOpenSshNode(node, Password, netAdmin: false);
		}

		return builder.Build();
	}

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		foreach (string node in FleetNodes.Append(ROTATED_NODE))
		{
			_ = await ClabLabs.WaitForSshAsync(lab, node, cancellationToken: cancellationToken).ConfigureAwait(false);
		}
	}
}
