#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GoldBull.Berth.Clients;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// The image operations of the <c>docker</c> command.
/// </summary>
internal sealed class DockerImageCommands : IRuntimeImageOperations
{
	private static readonly string[] Inspect = ["image", "inspect", "--format", "{{json .}}"];

	private readonly IContainerRuntime _runtime;

	private readonly ICliRunner _runner;

	private readonly Func<string, string?> _getEnvironmentVariable;

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerImageCommands" /> class.
	/// </summary>
	/// <param name="runtime">The runtime, which translates paths.</param>
	/// <param name="runner">The runner that starts the commands.</param>
	/// <param name="getEnvironmentVariable">Reads an environment variable.</param>
	public DockerImageCommands(IContainerRuntime runtime, ICliRunner runner, Func<string, string?> getEnvironmentVariable)
	{
		_runtime = runtime;
		_runner = runner;
		_getEnvironmentVariable = getEnvironmentVariable;
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<Models.ImagesListResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default)
	{
		string[] images = await DockerCli.InspectListedAsync(_runner, ["image", "ls", "--no-trunc", "--quiet"], Inspect, filters, CliResource.Image, cancellationToken)
			.ConfigureAwait(false);

		return [.. images.Select(DockerJson.ParseImageEntry)];
	}

	/// <inheritdoc />
	public async Task<Models.ImageInspectResponse> InspectAsync(string reference, CancellationToken cancellationToken = default)
	{
		CliResult result = await DockerCli.RunAsync(_runner, [.. Inspect, reference], CliResource.Image, cancellationToken)
			.ConfigureAwait(false);

		return DockerJson.ParseImage(DockerCli.Lines(result.OutputText)[0]);
	}

	/// <inheritdoc />
	/// <remarks>
	/// The command runs with a configuration folder of its own, so it uses the given credentials and no others, and leaves
	/// the credential store of the user alone.
	/// </remarks>
	public async Task PullAsync(Models.ImagesCreateParameters parameters, Models.AuthConfig? authConfig, IProgress<Models.JSONMessage>? progress, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(parameters);
		ArgumentException.ThrowIfNullOrEmpty(parameters.FromImage, nameof(parameters));

		Dictionary<string, string> environment = new(StringComparer.Ordinal)
		{
			["DOCKER_HOST"] = await GetEngineAsync(cancellationToken).ConfigureAwait(false),
		};

		using RegistryConfigFolder config = RegistryConfigFolder.Create(authConfig);

		string folder = _runtime.ToRuntimePath(config.Path);

		if (!string.IsNullOrEmpty(authConfig?.Username) && !string.IsNullOrEmpty(authConfig.Password) && string.IsNullOrEmpty(authConfig.IdentityToken))
		{
			await LogInAsync(folder, authConfig, environment, cancellationToken)
				.ConfigureAwait(false);
		}

		List<string> arguments = ["--config", folder, "pull"];

		if (!string.IsNullOrEmpty(parameters.Platform))
		{
			arguments.AddRange(["--platform", parameters.Platform]);
		}

		arguments.Add(parameters.FromImage);

		using LineStream output = new(line => progress?.Report(new Models.JSONMessage { Status = line }));
		using MemoryStream error = new();

		int exitCode = await _runner.RunAsync(new CliCommand(DockerCli.Executable, arguments) { Environment = environment }, output, error, cancellationToken)
			.ConfigureAwait(false);

		output.Complete();

		if (exitCode != 0)
		{
			throw CliError.ToException(CliResource.Image, new CliResult(exitCode, default, error.ToArray()));
		}
	}

	/// <inheritdoc />
	public Task DeleteAsync(string reference, CancellationToken cancellationToken = default)
		=> DockerCli.RunAsync(_runner, ["image", "rm", "--force", reference], CliResource.Image, cancellationToken);

	/// <inheritdoc />
	public async Task BuildAsync(ImageBuildRequest request, IProgress<Models.JSONMessage>? progress, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DockerBuildArguments.ThrowIfRejected(_runtime.Name, request.Parameters);

		// The command reads secrets from files; the folder is private to the user.
		DirectoryInfo? secrets = null;

		try
		{
			Dictionary<string, string> secretPaths = new(StringComparer.Ordinal);

			foreach ((string id, var secret) in request.Secrets ?? new Dictionary<string, Configurations.IResourceMapping>())
			{
				secrets ??= Directory.CreateTempSubdirectory("berth-");

				string path = Path.Combine(secrets.FullName, secretPaths.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));

				await File.WriteAllBytesAsync(path, await secret.GetAllBytesAsync(cancellationToken).ConfigureAwait(false), cancellationToken)
					.ConfigureAwait(false);

				secretPaths.Add(id, _runtime.ToRuntimePath(path));
			}

			using LineStream progressLines = new(line => progress?.Report(new Models.JSONMessage { Stream = line }));
			using TailStream error = new(progressLines);

			CliCommand command = new(DockerCli.Executable, DockerBuildArguments.Build(request, secretPaths)) { StandardInput = request.Context };

			int exitCode = await _runner.RunAsync(command, Stream.Null, error, cancellationToken)
				.ConfigureAwait(false);

			progressLines.Complete();

			if (exitCode != 0)
			{
				throw CliError.ToException(CliResource.Image, new CliResult(exitCode, default, error.Tail));
			}
		}
		finally
		{
			secrets?.Delete(recursive: true);
		}
	}

	// A configuration folder of its own has no contexts, so the engine of the current one is named.
	private async Task<string> GetEngineAsync(CancellationToken cancellationToken)
	{
		string? host = _getEnvironmentVariable("DOCKER_HOST");

		if (!string.IsNullOrEmpty(host))
		{
			return host;
		}

		CliResult result = await DockerCli.RunAsync(_runner, ["context", "inspect", "--format", "{{.Endpoints.docker.Host}}"], CliResource.Image, cancellationToken)
			.ConfigureAwait(false);

		return result.OutputText.Trim();
	}

	private async Task LogInAsync(string folder, Models.AuthConfig authConfig, Dictionary<string, string> environment, CancellationToken cancellationToken)
	{
		List<string> arguments = ["--config", folder, "login", "--username", authConfig.Username!, "--password-stdin"]; // Checked by the caller.

		if (!string.IsNullOrEmpty(authConfig.ServerAddress))
		{
			arguments.Add(authConfig.ServerAddress);
		}

		using MemoryStream password = new(Encoding.UTF8.GetBytes(authConfig.Password!)); // Checked by the caller.

		CliResult result = await _runner.CaptureAsync(new CliCommand(DockerCli.Executable, arguments) { Environment = environment, StandardInput = password }, cancellationToken)
			.ConfigureAwait(false);

		result.EnsureSuccess(CliResource.Image);
	}
}
