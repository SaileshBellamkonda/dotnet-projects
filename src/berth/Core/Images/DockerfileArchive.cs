// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Images;

/// <summary>
/// Generates a tar archive with Docker configuration files. The tar archive can be used to build a Docker image.
/// </summary>
internal sealed class DockerfileArchive : ITarArchive
{
	private static readonly string[] _stageSeparators = [" AS ", " As ", " aS ", " as "];

	private readonly DirectoryInfo _contextDirectory;

	private readonly DirectoryInfo _dockerfileDirectory;

	private readonly FileInfo _dockerfile;

	private readonly FileInfo _dockerignore;

	private readonly IImage _image;

	private readonly IReadOnlyDictionary<string, string> _buildArguments;

	private readonly ILogger _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerfileArchive" /> class.
	/// </summary>
	/// <param name="contextDirectory">Directory to Docker build context.</param>
	/// <param name="dockerfileDirectory">Directory to Docker configuration files.</param>
	/// <param name="dockerfile">Name of the Dockerfile, which is necessary to start the Docker build.</param>
	/// <param name="image">Docker image information to create the tar archive for.</param>
	/// <param name="buildArguments">Docker build arguments.</param>
	/// <param name="logger">The logger.</param>
	/// <exception cref="ArgumentException">Thrown when the Dockerfile directory does not exist or the directory does not contain a Dockerfile.</exception>
	public DockerfileArchive(
		[CanBeNull] string? contextDirectory,
		string dockerfileDirectory,
		string dockerfile,
		IImage image,
		IReadOnlyDictionary<string, string> buildArguments,
		ILogger logger)
		: this(
			// The Docker build context wasn't originally supported. To stay backwards
			// compatible, the argument is optional and can be null. If it isn't set,
			// fall back to the Dockerfile directory.
			new DirectoryInfo(contextDirectory ?? dockerfileDirectory),
			new DirectoryInfo(dockerfileDirectory),
			new FileInfo(Path.Combine(dockerfileDirectory, dockerfile)),
			new FileInfo(Path.Combine(dockerfileDirectory, dockerfile + ".dockerignore")),
			image,
			buildArguments,
			logger)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerfileArchive" /> class.
	/// </summary>
	/// <param name="contextDirectory">Directory to Docker build context.</param>
	/// <param name="dockerfileDirectory">Directory to Docker configuration files.</param>
	/// <param name="dockerfile">Name of the Dockerfile, which is necessary to start the Docker build.</param>
	/// <param name="dockerignore">Name of the .dockerignore file.</param>
	/// <param name="image">Docker image information to create the tar archive for.</param>
	/// <param name="buildArguments">Docker build arguments.</param>
	/// <param name="logger">The logger.</param>
	/// <exception cref="ArgumentException">Thrown when the Dockerfile directory does not exist or the directory does not contain a Dockerfile.</exception>
	private DockerfileArchive(
		DirectoryInfo contextDirectory,
		DirectoryInfo dockerfileDirectory,
		FileInfo dockerfile,
		FileInfo dockerignore,
		IImage image,
		IReadOnlyDictionary<string, string> buildArguments,
		ILogger logger)
	{
		if (!dockerfileDirectory.Exists)
		{
			throw new ArgumentException($"Directory '{dockerfileDirectory.FullName}' does not exist.");
		}

		if (!dockerfile.Exists)
		{
			throw new ArgumentException($"{dockerfile.Name} does not exist in '{dockerfileDirectory.FullName}'.");
		}

		_contextDirectory = contextDirectory;
		_dockerfileDirectory = dockerfileDirectory;
		_dockerfile = dockerfile;
		_dockerignore = dockerignore;
		_image = image;
		_buildArguments = buildArguments;
		_logger = logger;
	}

