#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Models;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;
using GoldBull.Berth.Runtimes.Windows;

namespace GoldBull.Berth.Compose;

/// <summary>
/// Reads compose files into the model, with the <c>docker compose config</c> of the host or of a container.
/// </summary>
/// <param name="runtime">The engine of the Linux services, on which the container runs when the host has no <c>docker</c>.</param>
/// <param name="runner">Runs the <c>docker</c> of the host.</param>
/// <param name="labels">The labels of the container, by which it is cleaned up.</param>
internal sealed class ComposeReader(IContainerRuntime runtime, ICliRunner runner, IReadOnlyDictionary<string, string> labels)
{
	/// <summary>The image of the container, which holds the Docker command line and Compose (Apache-2.0).</summary>
	public const string CliImage = "docker:29-cli@sha256:cc8dfc3346c62e18fef4a763004e6a4a09edbe23c2796b5a531bc416fea27439";

	private const string ProjectFolder = "/project";

	/// <summary>
	/// Reads the project of compose files.
	/// </summary>
	/// <remarks>
	/// The folder of the first file is the project folder. A container sees that folder only, so every file, also one
	/// that a file includes or takes variables from, has to be in it. The <c>docker</c> of the host also takes the
	/// variables of this process.
	/// </remarks>
	/// <param name="files">The compose files, in the order in which they override each other.</param>
	/// <param name="projectName">The name of the project.</param>
	/// <param name="environment">The variables for the substitution in the files.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the project.</returns>
	/// <exception cref="NotSupportedException">The files use something that is not supported.</exception>
	/// <exception cref="InvalidOperationException"><c>config</c> failed.</exception>
	public async Task<ComposeProject> ReadAsync(
		IReadOnlyList<string> files,
		string projectName,
		IReadOnlyDictionary<string, string> environment,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentOutOfRangeException.ThrowIfZero(files.Count);
		ArgumentException.ThrowIfNullOrEmpty(projectName);
		ArgumentNullException.ThrowIfNull(environment);

		string[] paths = [.. files.Select(Path.GetFullPath)];
		string folder = Path.GetDirectoryName(paths[0])!;

		// The Windows runtime cannot run the Linux image, and "config" needs no engine.
		string json = runtime.Name is DockerRuntime.RuntimeName or WindowsRuntime.RuntimeName
			? await RunOnHostAsync(Arguments(projectName, folder, paths), environment, cancellationToken).ConfigureAwait(false)
			: await RunInContainerAsync(Arguments(projectName, ProjectFolder, paths.Select(path => InContainer(folder, path))), folder, environment, cancellationToken).ConfigureAwait(false);

		return ComposeParser.Parse(json, folder);
	}

	private static List<string> Arguments(string projectName, string folder, IEnumerable<string> files)
	{
		List<string> arguments = ["compose", "--project-name", projectName, "--project-directory", folder];

		foreach (string file in files)
		{
			arguments.AddRange(["--file", file]);
		}

		// Without resolution the paths stay as written, so they do not depend on where "config" runs.
		arguments.AddRange(["config", "--no-path-resolution", "--format", "json"]);

		return arguments;
	}

	private static string InContainer(string folder, string file)
	{
		string relative = Path.GetRelativePath(folder, file);

		return Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
			? throw new NotSupportedException($"The compose file '{file}' is outside the project folder '{folder}', which is all that the Compose container sees.")
			: $"{ProjectFolder}/{relative.Replace('\\', '/')}";
	}

	private static InvalidOperationException Failed(string error)
		=> new($"'docker compose config' failed: {error.Trim()}");

	private async Task<string> RunOnHostAsync(List<string> arguments, IReadOnlyDictionary<string, string> environment, CancellationToken cancellationToken)
	{
		CliResult result = await runner.CaptureAsync(new CliCommand(DockerCli.Executable, arguments) { Environment = environment }, cancellationToken)
			.ConfigureAwait(false);

		return result.ExitCode == 0 ? result.OutputText : throw Failed(result.ErrorText);
	}

	private async Task<string> RunInContainerAsync(List<string> arguments, string folder, IReadOnlyDictionary<string, string> environment, CancellationToken cancellationToken)
	{
		try
		{
			_ = await runtime.Images.InspectAsync(CliImage, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (DockerImageNotFoundException)
		{
			await runtime.Images.PullAsync(new ImagesCreateParameters { FromImage = CliImage }, null, null, cancellationToken)
				.ConfigureAwait(false);
		}

		CreateContainerParameters parameters = new()
		{
			Image = CliImage,
			Entrypoint = ["docker"],
			Cmd = arguments,
			Env = [.. environment.Select(static variable => $"{variable.Key}={variable.Value}")],
			HostConfig = new HostConfig
			{
				Mounts = [new Mount { Type = "bind", Source = folder, Target = ProjectFolder, ReadOnly = true }],
			},
		};

		foreach ((string key, string value) in labels)
		{
			parameters.Labels[key] = value;
		}

		string id = await runtime.Containers.CreateAsync(parameters, cancellationToken)
			.ConfigureAwait(false);

		try
		{
			await runtime.Containers.StartAsync(id, cancellationToken)
				.ConfigureAwait(false);

			long exitCode = await runtime.Containers.WaitAsync(id, cancellationToken)
				.ConfigureAwait(false);

			using MemoryStream output = new();
			using MemoryStream error = new();

			await runtime.Containers.ReadLogsAsync(id, new ContainerLogsRequest(), output, error, cancellationToken)
				.ConfigureAwait(false);

			return exitCode == 0
				? Encoding.UTF8.GetString(output.ToArray())
				: throw Failed(Encoding.UTF8.GetString(error.ToArray()));
		}
		finally
		{
			await runtime.Containers.RemoveAsync(id, CancellationToken.None)
				.ConfigureAwait(false);
		}
	}
}
