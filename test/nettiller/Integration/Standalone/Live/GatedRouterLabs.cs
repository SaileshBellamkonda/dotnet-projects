// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Xunit.Sdk;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The labs of the opt-in Gated tier (trait <c>Lab=Gated</c>): one router node whose image no registry serves, because the vendor hands it out only to an account. The user puts the image into the local image store
/// under a tag of this repository's naming, and the lab runs it from there.
/// </summary>
/// <remarks>
/// <para>
/// The skip-vs-fail rule is that of the VyOS-optional precedent (<c>docs/dev/containerlab/testing.md</c> section 11.2), without the pull: an image tag that is absent from the local image store skips every test of the class, with the
/// instructions to import or build it in the skip reason; an image that is present but whose lab fails to deploy, whose SSH port never answers, or whose router never answers a login and a show command, fails every test
/// of the class. The image is never pulled, so the tier needs no network and no registry account.
/// </para>
/// <para>
/// CI never selects the tier: the catch-all legs of the workflow exclude <c>Lab=Gated</c> and no leg has it, and the architecture tests fail when a filter would select it. The classes are run by hand, with
/// <c>--filter-trait "Lab=Gated"</c>, under the Docker wrapper of the live tier.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public abstract class GatedRouterLab : RouterLab
{
	private static readonly TimeSpan _answerDeadline = TimeSpan.FromMinutes(3);

	private static readonly TimeSpan _answerPause = TimeSpan.FromSeconds(5);

	// The output parser of a container that uses TextExtract with the default templates of the umbrella package: the Arista and Cisco templates are in their own packages, not in the engine, which carries none.
	private static readonly Lazy<ICliOutputParser> _parser = new(static () =>
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddEveryTemplate());
		return services.BuildServiceProvider().GetRequiredService<ICliOutputParser>();
	});

	/// <summary>Initializes a new instance of the <see cref="GatedRouterLab"/> class on the real Docker engine.</summary>
	protected GatedRouterLab()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="GatedRouterLab"/> class on the given environment.</summary>
	/// <param name="environment">The environment.</param>
	internal GatedRouterLab(RouterLabEnvironment environment)
		: base(environment)
	{
	}

	/// <summary>Gets the output parser that the rows give their sessions.</summary>
	/// <value>The parser.</value>
	internal static ICliOutputParser Parser => _parser.Value;

	/// <summary>Copies the options of a node and gives the copy the output parser of the product (the bundled templates and the default templates of the umbrella package), as the rows that read a templated command need it.</summary>
	/// <param name="connection">The options of the node.</param>
	/// <returns>The options of a session that parses.</returns>
	internal static DeviceConnectionOptions WithOutputParser(DeviceConnectionOptions connection)
	{
		ArgumentNullException.ThrowIfNull(connection);

		return new DeviceConnectionOptions
		{
			Host = connection.Host,
			Port = connection.Port,
			DeviceType = connection.DeviceType,
			Username = connection.Username,
			Password = connection.Password,
			Transport = connection.Transport,
			ConnectionTimeout = connection.ConnectionTimeout,
			ReadTimeout = connection.ReadTimeout,
			ConfigReadTimeout = connection.ConfigReadTimeout,
			SessionCloseTimeout = connection.SessionCloseTimeout,
			DriverRegistry = connection.DriverRegistry,
			OutputParser = _parser.Value,
		};
	}

	/// <summary>Gets what asks the local image store whether an image is present; the hermetic tests replace it so that no Docker engine is touched.</summary>
	internal Func<string, CancellationToken, Task<bool>> ImageExists { get; init; } = LiveImage.ExistsAsync;

	/// <summary>Gets the image reference the lab runs: the override of <see cref="ImageVariable"/>, or the default local tag of the lab.</summary>
	internal abstract string Image { get; }

	/// <summary>Gets the name of the environment variable that replaces the default image tag.</summary>
	internal abstract string ImageVariable { get; }

	/// <summary>Describes how to put the image into the local image store under a tag.</summary>
	/// <param name="reference">The tag the lab looks for.</param>
	/// <returns>The instructions, as one or two sentences for the skip reason.</returns>
	internal abstract string Instructions(string reference);

	/// <summary>Builds the topology on an image that is known to be present.</summary>
	/// <param name="image">The image reference.</param>
	/// <returns>The topology.</returns>
	internal abstract ContainerLabTopology TopologyFor(string image);

	/// <summary>Describes the node to the tests once the router is reachable.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="endpoint">The published SSH endpoint of the node.</param>
	/// <param name="image">The description of the image that ran, for the test output.</param>
	/// <returns>The node.</returns>
	internal abstract RouterNode Describe(DeployedContainerLab lab, ContainerLabNodeEndpoint endpoint, string image);

	/// <inheritdoc/>
	internal override async Task<ContainerLabTopology> BuildTopologyAsync(CancellationToken cancellationToken)
	{
		string reference = Image;
		LiveImageResolution resolution = await LiveImage.ResolveLocalAsync(reference, Instructions(reference) + $" Set {ImageVariable} to use another tag.", ImageExists, cancellationToken).ConfigureAwait(false);
		Assert.SkipUnless(resolution.IsAvailable, resolution.UnavailableReason ?? $"The image '{reference}' is not available.");
		return TopologyFor(reference);
	}

	/// <summary>
	/// Waits until the router answers a login and its show command through the public API, and describes it. The SSH banner is no proof that the router is ready: the image has booted and started its SSH server,
	/// but a router can still refuse logins or show commands while its management agents start. Whatever goes wrong until the deadline fails the tests of the class, because the image is present.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="endpoint">The published SSH endpoint of the node.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The node.</returns>
	/// <exception cref="XunitException">The router did not answer a login and a show command within three minutes.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever goes wrong until the router answers is retried and, at the deadline, reported with its message as the failure of the class.")]
	internal sealed override async Task<RouterNode> CreateNodeAsync(DeployedContainerLab lab, ContainerLabNodeEndpoint endpoint, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(endpoint);

		string image = await LiveImage.DescribeAsync(Image, cancellationToken).ConfigureAwait(false);
		RouterNode router = Describe(lab, endpoint, image);
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_answerDeadline);
		Exception? last = null;
		while (!cancellationToken.IsCancellationRequested)
		{
			try
			{
				DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token).ConfigureAwait(false);
				try
				{
					CommandResult result = await session.SendCommandAsync(router.Node.ShowCommand, null, limit.Token).ConfigureAwait(false);
					if (!string.IsNullOrWhiteSpace(result.Output))
					{
						return router;
					}

					last = new InvalidOperationException($"`{router.Node.ShowCommand}` printed nothing.");
				}
				finally
				{
					await session.DisposeAsync().ConfigureAwait(false);
				}
			}
			catch (Exception ex) when (ex is not OutOfMemoryException && !cancellationToken.IsCancellationRequested)
			{
				last = ex;
			}

			if (limit.IsCancellationRequested)
			{
				break;
			}

			try
			{
				await Task.Delay(_answerPause, limit.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
			{
				break;
			}
		}

		cancellationToken.ThrowIfCancellationRequested();
		throw new XunitException($"The {Family} router at {endpoint.Host}:{endpoint.Port} accepted SSH connections but did not answer a login and `{router.Node.ShowCommand}` within {_answerDeadline.TotalMinutes:F0} minutes: {last?.GetType().Name}: {last?.Message}", last);
	}
}

