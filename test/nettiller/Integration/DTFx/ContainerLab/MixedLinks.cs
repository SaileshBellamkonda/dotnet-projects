// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// What the link, BGP and traffic tests of the <see cref="MixedLab"/> need of one port or one node, per vendor: the NetTiller change that disables or enables a port, the independent reads that say
/// whether a port is administratively enabled and has carrier, the way to enable a port without NetTiller (for a test that failed halfway) and a snapshot of a node's whole configuration, which a test compares with
/// the one it took before it started to prove it put everything back.
/// </summary>
/// <remarks>
/// Every read goes through the node's own tool (<c>ip link</c>, <c>vtysh</c>, <c>sr_cli</c> as root, VyOS's op-mode wrapper), never through the NetTiller driver under test.
/// </remarks>
internal static class MixedLinks
{
	/// <summary>The error pattern of the Linux changes: the <c>linux</c> driver has no default one, so a failed <c>ip</c> command would otherwise be reported <c>Applied</c>.</summary>
	public const string LINUX_ERROR_PATTERN = @"RTNETLINK answers|Cannot find device|can't find device|Operation not permitted|Permission denied|File exists|No such process";

	private static readonly Regex _frrAdminDown = new(@"^Interface \S+ is down\b", RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(1));

	/// <summary>Gets the port of one end of a link by node name.</summary>
	/// <param name="fixture">The fixture that describes the lab.</param>
	/// <param name="link">The link name (<c>LINK1</c> to <c>LINK4</c>).</param>
	/// <param name="node">The node at the end.</param>
	/// <returns>The end.</returns>
	/// <exception cref="ArgumentException">The lab has no such link, or the node is not on it.</exception>
	public static MixedPort End(MixedLab fixture, string link, string node)
	{
		ArgumentNullException.ThrowIfNull(fixture);

		MixedLink entry = fixture.ActiveLinks.FirstOrDefault(candidate => candidate.Name == link) ?? throw new ArgumentException($"The lab has no link '{link}'.", nameof(link));
		return entry.A.Node == node ? entry.A : entry.B.Node == node ? entry.B : throw new ArgumentException($"'{node}' is not on {link}.", nameof(node));
	}

	/// <summary>Builds the change that disables a port with the node's own NetTiller driver.</summary>
	/// <param name="port">The port.</param>
	/// <returns>The change (no backup, no capture, nothing saved).</returns>
	public static ConfigChangeV2 Disable(MixedPort port) => Change(port, disable: true);

	/// <summary>Builds the change that enables a port with the node's own NetTiller driver.</summary>
	/// <param name="port">The port.</param>
	/// <returns>The change (no backup, no capture, nothing saved).</returns>
	public static ConfigChangeV2 Enable(MixedPort port) => Change(port, disable: false);

