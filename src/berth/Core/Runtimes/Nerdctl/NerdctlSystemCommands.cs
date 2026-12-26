#nullable enable

using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;

namespace GoldBull.Berth.Runtimes.Nerdctl;

/// <summary>
/// Reports on the engine behind <c>nerdctl</c>.
/// </summary>
/// <param name="runner">The runner that starts the commands.</param>
internal sealed class NerdctlSystemCommands(ICliRunner runner) : IRuntimeSystemOperations
{
	private const string DefaultRegistry = "https://index.docker.io/v1/";

	private readonly DockerSystemCommands _docker = new(runner);

	/// <inheritdoc />
	public Task<bool> IsWindowsEngineAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);

	/// <inheritdoc />
	public async Task<Models.SystemInfoResponse> GetInfoAsync(CancellationToken cancellationToken = default)
	{
		Models.SystemInfoResponse info = await _docker.GetInfoAsync(cancellationToken)
			.ConfigureAwait(false);

		// The credentials of the default registry are looked up by this address.
		if (string.IsNullOrEmpty(info.IndexServerAddress))
		{
			info.IndexServerAddress = DefaultRegistry;
		}

		return info;
	}

	/// <inheritdoc />
	public Task<Models.VersionResponse> GetVersionAsync(CancellationToken cancellationToken = default)
		=> _docker.GetVersionAsync(cancellationToken);
}