	/// <summary>
	/// Gets a collection of base images.
	/// </summary>
	/// <remarks>
	/// This method reads the Dockerfile and collects a list of base images. It
	/// excludes stages that do not correspond to base images. For example, it will not include
	/// the second line from the following Dockerfile configuration:
	///
	/// <code>
	///   FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
	///   FROM build
	/// </code>
	///
	/// A base image that does not declare a platform (<c>FROM --platform</c>)
	/// resolves to the <paramref name="targetPlatform" />. A base image that
	/// declares a platform with a variable that does not resolve, such as the
	/// built-in build argument <c>$BUILDPLATFORM</c>, resolves to no platform,
	/// which is the platform of the Docker host that runs the image build.
	/// </remarks>
	/// <param name="targetPlatform">The platform the image build targets, or <c>null</c> if it does not target a single platform.</param>
	/// <returns>An <see cref="IEnumerable{T}" /> of <see cref="IImage" />.</returns>
	public IEnumerable<IImage> GetBaseImages([CanBeNull] string? targetPlatform = null)
	{
		const string targetPlatformArg = "TARGETPLATFORM";

		const string nameGroup = "name";

		const string valueGroup = "value";

		const string argGroup = "arg";

		const string imageGroup = "image";

		string[] lines = [.. File.ReadAllLines(_dockerfile.FullName)
			.Select(line => line.Trim())
			.Where(line => !string.IsNullOrEmpty(line) && !line.StartsWith('#'))];

		// Only ARG instructions declared before the first FROM instruction are in
		// scope for FROM instructions. Stage-local declarations are not.
		Match[] argMatches = [.. lines
			.TakeWhile(line => !RegexPatterns.DockerfileFromLine().IsMatch(line))
			.Select(line => RegexPatterns.DockerfileArgLine().Match(line))
			.Where(match => match.Success)];

		Match[] fromMatches = [.. lines
			.Select(line => RegexPatterns.DockerfileFromLine().Match(line))
			.Where(match => match.Success)];

		// The image builder sets the built-in build argument.
		// The Dockerfile and the build arguments override it.
		KeyValuePair<string, string>[] builtInArgs = string.IsNullOrEmpty(targetPlatform)
			? []
			: [new KeyValuePair<string, string>(targetPlatformArg, targetPlatform)];

		IEnumerable<KeyValuePair<string, string>> parsedArguments = argMatches
			.Select(match => new KeyValuePair<string, string>(match.Groups[nameGroup].Value, match.Groups[valueGroup].Value));

		Dictionary<string, string> args = builtInArgs
			.Concat(parsedArguments)
			.Concat(_buildArguments)
			.GroupBy(kvp => kvp.Key)
			.ToDictionary(group => group.Key, group => group.Last().Value);

		string[] stages = [.. fromMatches
			.Select(line => line.Value)
			.Select(line => line.Split(_stageSeparators, StringSplitOptions.RemoveEmptyEntries))
			.Where(substrings => substrings.Length > 1)
			.Select(substrings => substrings[^1])
			.Distinct()];

		DockerImage[] images = [.. fromMatches
			.Select(match => (FromArgs: match.Groups[argGroup], Image: match.Groups[imageGroup]))
			.Select(item => (FromArgs: ReplaceVariables(item.FromArgs.Value, args), Image: ReplaceVariables(item.Image.Value, args)))
			.Where(item => !item.Image.Any(char.IsUpper) && !stages.Contains(item.Image))
			.Select(item =>
			{
				string? platform;

				Dictionary<string, string?> fromArgs = ParseFromArgs(item.FromArgs).ToDictionary(arg => arg.Name, arg => arg.Value);

				if (!fromArgs.TryGetValue("platform", out string? fromPlatform))
				{
					platform = targetPlatform;
				}
				else if (fromPlatform?.Contains('$', StringComparison.Ordinal) == true)
				{
					// The Docker daemon rejects unresolved variables such as $BUILDPLATFORM.
					platform = null;
				}
				else
				{
					platform = fromPlatform;
				}

				return new DockerImage(item.Image, new Platform(platform));
			})];

		return images;
	}

