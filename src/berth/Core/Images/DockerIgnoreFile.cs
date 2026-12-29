// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Images;

/// <summary>
/// An implementation of <see cref="IgnoreFile" /> that uses the patterns of the .dockerignore file to ignore directories and files.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="DockerIgnoreFile" /> class.
/// </remarks>
/// <param name="dockerignoreFileDirectory">Directory that contains all docker configuration files.</param>
/// <param name="dockerignoreFile">.dockerignore file name.</param>
/// <param name="dockerfileFile">Dockerfile file name.</param>
/// <param name="logger">The logger.</param>
internal sealed class DockerIgnoreFile(FileSystemInfo dockerignoreFileDirectory, string dockerignoreFile, string dockerfileFile, ILogger logger) : IgnoreFile(GetPatterns(dockerignoreFileDirectory, dockerignoreFile, dockerfileFile), logger)
{
	private static readonly string[] _defaultIgnorePatterns = ["**/.idea", "**/.vs"];

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerIgnoreFile" /> class.
	/// </summary>
	/// <param name="dockerignoreFileDirectory">Directory that contains all docker configuration files.</param>
	/// <param name="dockerignoreFile">.dockerignore file name.</param>
	/// <param name="dockerfileFile">Dockerfile file name.</param>
	/// <param name="logger">The logger.</param>
	public DockerIgnoreFile(string dockerignoreFileDirectory, string dockerignoreFile, string dockerfileFile, ILogger logger)
		: this(new DirectoryInfo(dockerignoreFileDirectory), dockerignoreFile, dockerfileFile, logger)
	{
	}

	private static IEnumerable<string> GetPatterns(FileSystemInfo dockerignoreFileDirectory, string dockerignoreFile, string dockerfileFile)
	{
		string dockerignoreFilePath = Path.Combine(dockerignoreFileDirectory.FullName, dockerignoreFile);

		// These files are necessary and sent to the Docker daemon. The ADD and COPY instructions do not copy them to the image:
		// https://docs.docker.com/engine/reference/builder/#dockerignore-file.
		IEnumerable<string> negateNecessaryFiles = new[] { dockerignoreFile, dockerfileFile }
			.Select(file => "!" + file);

		IEnumerable<string> dockerignorePatterns = File.Exists(dockerignoreFilePath)
			? File.ReadLines(dockerignoreFilePath)
			: [];

		return _defaultIgnorePatterns
			.Concat(dockerignorePatterns)
			.Concat(negateNecessaryFiles);
	}
}
