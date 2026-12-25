#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// The volume operations of the <c>docker</c> command.
/// </summary>
/// <param name="runner">The runner that starts the commands.</param>
internal sealed class DockerVolumeCommands(ICliRunner runner) : IRuntimeVolumeOperations
{
	private static readonly string[] Inspect = ["volume", "inspect", "--format", "{{json .}}"];

	/// <inheritdoc />
	public async Task<IReadOnlyList<Models.VolumeResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default)
	{
		string[] volumes = await DockerCli.InspectListedAsync(runner, ["volume", "ls", "--quiet"], Inspect, filters, CliResource.Volume, cancellationToken)
			.ConfigureAwait(false);

		return [.. volumes.Select(DockerJson.ParseVolume)];
	}

	/// <inheritdoc />
	public async Task<Models.VolumeResponse> InspectAsync(string name, CancellationToken cancellationToken = default)
	{
		CliResult result = await DockerCli.RunAsync(runner, [.. Inspect, name], CliResource.Volume, cancellationToken)
			.ConfigureAwait(false);

		return DockerJson.ParseVolume(DockerCli.Lines(result.OutputText)[0]);
	}

	/// <inheritdoc />
	public async Task<string> CreateAsync(Models.VolumesCreateParameters parameters, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(parameters);

		List<string> arguments = ["volume", "create"];

		foreach ((string name, string value) in parameters.Labels)
		{
			arguments.AddRange(["--label", $"{name}={value}"]);
		}

		if (!string.IsNullOrEmpty(parameters.Name))
		{
			arguments.Add(parameters.Name);
		}

		CliResult result = await DockerCli.RunAsync(runner, arguments, CliResource.Volume, cancellationToken)
			.ConfigureAwait(false);

		return result.OutputText.Trim();
	}

	/// <inheritdoc />
	public Task DeleteAsync(string name, CancellationToken cancellationToken = default)
		=> DockerCli.RunAsync(runner, ["volume", "rm", name], CliResource.Volume, cancellationToken);
}
