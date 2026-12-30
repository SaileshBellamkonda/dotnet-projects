// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Docker.DotNet;
using Docker.DotNet.Models;

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;
using ImageInspectResponse = Docker.DotNet.Models.ImageInspectResponse;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The shared lab of <see cref="VyosContainerLabTests"/>: one real VyOS node (<c>n1</c>, <c>kind: vyosnetworks_vyos</c>) and one Alpine peer (<c>n2</c>) joined by one veth link per PortDown test
/// (<c>n1:ethK</c> — <c>n2:ethK</c>).
/// </summary>
/// <remarks>
/// <para>
/// The image is resolved by <see cref="ClabLabs.ResolveVyosImageAsync(CancellationToken)"/>: <c>NETTILLER_IT_VYOS_IMAGE</c> or the default <c>ghcr.io/gold-bull/vyos-stream:latest</c>; an image the registry denies or does not
/// know skips the tests, anything else (a malformed override, a node that does not boot) fails them. The digest of the image that really ran is recorded in <see cref="ImageDescription"/>, because <c>:latest</c> moves.
/// </para>
/// <para>
/// The tests share the node, so each owns what it touches: the PortDown tests one link each (<see cref="DIAGNOSE_INTERFACE"/>, <see cref="STILL_DOWN_INTERFACE"/>, <see cref="RESTORED_INTERFACE"/>), the others a description on the
/// loopback or a service of their own, and every test that changes the running configuration puts it back in a <c>finally</c>.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class VyosLab : ClabLabFixture
{
	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the diagnose-only PortDown tests own.</summary>
	internal const string DIAGNOSE_INTERFACE = "eth1";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the remediation test whose peer stays down owns.</summary>
	internal const string STILL_DOWN_INTERFACE = "eth2";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the remediation test whose peer comes back owns.</summary>
	internal const string RESTORED_INTERFACE = "eth3";

	/// <summary>An interface <c>n1</c> does not have.</summary>
	internal const string MISSING_INTERFACE = "eth9";

	/// <summary>The node name of the VyOS router.</summary>
	internal const string NODE = "n1";

	/// <summary>The node name of the Alpine peer.</summary>
	internal const string PEER = "n2";

	/// <summary>Gets the image the lab runs, as the node's reference (empty until the lab is built).</summary>
	public string Image { get; private set; } = string.Empty;

	/// <summary>Gets what the Docker engine says about the image that ran: its id, its repository digests and its creation time.</summary>
	public string ImageDescription { get; private set; } = string.Empty;

	/// <inheritdoc/>
	protected override async Task<ContainerLabTopology> BuildTopologyAsync(CancellationToken cancellationToken)
	{
		// A skip (denied or unknown image) passes through the fixture as a skip of every test of the class.
		Image = await ClabLabs.ResolveVyosImageAsync(cancellationToken).ConfigureAwait(false);
		ImageDescription = await DescribeImageAsync(Image, cancellationToken).ConfigureAwait(false);

		return ContainerLabTopologyBuilder.Create("clab-nt-vyos")
			.AddVyosNode(NODE, Image)
			.AddAlpineNode(PEER)
			.AddLink($"{NODE}:{DIAGNOSE_INTERFACE}", $"{PEER}:{DIAGNOSE_INTERFACE}")
			.AddLink($"{NODE}:{STILL_DOWN_INTERFACE}", $"{PEER}:{STILL_DOWN_INTERFACE}")
			.AddLink($"{NODE}:{RESTORED_INTERFACE}", $"{PEER}:{RESTORED_INTERFACE}")
			.Build();
	}

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken) =>
		_ = await ClabLabs.WaitForSshAsync(lab, NODE, ClabLabs.VYOS_SSH_PORT, cancellationToken: cancellationToken).ConfigureAwait(false);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client is disposed by the using declaration.")]
	private static async Task<string> DescribeImageAsync(string reference, CancellationToken cancellationToken)
	{
		using DockerClient client = new DockerClientBuilder().Build();
		ImageInspectResponse inspect = await client.Images.InspectImageAsync(reference, cancellationToken).ConfigureAwait(false);
		string digests = inspect.RepoDigests is { Count: > 0 } repoDigests ? string.Join(", ", repoDigests) : "(no repository digest: a local image)";
		return string.Create(CultureInfo.InvariantCulture, $"{reference} id={inspect.ID} digests=[{digests}] created={inspect.Created:O}");
	}
}
