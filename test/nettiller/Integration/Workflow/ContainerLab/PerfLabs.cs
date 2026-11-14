// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The lab of the FRRouting performance baseline: one real FRR node and nothing else, under a lab name of its own so that it never collides with <see cref="FrrLab"/> when another run is using that one.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class FrrPerfLab : ClabLabFixture
{
	/// <summary>The name of the FRR node.</summary>
	internal const string NODE = "frr1";

	/// <summary>Gets the password of the <c>admin</c> user, generated per fixture.</summary>
	public string Password { get; } = ClabLabs.NewPassword();

	/// <inheritdoc/>
	protected override ContainerLabTopology BuildTopology() => ContainerLabTopologyBuilder.Create("clab-nt-perf-frr").AddFrrNode(NODE).Build();

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		_ = await ClabLabs.PrepareFrrAsync(lab, NODE, Password, cancellationToken).ConfigureAwait(false);
		_ = await ClabLabs.WaitForSshAsync(lab, NODE, ClabLabs.FRR_SSH_PORT, cancellationToken: cancellationToken).ConfigureAwait(false);
	}
}

/// <summary>
/// The lab of the Nokia SR Linux performance baseline: one real SR Linux node under a lab name of its own.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class SrlPerfLab : ClabLabFixture
{
	/// <summary>The name of the SR Linux node.</summary>
	internal const string NODE = "srl1";

	/// <inheritdoc/>
	protected override ContainerLabTopology BuildTopology() => ContainerLabTopologyBuilder.Create("clab-nt-perf-srl").AddSrlNode(NODE).Build();

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken) =>
		_ = await ClabLabs.WaitForSshAsync(lab, NODE, ClabLabs.SRL_SSH_PORT, cancellationToken: cancellationToken).ConfigureAwait(false);
}

/// <summary>
/// The lab of the VyOS performance baseline: one real VyOS node under a lab name of its own. The image is resolved like the one of <see cref="VyosLab"/> (<c>NETTILLER_IT_VYOS_IMAGE</c> or the default).
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class VyosPerfLab : ClabLabFixture
{
	/// <summary>The name of the VyOS node.</summary>
	internal const string NODE = "n1";

	/// <inheritdoc/>
	protected override async Task<ContainerLabTopology> BuildTopologyAsync(CancellationToken cancellationToken)
	{
		string image = await ClabLabs.ResolveVyosImageAsync(cancellationToken).ConfigureAwait(false);
		return ContainerLabTopologyBuilder.Create("clab-nt-perf-vyos").AddVyosNode(NODE, image).Build();
	}

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken) =>
		_ = await ClabLabs.WaitForSshAsync(lab, NODE, ClabLabs.VYOS_SSH_PORT, cancellationToken: cancellationToken).ConfigureAwait(false);
}
