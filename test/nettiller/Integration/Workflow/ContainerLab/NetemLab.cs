// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The shared lab of <see cref="NetemContainerLabTests"/>: the bastion-and-device shape of <see cref="BastionLab"/> with three data links, two for the tests and one the capability probe uses (see <see cref="NetemProbe"/>).
/// </summary>
/// <remarks>
/// After the lab is prepared the fixture probes once whether the host kernel can impair a link with <c>netem</c> and keeps the answer in <see cref="SkipReason"/>; every test of the class skips with it. A lab that
/// deploys but cannot be impaired is not a failure: the capability belongs to the host's kernel, not to Docker.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class NetemLab : BastionLab
{
	/// <summary>The link the moderate-delay test owns.</summary>
	internal const int MODERATE_LINK = 0;

	/// <summary>The link the delay-above-the-timeouts test owns.</summary>
	internal const int HIGH_LINK = 1;

	/// <summary>The link the capability probe impairs (and resets).</summary>
	internal const int PROBE_LINK = 2;

	/// <summary>Initializes a new instance of the <see cref="NetemLab"/> class.</summary>
	public NetemLab()
		: base("clab-nt-netem", 3)
	{
	}

	/// <summary>Gets why the host cannot impair a link with netem, or <see langword="null"/> when it can; set when the lab is prepared.</summary>
	public string? SkipReason { get; private set; }

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		await base.PrepareAsync(lab, cancellationToken).ConfigureAwait(false);
		SkipReason = await NetemProbe.ProbeAsync(lab, DEVICE, Interface(PROBE_LINK), DEVICE, BastionAddress(PROBE_LINK), cancellationToken).ConfigureAwait(false);
	}
}
