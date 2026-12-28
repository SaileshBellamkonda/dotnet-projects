#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using GoldBull.Berth.Models;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Networking;

/// <summary>
/// A container of a network: the engine it runs on, the names it answers to and the ports it publishes.
/// </summary>
/// <param name="Id">The container id.</param>
/// <param name="Runtime">The engine the container runs on.</param>
/// <param name="Names">The names other containers of the network call it by.</param>
/// <param name="Ports">The published ports.</param>
/// <param name="Address">The address of the container on the network, when the engine reports one.</param>
internal sealed record ServiceMember(string Id, IContainerRuntime Runtime, IReadOnlyList<string> Names, IReadOnlyList<ServicePort> Ports, string? Address = null)
{
	/// <summary>
	/// Describes a started container, whose published ports the engine has assigned.
	/// </summary>
	/// <param name="runtime">The engine the container runs on.</param>
	/// <param name="container">What the engine reports about the container.</param>
	/// <param name="network">The name of the network.</param>
	/// <param name="aliases">The network aliases the container was created with.</param>
	/// <returns>The member.</returns>
	public static ServiceMember From(IContainerRuntime runtime, ContainerInspectResponse container, string network, IEnumerable<string> aliases)
	{
		ArgumentNullException.ThrowIfNull(runtime);
		ArgumentNullException.ThrowIfNull(container);
		ArgumentException.ThrowIfNullOrEmpty(network);
		ArgumentNullException.ThrowIfNull(aliases);
		ArgumentException.ThrowIfNullOrEmpty(container.ID, nameof(container));

		string[] names = aliases.Prepend(container.Name?.TrimStart('/') ?? string.Empty)
			.Where(static name => name.Length > 0)
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToArray();

		List<ServicePort> ports = [];

		foreach ((string key, IList<PortBinding> bindings) in container.NetworkSettings?.Ports ?? new Dictionary<string, IList<PortBinding>>(StringComparer.Ordinal))
		{
			// The key is "80/tcp". An exposed port that is not published has no binding.
			string[] parts = key.Split('/');

			if (bindings is { Count: > 0 }
				&& ushort.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out ushort containerPort)
				&& ushort.TryParse(bindings[0].HostPort, NumberStyles.None, CultureInfo.InvariantCulture, out ushort hostPort))
			{
				ports.Add(new ServicePort(containerPort, parts.Length > 1 ? parts[1] : "tcp", hostPort));
			}
		}

		string? address = container.NetworkSettings?.Networks is { } networks && networks.TryGetValue(network, out EndpointSettings? endpoint)
			? endpoint.IPAddress
			: null;

		return new ServiceMember(container.ID, runtime, names, [.. ports.OrderBy(static port => port.ContainerPort)], address);
	}
}
