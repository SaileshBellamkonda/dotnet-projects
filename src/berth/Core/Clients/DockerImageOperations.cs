// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients;

internal sealed class DockerImageOperations : RuntimeClient, IDockerImageOperations
{
	private const int MAX_CREATE_ATTEMPTS = 3;

	public DockerImageOperations(IContainerRuntime runtime, ILogger logger)
		: base(runtime, logger)
	{
	}

	public async Task<IEnumerable<ImagesListResponse>> GetAllAsync(CancellationToken ct = default)
	{
		return await Runtime.Images.ListAsync(null, ct)
			.ConfigureAwait(false);
	}

	public async Task<IEnumerable<ImagesListResponse>> GetAllAsync(FilterByProperty filters, CancellationToken ct = default)
	{
		return await Runtime.Images.ListAsync(filters, ct)
			.ConfigureAwait(false);
	}

	public async Task<ImageInspectResponse> ByIdAsync(string id, CancellationToken ct = default)
	{
		return await Runtime.Images.InspectAsync(id, ct)
			.ConfigureAwait(false);
	}

	public async Task<bool> ExistsWithIdAsync(string id, CancellationToken ct = default)
	{
		try
		{
			_ = await ByIdAsync(id, ct)
				.ConfigureAwait(false);

			return true;
		}
		catch (DockerImageNotFoundException)
		{
			return false;
		}
	}

	public async Task CreateAsync(IImage image, IDockerRegistryAuthenticationConfiguration dockerRegistryAuthConfig, CancellationToken ct = default)
	{
		var traceProgress = new TraceProgress(Logger);

		var createParameters = new ImagesCreateParameters
		{
			FromImage = image.FullName,
			Platform = image.Platform,
		};

		var authConfig = new AuthConfig
		{
			ServerAddress = dockerRegistryAuthConfig.RegistryEndpoint,
			Username = dockerRegistryAuthConfig.Username,
			Password = dockerRegistryAuthConfig.Password,
			IdentityToken = dockerRegistryAuthConfig.IdentityToken,
		};

		var createImageRetryStrategy = new RetryStrategy()
			.WithMaxAttempts(MAX_CREATE_ATTEMPTS)
			.WithRetryOn(DockerApiError.IsTransient)
			.WithOnRetry((attempt, delay, exception) => Logger.RetryCreateDockerImage(image, attempt, MAX_CREATE_ATTEMPTS, delay, DockerApiError.GetReason(exception)));

		await createImageRetryStrategy.ExecuteAsync(token => Runtime.Images.PullAsync(createParameters, authConfig, traceProgress, token), ct)
			.ConfigureAwait(false);

		Logger.DockerImageCreated(image);
	}

	public async Task DeleteAsync(IImage image, CancellationToken ct = default)
	{
		Logger.DeleteDockerImage(image);

		// The forced removal of the command line succeeds for a missing image; the inspection reports it.
		_ = await Runtime.Images.InspectAsync(image.FullName, ct)
			.ConfigureAwait(false);

		await Runtime.Images.DeleteAsync(image.FullName, ct)
			.ConfigureAwait(false);
	}

	public ImageBuildParameters GetBuildParameters(IImageFromDockerfileConfiguration configuration)
	{
		var buildParameters = new ImageBuildParameters
		{
			Dockerfile = configuration.Dockerfile,
			Target = configuration.Target,
			Platform = configuration.Platform,
			Tags = new List<string> { configuration.Image.FullName },
			BuildArgs = configuration.BuildArguments.ToDictionary(item => item.Key, item => item.Value),
			Labels = configuration.Labels.ToDictionary(item => item.Key, item => item.Value),
		};

		if (configuration.ParameterModifiers != null)
		{
			foreach (var parameterModifier in configuration.ParameterModifiers)
			{
				parameterModifier(buildParameters);
			}
		}

		return buildParameters;
	}

	public async Task<string> BuildAsync(IImageFromDockerfileConfiguration configuration, ImageBuildParameters buildParameters, ITarArchive dockerfileArchive, CancellationToken ct = default)
	{
		var traceProgress = new TraceProgress(Logger);

		var image = configuration.Image;

		var imageExists = await ExistsWithIdAsync(image.FullName, ct)
			.ConfigureAwait(false);

		if (imageExists && configuration.DeleteIfExists.HasValue && configuration.DeleteIfExists.Value)
		{
			await DeleteAsync(image, ct)
				.ConfigureAwait(false);
		}

		var dockerfileArchiveFilePath = await dockerfileArchive.Tar(ct)
			.ConfigureAwait(false);

		try
		{
			using (var dockerfileArchiveStream = new FileStream(dockerfileArchiveFilePath, FileMode.Open, FileAccess.Read))
			{
				try
				{
					await Runtime.Images.BuildAsync(new ImageBuildRequest(buildParameters, dockerfileArchiveStream), traceProgress, ct)
						.ConfigureAwait(false);
				}
				catch (DockerApiException e) when (e.StatusCode != HttpStatusCode.ServiceUnavailable)
				{
					throw new ImageBuildFailedException(image, traceProgress.Errors.Append(new JSONError { Message = e.Message }).ToArray());
				}

				var imageHasBeenCreated = await ExistsWithIdAsync(image.FullName, ct)
					.ConfigureAwait(false);

				if (!imageHasBeenCreated)
				{
					throw new ImageBuildFailedException(image, traceProgress.Errors);
				}
			}
		}
		finally
		{
			if (File.Exists(dockerfileArchiveFilePath))
			{
				File.Delete(dockerfileArchiveFilePath);
			}
		}

		Logger.DockerImageBuilt(image);
		return image.FullName;
	}
}
