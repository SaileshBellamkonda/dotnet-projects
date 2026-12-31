// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Docker.DotNet;
using Docker.DotNet.Models;
using ContainerExecInspectResponse = Docker.DotNet.Models.ContainerExecInspectResponse;

namespace GoldBull.NetTiller.Protocol.RestConf.Live;

/// <summary>
/// One Arista cEOS node (containerlab kind <c>arista_ceos</c>) on an image the user imported from the cEOS-lab archive of their Arista account. After the boot the lab makes a self-signed certificate on the
/// node, turns RESTCONF on and creates a user with a random password.
/// </summary>
/// <remarks>
/// <para>
/// Written from the vendor documentation, not yet run against the image. Unverified: the parameters of the certificate command, that the control plane access list of the container lets port 6020 in, that
/// <c>Cli -c</c> takes several lines, the paths of the OpenConfig model and whether the node serves host-meta (the root path is set, so that it is not asked).
/// </para>
/// <para>
/// The pin is taken from the certificate the node presents on the published loopback port of the lab node that this run started. Against a device on a network, take the pin from a path you trust.
/// </para>
/// </remarks>
public sealed class CeosRestConfTarget : RestConfLiveTarget
{
	/// <summary>The default local tag of the cEOS image, the one the Gated router lab uses.</summary>
	internal const string DEFAULT_IMAGE = "nt-it-ceos:local";

	/// <summary>The environment variable that replaces <see cref="DEFAULT_IMAGE"/>.</summary>
	internal const string IMAGE_VARIABLE = "NETTILLER_IT_CEOS_IMAGE";

	private const string NODE = "r1";

	private const string USER = "nettiller";

	// The default port of RESTCONF on EOS.
	private const int RESTCONF_PORT = 6020;

	private static readonly TimeSpan _pause = TimeSpan.FromSeconds(5);

	/// <inheritdoc/>
	internal override string Image => Environment.GetEnvironmentVariable(IMAGE_VARIABLE) is { Length: > 0 } configured ? configured : DEFAULT_IMAGE;

	/// <inheritdoc/>
	internal override string Instructions =>
		$"Download the cEOS-lab archive (cEOS64-lab-<version>.tar.xz) from the software downloads of your Arista account and import it: docker import cEOS64-lab-<version>.tar.xz {DEFAULT_IMAGE}. Set {IMAGE_VARIABLE} to use another tag.";

	/// <inheritdoc/>
	internal override RestConfLiveModel Model { get; } = new(
		ModuleName: "openconfig-interfaces",
		ReadPath: "openconfig-system:system/config",
		ReadContains: "hostname",
		WritePath: "openconfig-interfaces:interfaces/interface=Management0/config/description",
		WriteBody: """{"openconfig-interfaces:description":"restconf-smoke"}""",
		WrittenContains: "restconf-smoke",
		PatchPath: "openconfig-interfaces:interfaces/interface=Management0/config",
		PatchTarget: "/description");

	/// <inheritdoc/>
	internal override async Task<RestConfLiveNode> StartAsync(CancellationToken cancellationToken)
	{
		ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("clab-nt-restconf-ceos")
			.AddNode(NODE, kind: "arista_ceos", image: Image, ports: [RESTCONF_PORT.ToString(CultureInfo.InvariantCulture)])
			.Build();
		DeployedContainerLab lab = await ContainerLabDeployLock.RunAsync(() => ContainerLabEnvironment.DeployAsync(topology, options: null, cancellationToken), cancellationToken);
		try
		{
			ContainerLabInspectResult inspected = await lab.InspectAsync(cancellationToken);
			string container = inspected.Nodes.Single().ContainerId ?? throw new InvalidOperationException("containerlab reported no container id for the node.");
			string password = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(18));
			await ConfigureAsync(container, password, cancellationToken);

			ContainerLabNodeEndpoint endpoint = lab.GetNodeEndpoint(NODE, RESTCONF_PORT);
			string pin = await ReadPinAsync(endpoint, cancellationToken);
			DeviceTarget target = new(endpoint.Host) { Port = endpoint.Port, Credentials = new DeviceCredentials(USER, password) };
			return new RestConfLiveNode(target, pin, RootPath: "/restconf", RestConfAuthenticationMode.Basic, [password], lab);
		}
		catch
		{
			await lab.DisposeAsync();
			throw;
		}
	}

	private static async Task ConfigureAsync(string container, string password, CancellationToken cancellationToken)
	{
		using DockerClient client = new DockerClientBuilder().Build();

		// The node takes no command until its agents run.
		while ((await RunAsync(client, container, "show version", cancellationToken)).ExitCode != 0)
		{
			await Task.Delay(_pause, cancellationToken);
		}

		string configuration = string.Join(
			'\n',
			"security pki certificate generate self-signed restconf.crt key restconf.key generate rsa 2048 validity 30 parameters common-name restconf",
			"configure",
			$"username {USER} privilege 15 secret {password}",
			"management security",
			"ssl profile restconf",
			"certificate restconf.crt key restconf.key",
			"management api restconf",
			"transport https default",
			"ssl profile restconf",
			"end");
		(long exitCode, string output) = await RunAsync(client, container, configuration, cancellationToken);

		// EOS starts an error line with '%'.
		Assert.True(exitCode == 0 && !output.Contains("% ", StringComparison.Ordinal), $"The RESTCONF configuration was not accepted: {output.Replace(password, "********", StringComparison.Ordinal)}");
	}

	private static async Task<(long ExitCode, string Output)> RunAsync(DockerClient client, string container, string commands, CancellationToken cancellationToken)
	{
		ContainerExecCreateResponse created = await client.Exec.CreateContainerExecAsync(
			container, new ContainerExecCreateParameters { Cmd = ["Cli", "-p", "15", "-c", commands], AttachStdout = true, AttachStderr = true }, cancellationToken);
		using MultiplexedStream stream = await client.Exec.StartContainerExecAsync(created.ID, new ContainerExecStartParameters(), cancellationToken);
		(string standardOutput, string standardError) = await stream.ReadOutputToEndAsync(cancellationToken);
		ContainerExecInspectResponse inspected = await client.Exec.InspectContainerExecAsync(created.ID, cancellationToken);
		return (inspected.ExitCode ?? -1, standardOutput + standardError);
	}

	// The server starts some seconds after the configuration.
	private static async Task<string> ReadPinAsync(ContainerLabNodeEndpoint endpoint, CancellationToken cancellationToken)
	{
		while (true)
		{
			try
			{
				string? pin = null;
				using TcpClient socket = new();
				await socket.ConnectAsync(endpoint.Host, endpoint.Port, cancellationToken);
#pragma warning disable CA5359 // nothing is sent over this connection: it only reads the certificate that is then pinned
				await using SslStream tls = new(socket.GetStream(), leaveInnerStreamOpen: false, (_, certificate, _, _) =>
				{
					pin = certificate is X509Certificate2 presented ? PinOf(presented) : null;
					return true;
				});
#pragma warning restore CA5359
				await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = endpoint.Host }, cancellationToken);
				return pin ?? throw new InvalidOperationException("The server presented no certificate.");
			}
			catch (Exception ex) when (ex is IOException or SocketException or AuthenticationException)
			{
				await Task.Delay(_pause, cancellationToken);
			}
		}
	}
}
