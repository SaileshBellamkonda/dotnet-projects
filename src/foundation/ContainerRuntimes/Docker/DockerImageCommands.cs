namespace GoldBull.ContainerRuntimes.Docker;

/// <summary>
/// The image operations of the <c>docker</c> command.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="DockerImageCommands" /> class.
/// </remarks>
/// <param name="runtime">The runtime, which translates paths.</param>
/// <param name="runner">The runner that starts the commands.</param>
/// <param name="getEnvironmentVariable">Reads an environment variable.</param>
internal sealed class DockerImageCommands(IContainerRuntime runtime, ICliRunner runner, Func<string, string?> getEnvironmentVariable) : IRuntimeImageOperations, IImageLoader
{
	private static readonly string[] _inspect = ["image", "inspect", "--format", "{{json .}}"];

	private readonly IContainerRuntime _runtime = runtime;

	private readonly ICliRunner _runner = runner;

	private readonly Func<string, string?> _getEnvironmentVariable = getEnvironmentVariable;

	/// <inheritdoc />
	public async Task<IReadOnlyList<Models.ImagesListResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default)
	{
		string[] images = await DockerCli.InspectListedAsync(_runner, ["image", "ls", "--no-trunc", "--quiet"], _inspect, filters, CliResource.Image, cancellationToken)
			.ConfigureAwait(false);

		return [.. images.Select(DockerJson.ParseImageEntry)];
	}

	/// <inheritdoc />
	public async Task<Models.ImageInspectResponse> InspectAsync(string reference, CancellationToken cancellationToken = default)
	{
		CliResult result = await DockerCli.RunAsync(_runner, [.. _inspect, reference], CliResource.Image, cancellationToken)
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

		Dictionary<string, string> environment = await GetEngineAsync(cancellationToken)
			.ConfigureAwait(false);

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

		LineStream output = new(line => progress?.Report(new Models.JSONMessage { Status = line }));
		await using (output.ConfigureAwait(false))
		{
			MemoryStream error = new();
			await using (error.ConfigureAwait(false))
			{
				int exitCode = await _runner.RunAsync(new CliCommand(DockerCli.EXECUTABLE, arguments) { Environment = environment }, output, error, cancellationToken)
					.ConfigureAwait(false);

				output.Complete();

				if (exitCode != 0)
				{
					throw CliError.ToException(CliResource.Image, new CliResult(exitCode, default, error.ToArray()));
				}
			}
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

			foreach ((string id, Func<CancellationToken, Task<byte[]>> readSecret) in request.Secrets ?? new Dictionary<string, Func<CancellationToken, Task<byte[]>>>())
			{
				secrets ??= Directory.CreateTempSubdirectory("berth-");

				string path = Path.Combine(secrets.FullName, secretPaths.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));

				byte[] content = await readSecret(cancellationToken)
					.ConfigureAwait(false);

				FileStream file = PrivateFile.Create(path, options: FileOptions.Asynchronous);

				await using (file.ConfigureAwait(false))
				{
					await file.WriteAsync(content, cancellationToken)
						.ConfigureAwait(false);
				}

				secretPaths.Add(id, _runtime.ToRuntimePath(path));
			}

			LineStream progressLines = new(line => progress?.Report(new Models.JSONMessage { Stream = line }));
			await using (progressLines.ConfigureAwait(false))
			{
				TailStream error = new(progressLines);
				await using (error.ConfigureAwait(false))
				{
					CliCommand command = new(DockerCli.EXECUTABLE, DockerBuildArguments.Build(request, secretPaths))
					{
						Environment = DockerBuildArguments.Variables(request.Parameters),
						StandardInput = request.Context,
					};

					int exitCode = await _runner.RunAsync(command, Stream.Null, error, cancellationToken)
						.ConfigureAwait(false);

					progressLines.Complete();

					if (exitCode != 0)
					{
						throw CliError.ToException(CliResource.Image, new CliResult(exitCode, default, error.Tail));
					}
				}
			}
		}
		finally
		{
			secrets?.Delete(recursive: true);
		}
	}

	// A configuration folder of its own has no contexts, so the engine of the current one is named, with its TLS files.
	private async Task<Dictionary<string, string>> GetEngineAsync(CancellationToken cancellationToken)
	{
		Dictionary<string, string> environment = new(StringComparer.Ordinal);
		string? host = _getEnvironmentVariable("DOCKER_HOST");

		if (!string.IsNullOrEmpty(host))
		{
			environment["DOCKER_HOST"] = host;
			return environment;
		}

		CliResult result = await DockerCli.RunAsync(_runner, ["context", "inspect", "--format", "{{json .}}"], CliResource.Image, cancellationToken)
			.ConfigureAwait(false);

		using JsonDocument document = JsonDocument.Parse(result.OutputText);
		JsonElement root = document.RootElement;
		JsonElement? endpoint = DockerJson.Object(DockerJson.Object(root, "Endpoints"), "docker");

		host = DockerJson.String(endpoint, "Host") ?? string.Empty;
		environment["DOCKER_HOST"] = host;

		bool skipVerify = endpoint?.TryGetProperty("SkipTLSVerify", out JsonElement skip) == true && skip.ValueKind == JsonValueKind.True;
		bool hasFiles = DockerJson.Object(root, "TLSMaterial")?.TryGetProperty("docker", out JsonElement files) == true && files.GetArrayLength() > 0;

		if (hasFiles)
		{
			string folder = DockerJson.String(DockerJson.Object(root, "Storage"), "TLSPath")
				?? throw new Models.DockerApiException(HttpStatusCode.BadRequest, "The current docker context uses TLS but names no folder for its files. Set DOCKER_HOST and DOCKER_CERT_PATH.");

			environment["DOCKER_CERT_PATH"] = _runtime.ToRuntimePath(Path.Combine(folder, "docker"));
		}

		if (hasFiles && !skipVerify)
		{
			environment["DOCKER_TLS_VERIFY"] = "1";
		}
		else if (hasFiles || (skipVerify && host.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase)))
		{
			environment["DOCKER_TLS"] = "1";
		}

		return environment;
	}

	private async Task LogInAsync(string folder, Models.AuthConfig authConfig, Dictionary<string, string> environment, CancellationToken cancellationToken)
	{
		List<string> arguments = ["--config", folder, "login", "--username", authConfig.Username!, "--password-stdin"]; // Checked by the caller.

		if (!string.IsNullOrEmpty(authConfig.ServerAddress))
		{
			arguments.Add(authConfig.ServerAddress);
		}

		MemoryStream password = new(Encoding.UTF8.GetBytes(authConfig.Password!));
		await using (password.ConfigureAwait(false))
		{
			CliResult result = await _runner.CaptureAsync(new CliCommand(DockerCli.EXECUTABLE, arguments) { Environment = environment, StandardInput = password }, cancellationToken)
				.ConfigureAwait(false);

			result.EnsureSuccess(CliResource.Image);
		}
	}

	/// <inheritdoc />
	public async Task LoadAsync(string filePath, CancellationToken cancellationToken = default)
	{
		// On standard input, so that a client inside a WSL distribution needs no path of the host.
		FileStream input = File.OpenRead(filePath);
		await using (input.ConfigureAwait(false))
		{
			CliResult result = await _runner.CaptureAsync(new CliCommand(DockerCli.EXECUTABLE, ["image", "load"]) { StandardInput = input }, cancellationToken)
				.ConfigureAwait(false);

			_ = result.EnsureSuccess(CliResource.Image);
		}
	}
}