/// <summary>
/// The Arista cEOS lab of the Gated tier: one cEOS node (kind <c>arista_ceos</c>) on an image the user imported from the cEOS-lab archive of their Arista account. The kind's default startup configuration gives the node
/// its node name as host name and an <c>admin</c> user of privilege 15, so the login lands at the privileged prompt.
/// </summary>
/// <remarks>
/// <para>
/// Written from the driver and the vendor documentation, not yet run against the image. The facts about the image come from the containerlab pages for the kind (kind name, <c>admin</c>/<c>admin</c>, the host name taken from
/// the node name, the <c>docker import</c> of the archive) and from the default startup configuration of the kind (<c>hostname</c>, <c>username admin privilege 15</c>). That the SSH server listens on port 22 of the container,
/// and that the connection table of the container (<c>/proc/net/tcp</c>) shows its sessions, are not stated by those pages and are unverified.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class CeosRouterLab : GatedRouterLab
{
	/// <summary>The default local tag of the cEOS image: the tag the user gives the image when importing the archive.</summary>
	internal const string DEFAULT_IMAGE = "nt-it-ceos:local";

	/// <summary>The environment variable that replaces <see cref="DEFAULT_IMAGE"/>.</summary>
	internal const string IMAGE_VARIABLE = "NETTILLER_IT_CEOS_IMAGE";

	/// <summary>The containerlab kind of the node.</summary>
	internal const string KIND = "arista_ceos";

	/// <summary>The NetTiller device type of the node.</summary>
	internal const string DEVICE_TYPE = "arista_eos";

	/// <summary>The login user of the kind's default startup configuration.</summary>
	internal const string USER = "admin";

	/// <summary>The login password of the kind. It is a substring of ordinary output (<c>admin</c>), so the engine masks it wherever it scrubs device text.</summary>
	internal const string PASSWORD = "admin";

	/// <summary>Initializes a new instance of the <see cref="CeosRouterLab"/> class on the real Docker engine.</summary>
	public CeosRouterLab()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="CeosRouterLab"/> class on the given environment.</summary>
	/// <param name="environment">The environment.</param>
	internal CeosRouterLab(RouterLabEnvironment environment)
		: base(environment)
	{
	}

	/// <inheritdoc/>
	internal override string Family => DEVICE_TYPE;

	/// <inheritdoc/>
	internal override string Image => ResolveImageReference(Environment.GetEnvironmentVariable);

	/// <inheritdoc/>
	internal override string ImageVariable => IMAGE_VARIABLE;

	/// <summary>Reads the image reference from an environment.</summary>
	/// <param name="getVariable">Reads an environment variable; returns <see langword="null"/> when it is not set.</param>
	/// <returns>The value of <see cref="IMAGE_VARIABLE"/> when it is set and not empty, otherwise <see cref="DEFAULT_IMAGE"/>.</returns>
	internal static string ResolveImageReference(Func<string, string?> getVariable)
	{
		ArgumentNullException.ThrowIfNull(getVariable);

		return getVariable(IMAGE_VARIABLE) is { Length: > 0 } configured ? configured : DEFAULT_IMAGE;
	}

	/// <summary>Builds the topology on an image that is known to be present (the hermetic tests use it without Docker): one <c>arista_ceos</c> node whose SSH port is published, no peer and no link.</summary>
	/// <param name="image">The image reference.</param>
	/// <returns>The topology.</returns>
	internal static ContainerLabTopology Topology(string image) =>
		ContainerLabTopologyBuilder.Create("clab-nt-live-ceos")
			.AddNode(NODE, kind: KIND, image: image, ports: [SSH_PORT.ToString(CultureInfo.InvariantCulture)])
			.Build();

	/// <inheritdoc/>
	internal override string Instructions(string reference) =>
		$"Download the cEOS-lab archive (cEOS64-lab-<version>.tar.xz) from the software downloads of your Arista account and import it under this tag: docker import cEOS64-lab-<version>.tar.xz {reference}.";

	/// <inheritdoc/>
	internal override ContainerLabTopology TopologyFor(string image) => Topology(image);

	/// <inheritdoc/>
	internal override RouterNode Describe(DeployedContainerLab lab, ContainerLabNodeEndpoint endpoint, string image) =>
		new(lab, LiveNode.ForLabRouter(Family, endpoint.Host, endpoint.Port, DEVICE_TYPE, USER, PASSWORD, "show version"), image, "cat /proc/net/tcp /proc/net/tcp6");
}