	/// <inheritdoc />
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The archive file name is in lower case.")]
	public async Task<string> Tar(CancellationToken ct = default)
	{
		string dockerIgnoreFileName = _dockerignore.Exists ? _dockerignore.Name : ".dockerignore";

		DockerIgnoreFile dockerIgnoreFile = new(_dockerfileDirectory, dockerIgnoreFileName, _dockerfile.Name, _logger);

		string dockerfileArchiveFileName = RegexPatterns.NonAlphanumericCharacter().Replace(_image.FullName, "-").ToLowerInvariant();

		// Image builds that run at the same time must not share the tar archive,
		// even if they build the same image.
		string dockerfileArchiveFilePath = Path.Combine(Path.GetTempPath(), dockerfileArchiveFileName + "-" + Guid.NewGuid().ToString("D") + ".tar");

		int baseDirectoryLength = _contextDirectory.FullName.TrimEnd(Path.DirectorySeparatorChar).Length + 1;

		try
		{
			FileStream tarOutputFileStream = PrivateFile.Create(dockerfileArchiveFilePath);
			await using (tarOutputFileStream.ConfigureAwait(false))
			{
				TarOutputStream tarOutputStream = new(tarOutputFileStream, Encoding.Default);
				await using (tarOutputStream.ConfigureAwait(false))
				{
					tarOutputStream.IsStreamOwner = false;

					foreach (string absoluteFilePath in GetFiles(_contextDirectory.FullName))
					{
						// SharpZipLib drops the root path: https://github.com/icsharpcode/SharpZipLib/pull/582.
						string relativeFilePath = absoluteFilePath[baseDirectoryLength..];

						if (dockerIgnoreFile.Denies(relativeFilePath))
						{
							continue;
						}

						// If the build context already has a `Dockerfile`, we need to ignore it and
						// instead use the one from the specified Dockerfile directory, which might be
						// different.
						if (_dockerfile.Name.Equals(relativeFilePath, StringComparison.Ordinal))
						{
							continue;
						}

						await AddAsync(absoluteFilePath, relativeFilePath, tarOutputStream)
							.ConfigureAwait(false);
					}

					int dockerfileDirectoryLength = _dockerfileDirectory.FullName
								.TrimEnd(Path.DirectorySeparatorChar).Length + 1;

					string dockerfileRelativeFilePath = _dockerfile.FullName
		[dockerfileDirectoryLength..];

					string dockerfileNormalizedRelativeFilePath = Unix.Instance.NormalizePath(dockerfileRelativeFilePath);

					await AddAsync(_dockerfile.FullName, dockerfileNormalizedRelativeFilePath, tarOutputStream)
						.ConfigureAwait(false);
				}
			}
		}
		catch
		{
			// The caller removes the tar archive,
			// but it does not get the path of an incomplete one.
			if (File.Exists(dockerfileArchiveFilePath))
			{
				File.Delete(dockerfileArchiveFilePath);
			}

			throw;
		}

		return dockerfileArchiveFilePath;

		async Task AddAsync(string absoluteFilePath, string relativeFilePath, TarOutputStream tarOutputStream)
		{
			const int bufferSize = 4096;

			try
			{
				FileStream stream = new(
					absoluteFilePath,
					FileMode.Open,
					FileAccess.Read,
					FileShare.Read,
					bufferSize,
					FileOptions.Asynchronous | FileOptions.SequentialScan);
				await using (stream.ConfigureAwait(false))
				{
					int fileMode = GetUnixFileMode(absoluteFilePath);

					TarEntry tarEntry = new(new TarHeader());
					tarEntry.TarHeader.Name = relativeFilePath;
					tarEntry.TarHeader.Mode = fileMode;
					tarEntry.Size = stream.Length;

					await tarOutputStream.PutNextEntryAsync(tarEntry, ct)
						.ConfigureAwait(false);

					await stream.CopyToAsync(tarOutputStream, bufferSize, ct)
						.ConfigureAwait(false);

					await tarOutputStream.CloseEntryAsync(ct)
						.ConfigureAwait(false);
				}
			}
			catch (IOException e)
			{
				throw new IOException("Cannot create Docker image tar archive.", e);
			}
		}
	}

	/// <summary>
	/// Gets all accepted Docker archive files.
	/// </summary>
	/// <param name="path">Directory to Docker configuration files.</param>
	/// <returns>Returns a list with all accepted Docker archive files.</returns>
	private static string[] GetFiles(string path) => [.. Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
			.Select(Path.GetFullPath)
			.Select(file => Unix.Instance.NormalizePath(file))];