	/// <summary>Reads whether a port is administratively enabled, with the node's own tool.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="port">The port.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns><see langword="true"/> when the port is not shut down.</returns>
	public static async Task<bool> IsAdminEnabledAsync(DeployedContainerLab lab, MixedPort port, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(port);

		switch (MixedLab.Node(port.Node).DeviceType)
		{
			case ClabLabs.FRR_DEVICE_TYPE:
				return !_frrAdminDown.IsMatch(await MixedAddressing.FrrRunAsync(lab, port.Node, $"show interface {port.CliInterface}", cancellationToken).ConfigureAwait(false));
			case ClabLabs.SRL_DEVICE_TYPE:
				return Regex.IsMatch(await MixedAddressing.SrlRunAsync(lab, port.Node, $"info from state interface {port.CliInterface} admin-state", cancellationToken).ConfigureAwait(false), @"\badmin-state\s+enable\b", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
			case ClabLabs.VYOS_DEVICE_TYPE:
				return Regex.IsMatch(await MixedAddressing.VyosOpAsync(lab, port.Node, $"show interfaces ethernet {port.CliInterface}", cancellationToken).ConfigureAwait(false), ClabLabs.INTERFACE_ADMIN_UP, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
			default:
				return Regex.IsMatch(await MixedAddressing.LinuxAsync(lab, port.Node, $"ip -o link show {port.CliInterface}", cancellationToken).ConfigureAwait(false), ClabLabs.INTERFACE_ADMIN_UP, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
		}
	}

	/// <summary>Reads whether a port has carrier (the link to the other end is up), with the node's own tool.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="port">The port.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns><see langword="true"/> when the port is operationally up.</returns>
	public static async Task<bool> HasCarrierAsync(DeployedContainerLab lab, MixedPort port, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(port);

		switch (MixedLab.Node(port.Node).DeviceType)
		{
			case ClabLabs.FRR_DEVICE_TYPE:
				return (await MixedAddressing.FrrRunAsync(lab, port.Node, $"show interface {port.CliInterface}", cancellationToken).ConfigureAwait(false)).Contains("line protocol is up", StringComparison.Ordinal);
			case ClabLabs.SRL_DEVICE_TYPE:
				return Regex.IsMatch(await MixedAddressing.SrlRunAsync(lab, port.Node, $"info from state interface {port.CliInterface} oper-state", cancellationToken).ConfigureAwait(false), @"\boper-state\s+up\b", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
			case ClabLabs.VYOS_DEVICE_TYPE:
				return Regex.IsMatch(await MixedAddressing.VyosOpAsync(lab, port.Node, $"show interfaces ethernet {port.CliInterface}", cancellationToken).ConfigureAwait(false), ClabLabs.INTERFACE_LOWER_UP, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
			default:
				return Regex.IsMatch(await MixedAddressing.LinuxAsync(lab, port.Node, $"ip -o link show {port.CliInterface}", cancellationToken).ConfigureAwait(false), ClabLabs.INTERFACE_LOWER_UP, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
		}
	}

	/// <summary>Enables a port WITHOUT NetTiller, with the node's own means: the restore path of a test that failed halfway. Harmless when the port is already enabled.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="fixture">The fixture that describes the lab.</param>
	/// <param name="port">The port.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the port has been enabled.</returns>
	public static async Task ForceEnableAsync(DeployedContainerLab lab, MixedLab fixture, MixedPort port, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(fixture);
		ArgumentNullException.ThrowIfNull(port);

		switch (MixedLab.Node(port.Node).DeviceType)
		{
			case ClabLabs.FRR_DEVICE_TYPE:
				_ = await MixedAddressing.FrrConfigAsync(lab, port.Node, [$"interface {port.CliInterface}", "no shutdown"], cancellationToken).ConfigureAwait(false);
				break;
			case ClabLabs.SRL_DEVICE_TYPE:
				_ = await MixedAddressing.SrlScriptAsync(lab, port.Node, ["enter candidate private", $"set / interface {port.CliInterface} admin-state enable", "commit now"], cancellationToken).ConfigureAwait(false);
				break;
			case ClabLabs.VYOS_DEVICE_TYPE:
				using (MixedVyosClient vyos = MixedVyosClient.Create(lab, fixture))
				{
					await vyos.CommitAsync([$"delete interfaces ethernet {port.CliInterface} disable"], cancellationToken).ConfigureAwait(false);
				}

				break;
			default:
				_ = await MixedAddressing.LinuxAsync(lab, port.Node, $"ip link set dev {port.CliInterface} up", cancellationToken).ConfigureAwait(false);
				break;
		}
	}

	/// <summary>
	/// Takes a snapshot of one node's whole configuration, with the node's own tool, to compare with another taken later: SR Linux <c>info from running /</c>, FRR <c>show running-config</c>, VyOS
	/// <c>show configuration commands</c> (the set-format running configuration), and for a Linux host the IPv4 addresses and routes.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The snapshot text.</returns>
	public static Task<string> SnapshotAsync(DeployedContainerLab lab, string node, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);

		return MixedLab.Node(node).DeviceType switch
		{
			ClabLabs.FRR_DEVICE_TYPE => MixedAddressing.FrrRunAsync(lab, node, "show running-config", cancellationToken),
			ClabLabs.SRL_DEVICE_TYPE => MixedAddressing.SrlRunAsync(lab, node, "info from running /", cancellationToken),
			ClabLabs.VYOS_DEVICE_TYPE => MixedAddressing.VyosOpAsync(lab, node, "show configuration commands", cancellationToken),
			_ => MixedAddressing.LinuxAsync(lab, node, "ip -o -4 addr show; ip -4 route", cancellationToken),
		};
	}

	private static ConfigChangeV2 Change(MixedPort port, bool disable)
	{
		string name = port.CliInterface;
		IReadOnlyList<string> commands;
		bool commit = false;
		string? errorPattern = null;
		switch (MixedLab.Node(port.Node).DeviceType)
		{
			case ClabLabs.FRR_DEVICE_TYPE:
				commands = [$"interface {name}", disable ? "shutdown" : "no shutdown"];
				break;
			case ClabLabs.SRL_DEVICE_TYPE:
				commands = [$"set / interface {name} admin-state {(disable ? "disable" : "enable")}"];
				commit = true;
				break;
			case ClabLabs.VYOS_DEVICE_TYPE:
				commands = [disable ? $"set interfaces ethernet {name} disable" : $"delete interfaces ethernet {name} disable"];
				commit = true;
				break;
			default:
				commands = [$"ip link set dev {name} {(disable ? "down" : "up")}"];
				errorPattern = LINUX_ERROR_PATTERN;
				break;
		}

		return new ConfigChangeV2(commands)
		{
			CommitAfter = commit,
			ErrorPattern = errorPattern,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			SaveMode = ConfigPushSaveMode.None,
		};
	}
}
