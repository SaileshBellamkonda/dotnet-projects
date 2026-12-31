namespace GoldBull.ContainerRuntimes.Wslc;

/// <summary>
/// The network operations of the <c>wslc</c> command.
/// </summary>
/// <param name="runner">The runner that starts the commands.</param>
internal sealed class WslcNetworkCommands(ICliRunner runner) : IRuntimeNetworkOperations
{
	// Without the type, inspect also answers with a container, image or volume of the same name.
	private static readonly string[] _inspect = ["inspect", "--type", "network"];

	/// <inheritdoc />
	public async Task<IReadOnlyList<Models.NetworkResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<string> inspections = await WslcCli.InspectListedAsync(runner, ["network", "ls", "--no-trunc", "--quiet"], _inspect, filters, CliResource.Network, cancellationToken)
			.ConfigureAwait(false);

		return [.. inspections.SelectMany(WslcJson.Elements).Select(DockerJson.ParseNetwork)];
	}

	/// <inheritdoc />
	public async Task<Models.NetworkResponse> InspectAsync(string id, CancellationToken cancellationToken = default)
	{
		CliResult result = await RunAsync([.. _inspect, id], cancellationToken)
			.ConfigureAwait(false);

		return DockerJson.ParseNetwork(WslcJson.Elements(result.OutputText).Single());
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

		CliResult result = await RunAsync(arguments, cancellationToken)
			.ConfigureAwait(false);

		return result.OutputText.Trim();
	}

	/// <inheritdoc />
	public Task DeleteAsync(string id, CancellationToken cancellationToken = default)
		=> RunAsync(["network", "rm", id], cancellationToken);

	/// <inheritdoc />
	public Task ConnectAsync(string networkId, string containerId, CancellationToken cancellationToken = default)
		=> RunAsync(["network", "connect", networkId, containerId], cancellationToken);

	private Task<CliResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
		=> WslcCli.RunAsync(runner, arguments, CliResource.Network, cancellationToken);
}
