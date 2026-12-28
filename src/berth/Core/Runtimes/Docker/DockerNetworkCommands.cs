#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// The network operations of the <c>docker</c> command.
/// </summary>
/// <param name="runner">The runner that starts the commands.</param>
internal sealed class DockerNetworkCommands(ICliRunner runner) : IRuntimeNetworkOperations
{
	private static readonly string[] Inspect = ["network", "inspect", "--format", "{{json .}}"];

	/// <inheritdoc />
	public async Task<IReadOnlyList<Models.NetworkResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default)
	{
		string[] networks = await DockerCli.InspectListedAsync(runner, ["network", "ls", "--no-trunc", "--quiet"], Inspect, filters, CliResource.Network, cancellationToken)
			.ConfigureAwait(false);

		return [.. networks.Select(DockerJson.ParseNetwork)];
	}

	/// <inheritdoc />
	public async Task<Models.NetworkResponse> InspectAsync(string id, CancellationToken cancellationToken = default)
	{
		CliResult result = await DockerCli.RunAsync(runner, [.. Inspect, id], CliResource.Network, cancellationToken)
			.ConfigureAwait(false);

		return DockerJson.ParseNetwork(DockerCli.Lines(result.OutputText)[0]);
	}

	/// <inheritdoc />
	public async Task<(IPAddress Gateway, IPNetwork Subnet)> GetAddressAsync(string id, CancellationToken cancellationToken = default)
	{
		CliResult result = await DockerCli.RunAsync(runner, ["network", "inspect", "--format", "{{json .IPAM.Config}}", id], CliResource.Network, cancellationToken)
			.ConfigureAwait(false);

		using JsonDocument document = JsonDocument.Parse(result.OutputText);

		if (document.RootElement.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement config in document.RootElement.EnumerateArray())
			{
				if (IPAddress.TryParse(DockerJson.String(config, "Gateway"), out IPAddress? gateway)
					&& IPNetwork.TryParse(DockerJson.String(config, "Subnet"), out IPNetwork subnet))
				{
					return (gateway, subnet);
				}
			}
		}

		throw new InvalidOperationException($"The network '{id}' reports no gateway and subnet: {result.OutputText.Trim()}");
	}

	/// <inheritdoc />
	public async Task<string> CreateAsync(Models.NetworksCreateParameters parameters, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(parameters);
		ArgumentException.ThrowIfNullOrEmpty(parameters.Name, nameof(parameters));

		List<string> arguments = ["network", "create"];

		if (!string.IsNullOrEmpty(parameters.Driver))
		{
			arguments.AddRange(["--driver", parameters.Driver]);
		}

		foreach ((string name, string value) in parameters.Options ?? new Dictionary<string, string>())
		{
			arguments.AddRange(["--opt", $"{name}={value}"]);
		}

		foreach ((string name, string value) in parameters.Labels)
		{
			arguments.AddRange(["--label", $"{name}={value}"]);
		}

		arguments.Add(parameters.Name);

		CliResult result = await DockerCli.RunAsync(runner, arguments, CliResource.Network, cancellationToken)
			.ConfigureAwait(false);

		return result.OutputText.Trim();
	}

	/// <inheritdoc />
	public Task DeleteAsync(string id, CancellationToken cancellationToken = default)
		=> DockerCli.RunAsync(runner, ["network", "rm", id], CliResource.Network, cancellationToken);

	/// <inheritdoc />
	public Task ConnectAsync(string networkId, string containerId, CancellationToken cancellationToken = default)
		=> DockerCli.RunAsync(runner, ["network", "connect", networkId, containerId], CliResource.Network, cancellationToken);
}
