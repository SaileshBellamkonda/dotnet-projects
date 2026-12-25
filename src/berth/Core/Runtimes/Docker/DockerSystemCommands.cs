#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// The engine operations of the <c>docker</c> command.
/// </summary>
/// <param name="runner">The runner that starts the commands.</param>
internal sealed class DockerSystemCommands(ICliRunner runner) : IRuntimeSystemOperations
{
	/// <inheritdoc />
	public async Task<bool> IsWindowsEngineAsync(CancellationToken cancellationToken = default)
	{
		Models.VersionResponse version = await GetVersionAsync(cancellationToken)
			.ConfigureAwait(false);

		return version.Os?.Contains("windows", StringComparison.OrdinalIgnoreCase) == true;
	}

	/// <inheritdoc />
	public async Task<Models.SystemInfoResponse> GetInfoAsync(CancellationToken cancellationToken = default)
	{
		CliResult result = await DockerCli.RunAsync(runner, ["info", "--format", "{{json .}}"], CliResource.Container, cancellationToken)
			.ConfigureAwait(false);

		return DockerJson.ParseInfo(result.OutputText);
	}

	/// <inheritdoc />
	public async Task<Models.VersionResponse> GetVersionAsync(CancellationToken cancellationToken = default)
	{
		CliResult result = await DockerCli.RunAsync(runner, ["version", "--format", "{{json .}}"], CliResource.Container, cancellationToken)
			.ConfigureAwait(false);

		return DockerJson.ParseVersion(result.OutputText);
	}
}
