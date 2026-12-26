#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;

namespace GoldBull.Berth.Runtimes.Wslc;

/// <summary>
/// The volume operations of the <c>wslc</c> command.
/// </summary>
/// <param name="runner">The runner that starts the commands.</param>
internal sealed class WslcVolumeCommands(ICliRunner runner) : IRuntimeVolumeOperations
{
	// Without the type, inspect also answers with a container, image or network of the same name.
	private static readonly string[] Inspect = ["inspect", "--type", "volume"];

	/// <inheritdoc />
	public async Task<IReadOnlyList<Models.VolumeResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<string> inspections = await WslcCli.InspectListedAsync(runner, ["volume", "ls", "--quiet"], Inspect, filters, CliResource.Volume, cancellationToken)
			.ConfigureAwait(false);

		return [.. inspections.SelectMany(WslcJson.Elements).Select(DockerJson.ParseVolume)];
	}

	/// <inheritdoc />
	public async Task<Models.VolumeResponse> InspectAsync(string name, CancellationToken cancellationToken = default)
	{
		CliResult result = await RunAsync([.. Inspect, name], cancellationToken)
			.ConfigureAwait(false);

		return DockerJson.ParseVolume(WslcJson.Elements(result.OutputText).Single());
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

		CliResult result = await RunAsync(arguments, cancellationToken)
			.ConfigureAwait(false);

		return result.OutputText.Trim();
	}

	/// <inheritdoc />
	public async Task DeleteAsync(string name, CancellationToken cancellationToken = default)
	{
		try
		{
			_ = await RunAsync(["volume", "rm", name], cancellationToken)
				.ConfigureAwait(false);
		}
		catch (Models.DockerApiException exception) when (exception.StatusCode == HttpStatusCode.BadRequest)
		{
			// The texts of wslc for these differ from those of the other commands.
			if (exception.Message.Contains("Volume not found:", StringComparison.Ordinal))
			{
				throw new Models.DockerApiException(HttpStatusCode.NotFound, exception.Message);
			}

			if (exception.Message.Contains("' is in use.", StringComparison.Ordinal))
			{
				throw new Models.DockerApiException(HttpStatusCode.Conflict, exception.Message);
			}

			throw;
		}
	}

	private Task<CliResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
		=> WslcCli.RunAsync(runner, arguments, CliResource.Volume, cancellationToken);
}
