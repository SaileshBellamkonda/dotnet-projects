#nullable enable

using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Wslc;

/// <summary>
/// Asks <c>wslc</c> about its engine.
/// </summary>
/// <param name="runner">The runner that starts the commands.</param>
internal sealed class WslcSystemCommands(ICliRunner runner) : IRuntimeSystemOperations
{
	/// <inheritdoc />
	/// <remarks><c>wslc</c> runs Linux containers only, so nothing is asked.</remarks>
	public Task<bool> IsWindowsEngineAsync(CancellationToken cancellationToken = default)
		=> Task.FromResult(false);

	/// <inheritdoc />
	public async Task<Models.SystemInfoResponse> GetInfoAsync(CancellationToken cancellationToken = default)
	{
		CliResult result = await WslcCli.RunAsync(runner, ["info", "--format", "json"], CliResource.Container, cancellationToken)
			.ConfigureAwait(false);

		return WslcJson.ParseInfo(result.OutputText);
	}

	/// <inheritdoc />
	public async Task<Models.VersionResponse> GetVersionAsync(CancellationToken cancellationToken = default)
	{
		CliResult result = await WslcCli.RunAsync(runner, ["version", "--format", "json"], CliResource.Container, cancellationToken)
			.ConfigureAwait(false);

		return WslcJson.ParseVersion(result.OutputText);
	}
}