/// <summary>
/// The Cisco IOL lab of the Gated tier: one IOL router (kind <c>cisco_iol</c>, the layer-3 image) in the container that vrnetlab builds around the IOL binary of the user's Cisco account. The kind's default startup
/// configuration has an <c>admin</c> user of privilege 15 and an SSH server on the virtual terminal lines, so the login lands at the privileged prompt.
/// </summary>
/// <remarks>
/// <para>
/// Written from the driver and the vendor documentation, not yet run against the image. The facts about the image come from the containerlab page for the kind (kind name, <c>admin</c>/<c>admin</c>, an SSH server in the
/// default startup configuration), from its default startup template (<c>hostname</c>, <c>username admin privilege 15</c>, <c>ip ssh version 2</c>, <c>transport input ssh</c>, the management interface in the VRF
/// <c>clab-mgmt</c>) and from the vrnetlab instructions for the build. That the host name is the node name, that port 22 of the container reaches the router's SSH server, and that the connection table of the
/// container (<c>/proc/net/tcp</c>) shows its sessions, are not stated and are unverified.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class IolRouterLab : GatedRouterLab
{
	/// <summary>The default local tag of the IOL image: the tag the user gives the image that vrnetlab built.</summary>
	internal const string DEFAULT_IMAGE = "nt-it-iol:local";

	/// <summary>The environment variable that replaces <see cref="DEFAULT_IMAGE"/>.</summary>
	internal const string IMAGE_VARIABLE = "NETTILLER_IT_IOL_IMAGE";

	/// <summary>The containerlab kind of the node.</summary>
	internal const string KIND = "cisco_iol";

	/// <summary>The NetTiller device type of the node.</summary>
	internal const string DEVICE_TYPE = "cisco_ios";

	/// <summary>The login user of the kind's default startup configuration.</summary>
	internal const string USER = "admin";

	/// <summary>The login password of the kind. It is a substring of ordinary output (<c>admin</c>), so the engine masks it wherever it scrubs device text.</summary>
	internal const string PASSWORD = "admin";

	/// <summary>The VRF in which the default startup configuration puts the management interface.</summary>
	internal const string MGMT_VRF = "clab-mgmt";

	/// <summary>Initializes a new instance of the <see cref="IolRouterLab"/> class on the real Docker engine.</summary>
	public IolRouterLab()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="IolRouterLab"/> class on the given environment.</summary>
	/// <param name="environment">The environment.</param>
	internal IolRouterLab(RouterLabEnvironment environment)
		: base(environment)
	{
	}

	/// <inheritdoc/>
	internal override string Family => DEVICE_TYPE;

	/// <inheritdoc/>
	internal override string Image => ResolveImageReference(Environment.GetEnvironmentVariable);

	/// <inheritdoc/>
	internal override string ImageVariable => IMAGE_VARIABLE;

	/// <summary>Reads the image reference from an environment.</summary>
	/// <param name="getVariable">Reads an environment variable; returns <see langword="null"/> when it is not set.</param>
	/// <returns>The value of <see cref="IMAGE_VARIABLE"/> when it is set and not empty, otherwise <see cref="DEFAULT_IMAGE"/>.</returns>
	internal static string ResolveImageReference(Func<string, string?> getVariable)
	{
		ArgumentNullException.ThrowIfNull(getVariable);

		return getVariable(IMAGE_VARIABLE) is { Length: > 0 } configured ? configured : DEFAULT_IMAGE;
	}

	/// <summary>Builds the topology on an image that is known to be present (the hermetic tests use it without Docker): one <c>cisco_iol</c> node (the layer-3 image, so no <c>type</c>) whose SSH port is published, no peer and no link.</summary>
	/// <param name="image">The image reference.</param>
	/// <returns>The topology.</returns>
	internal static ContainerLabTopology Topology(string image) =>
		ContainerLabTopologyBuilder.Create("clab-nt-live-iol")
			.AddNode(NODE, kind: KIND, image: image, ports: [SSH_PORT.ToString(CultureInfo.InvariantCulture)])
			.Build();

	/// <inheritdoc/>
	internal override string Instructions(string reference) =>
		$"Build the image from the IOL binary of your Cisco account with vrnetlab (the cisco/iol directory of srl-labs/vrnetlab: copy the IOL file into it and run make docker-image), then give the result this tag: docker tag vrnetlab/cisco_iol:<tag> {reference}.";

	/// <inheritdoc/>
	internal override ContainerLabTopology TopologyFor(string image) => Topology(image);

	/// <inheritdoc/>
	internal override RouterNode Describe(DeployedContainerLab lab, ContainerLabNodeEndpoint endpoint, string image) =>
		new(lab, LiveNode.ForLabRouter(Family, endpoint.Host, endpoint.Port, DEVICE_TYPE, USER, PASSWORD, "show version"), image, "cat /proc/net/tcp /proc/net/tcp6");
}

/// <summary>Reads an export of a router configuration line by line, for the rows that compare two exports.</summary>
internal static class ExportLines
{
	/// <summary>Splits an export into lines.</summary>
	/// <param name="text">The text of the export.</param>
	/// <returns>The lines without their line ends.</returns>
	public static string[] Of(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return [.. text.Split('\n').Select(static line => line.TrimEnd('\r'))];
	}

	/// <summary>Finds the first line at which two texts differ.</summary>
	/// <param name="left">The lines of the first text.</param>
	/// <param name="right">The lines of the second text.</param>
	/// <returns>The zero-based index of the first line that differs, or the length of the shorter text when one is a prefix of the other; -1 when they are equal. The result is a number so that a failure never prints a line.</returns>
	public static int FirstDifference(string[] left, string[] right)
	{
		ArgumentNullException.ThrowIfNull(left);
		ArgumentNullException.ThrowIfNull(right);

		int common = Math.Min(left.Length, right.Length);
		for (int index = 0; index < common; index++)
		{
			if (!string.Equals(left[index], right[index], StringComparison.Ordinal))
			{
				return index;
			}
		}

		return left.Length == right.Length ? -1 : common;
	}
}
