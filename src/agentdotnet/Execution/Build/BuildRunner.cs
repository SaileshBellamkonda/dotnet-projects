// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Xml.Linq;

using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Processes;

namespace GoldBull.AgentDotNet.Execution.Build;

/// <summary>
/// Builds projects behind the command prefix and under the parallelism cap of the settings.
/// </summary>
/// <remarks>
/// Several projects are built as one generated solution, so that they build in parallel and share their references.
/// </remarks>
/// <param name="settings">The command prefix, the parallelism cap and the configuration.</param>
/// <param name="couldNotRunExitCodes">The exit codes that mean the build did not run; 75, which build gates use, when <see langword="null"/>.</param>
public sealed class BuildRunner(ExecutionSettings settings, IReadOnlyCollection<int>? couldNotRunExitCodes = null)
{
	private const int GATE_EXIT_CODE = 75;

	private readonly ProcessRunner _processes = new(settings);

	/// <summary>
	/// Builds the projects of a request.
	/// </summary>
	/// <param name="request">The projects and the folders of the build.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns how the build ended.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the request holds no project.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public async Task<BuildRunResult> BuildAsync(BuildRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		if (request.Projects.Count == 0)
		{
			throw new ArgumentException("There is no project to build.", nameof(request));
		}

		string folder = Path.GetFullPath(request.OutputFolder);
		string log = Path.Join(folder, "build.log");
		List<string> arguments = ["build"];
		try
		{
			Directory.CreateDirectory(folder);

			// A log of an earlier build must not pass for the one of this build.
			File.Delete(log);
			if (request.Projects.Count == 1)
			{
				arguments.Add(Path.GetFullPath(request.Projects[0].Project));
			}
			else
			{
				arguments.Add(WriteSolution(folder, request.Projects));

				// A referenced project outside the generated solution would otherwise build in the default configuration.
				arguments.Add("-p:ShouldUnsetParentConfigurationAndPlatform=false");
			}

			if (request.SolutionDirectory is not null)
			{
				string solutionDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.SolutionDirectory)) + Path.DirectorySeparatorChar;

				// The folder name comes from the repository, so it must not add properties of its own.
				arguments.Add("-p:SolutionDir=" + SarifCollector.Escape(solutionDirectory));
			}

			// No build node may outlive the build and keep its output open.
			arguments.AddRange(["-c", settings.Configuration, "-nodeReuse:false", "-tl:off"]);
			if (settings.MaxParallelism is int cap)
			{
				arguments.Add("-maxcpucount:" + cap.ToString(CultureInfo.InvariantCulture));
			}

			arguments.AddRange(request.Collector.Prepare(request.Projects));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new BuildRunResult(BuildRunStatus.CouldNotRun, null, log, exception.Message);
		}

		string workingDirectory = request.SolutionDirectory ?? Path.GetDirectoryName(Path.GetFullPath(request.Projects[0].Project))!;
		ProcessResult run = await _processes.RunDotnetAsync(arguments, workingDirectory, log, request.Deadline, cancellationToken).ConfigureAwait(false);

		if (run.ExitCode is not int exitCode)
		{
			return new BuildRunResult(BuildRunStatus.CouldNotRun, null, log, run.Failure);
		}

		if ((couldNotRunExitCodes ?? [GATE_EXIT_CODE]).Contains(exitCode))
		{
			string detail = $"The build command ended with exit code {exitCode.ToString(CultureInfo.InvariantCulture)}, which means it did not run.";
			return new BuildRunResult(BuildRunStatus.CouldNotRun, exitCode, log, detail);
		}

		return new BuildRunResult(exitCode == 0 ? BuildRunStatus.Succeeded : BuildRunStatus.Failed, exitCode, log, null);
	}

	private static string WriteSolution(string folder, IReadOnlyList<ProjectInputs> projects)
	{
		// One solution folder each, because two projects of the same name cannot share one.
		XElement solution = new(
			"Solution",
			projects.Select((project, index) => new XElement(
				"Folder",
				new XAttribute("Name", $"/p{index.ToString(CultureInfo.InvariantCulture)}/"),
				new XElement("Project", new XAttribute("Path", Path.GetRelativePath(folder, Path.GetFullPath(project.Project)).Replace('\\', '/'))))));
		string path = Path.Join(folder, "affected.slnx");
		File.WriteAllText(path, solution.ToString());
		return path;
	}
}
