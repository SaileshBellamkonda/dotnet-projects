// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// A solution of small projects in a temporary folder, shielded from the build files of any folder above it. The projects
/// use no package, so a restore needs no package source.
/// </summary>
internal sealed class TemporarySolution : IDisposable
{
	private const int DELETE_ATTEMPTS = 20;

	private const int DELETE_DELAY_MILLISECONDS = 250;

	public TemporarySolution()
	{
		Write("Directory.Build.props", "<Project />");
		Write("Directory.Build.targets", "<Project />");
		Write("Directory.Packages.props", "<Project />");
	}

	public string Root { get; } = Directory.CreateTempSubdirectory("agentdotnet-workspace").FullName;

	public void Dispose()
	{
		// On Windows a build process that is just ending can still hold a folder.
		for (int attempt = 1; ; attempt++)
		{
			try
			{
				Directory.Delete(Root, recursive: true);
				return;
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				if (attempt == DELETE_ATTEMPTS)
				{
					// A folder left in the temporary directory does not make a test wrong.
					return;
				}

				Thread.Sleep(DELETE_DELAY_MILLISECONDS);
			}
		}
	}

	public string Write(string file, string content)
	{
		// The loader reports full paths, which on Windows have one kind of separator.
		string path = Path.GetFullPath(file, Root);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, content);
		return path;
	}

	public string AddProject(string name, string items = "", string frameworks = "net10.0", string properties = "")
	{
		Write($"{name}/{name}Type.cs", $"namespace {name} {{ public sealed class {name}Type {{ }} }}\n");
		string element = frameworks.Contains(';', StringComparison.Ordinal) ? "TargetFrameworks" : "TargetFramework";
		return Write($"{name}/{name}.csproj", $"""
			<Project Sdk="Microsoft.NET.Sdk">
				<PropertyGroup>
					<{element}>{frameworks}</{element}>
					{properties}
				</PropertyGroup>
				<ItemGroup>
					{items}
				</ItemGroup>
			</Project>
			""");
	}

	public string AddSolution(params string[] names)
	{
		string projects = string.Concat(names.Select(static name => $"<Project Path=\"{name}/{name}.csproj\" />"));
		return Write("All.slnx", $"<Solution>{projects}</Solution>");
	}

	public async Task RestoreAsync(string project, CancellationToken cancellationToken)
	{
		ProcessStartInfo startInfo = new("dotnet")
		{
			WorkingDirectory = Root,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
		};

		// MSBuildLocator sets these for this process. With MSBUILD_EXE_PATH, the restore of a solution fails without a word.
		foreach (string variable in (string[])["MSBUILD_EXE_PATH", "MSBuildExtensionsPath", "MSBuildSDKsPath"])
		{
			startInfo.Environment.Remove(variable);
		}
		startInfo.ArgumentList.Add("restore");
		startInfo.ArgumentList.Add(project);
		startInfo.ArgumentList.Add("--disable-build-servers");

		using Process process = Process.Start(startInfo)!;
		Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
		Task<string> error = process.StandardError.ReadToEndAsync(cancellationToken);
		await process.WaitForExitAsync(cancellationToken).ConfigureAwait(true);
		Assert.True(
			process.ExitCode == 0,
			$"dotnet restore {project} exited with code {process.ExitCode}.\n{await output.ConfigureAwait(true)}\n{await error.ConfigureAwait(true)}");
	}
}