	/// <summary>
	/// Gets the Unix file mode of the file on the path.
	/// </summary>
	/// <param name="filePath">The path to the file.</param>
	/// <returns>The Unix file mode of the file on the path.</returns>
	private static int GetUnixFileMode(string filePath)
	{
		if (!OperatingSystem.IsWindows())
		{
			return (int)File.GetUnixFileMode(filePath);
		}

		// Default to 755 for Windows and fall back to 755 for Unix when `GetUnixFileMode`
		// is not available.
		_ = filePath;
		return (int)Unix.FILE_MODE755;
	}

	/// <summary>
	/// Replaces placeholders in the Dockerfile <c>FROM</c> image string with the values
	/// provided in <paramref name="variables" />. Each placeholder is replaced with the
	/// corresponding build argument if present; otherwise, the default value in the
	/// Dockerfile is preserved.
	/// </summary>
	/// <param name="line">The line from a Dockerfile <c>FROM</c> statement.</param>
	/// <param name="variables">A dictionary containing variable names as keys and their replacement values as values.</param>
	/// <returns>A new image string where placeholders are replaced with their corresponding values.</returns>
	private static string ReplaceVariables(string line, Dictionary<string, string> variables)
	{
		const string nameGroup = "name";

		if (variables.Count == 0)
		{
			return line;
		}

		return RegexPatterns.DockerfileVariable().Replace(line, match =>
		{
			string name = match.Groups[nameGroup].Value;
			return variables.TryGetValue(name, out string? value) ? value : match.Value;
		});
	}

	/// <summary>
	/// Parses a FROM statement arg string into flag and value pairs.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This method parses a string containing FROM statement style flags,
	/// respecting quoted values. Both double quotes (<c>"</c>) and single
	/// quotes (<c>'</c>) are supported. Whitespaces outside of quotes are
	/// treated as separators.
	/// </para>
	/// <para>E.g., the line <c>--pull=always --platform="linux/amd64"</c> becomes:</para>
	///
	/// <list type="bullet">
	///   <item>
	///     <description>
	///       (<c>pull</c>, <c>always</c>)
	///     </description>
	///   </item>
	///   <item>
	///     <description>
	///       (<c>platform</c>, <c>linux/amd64</c>)
	///     </description>
	///   </item>
	/// </list>
	/// </remarks>
	/// <param name="line">
	/// The FROM statement arg string containing flags and optional values.
	/// </param>
	/// <returns>
	/// A sequence of (<c>Name</c>, <c>Value</c>) tuples.
	/// </returns>
	/// <exception cref="FormatException">
	/// Thrown if a quoted value is missing a closing quote.
	/// </exception>
	private static IEnumerable<(string Name, string? Value)> ParseFromArgs(string line)
	{
		if (string.IsNullOrEmpty(line))
		{
			yield break;
		}

		char? quote = null;

		int start = 0;

		for (int i = 0; i < line.Length; i++)
		{
			char c = line[i];

			if ((c == '"' || c == '\'') && (quote == null || quote == c))
			{
				quote = quote == null ? c : null;
			}

			if (quote != null || !char.IsWhiteSpace(c))
			{
				continue;
			}

			if (i > start)
			{
				yield return ParseArg(line[start..i]);
			}

			start = i + 1;
		}

		if (quote != null)
		{
			throw new FormatException($"Unmatched {quote} quote in line: '{line}'.");
		}

		if (line.Length > start)
		{
			yield return ParseArg(line[start..]);
		}
	}

	/// <summary>
	/// Splits a single arg into flag name and an optional value.
	/// </summary>
	/// <param name="arg">A single arg, optionally containing an equals sign and value.</param>
	/// <returns>A tuple containing the flag name and its value, or <c>null</c> if no value is specified.</returns>
	private static (string Name, string? Value) ParseArg(string arg)
	{
		string trimmed = arg.TrimStart('-');
		int eqIndex = trimmed.IndexOf('=', StringComparison.Ordinal);
		if (eqIndex == -1)
		{
			return (trimmed, null);
		}
		else
		{
			string name = trimmed[..eqIndex];
			string value = trimmed[(eqIndex + 1)..].Trim().Trim('"', '\'');
			return (name, value);
		}
	}
}
