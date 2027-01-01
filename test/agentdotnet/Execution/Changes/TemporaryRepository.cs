// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.AgentDotNet.Execution.Changes;

/// <summary>
/// A git repository in a temporary folder, with its own identity and line ending settings.
/// </summary>
internal sealed class TemporaryRepository : IDisposable
{
	private TemporaryRepository()
	{
		string folder = Directory.CreateTempSubdirectory("agentdotnet-git-").FullName;

		// The temporary folder can lie behind a link; the change source reports resolved paths.
		Root = WorkspacePath.Resolve(folder, folder);
	}

	public string Root { get; }

	public static async Task<TemporaryRepository> CreateAsync(string objectFormat = "sha1")
	{
		TemporaryRepository repository = new();
		await repository.GitAsync("init", "--quiet", "--object-format=" + objectFormat).ConfigureAwait(false);
		await repository.GitAsync("config", "user.name", "Test").ConfigureAwait(false);
		await repository.GitAsync("config", "user.email", "test@example.invalid").ConfigureAwait(false);
		await repository.GitAsync("config", "commit.gpgsign", "false").ConfigureAwait(false);
		await repository.GitAsync("config", "core.autocrlf", "false").ConfigureAwait(false);
		return repository;
	}

	public string FullPath(params string[] segments) => Path.Join([Root, .. segments]);

	public void WriteFile(string content, params string[] segments)
	{
		string path = FullPath(segments);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, content);
	}

	public async Task CommitAllAsync()
	{
		await GitAsync("add", "--all").ConfigureAwait(false);
		await GitAsync("commit", "--quiet", "--allow-empty", "-m", "change").ConfigureAwait(false);
	}

	public async Task GitAsync(params string[] arguments)
	{
		ProcessStartInfo start = new("git", arguments)
		{
			WorkingDirectory = Root,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		using Process process = Process.Start(start)!;
		Task<string> output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
		Task<string> error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
		await process.WaitForExitAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		_ = await output.ConfigureAwait(false);

		Assert.True(process.ExitCode == 0, await error.ConfigureAwait(false));
	}

	public void Dispose()
	{
		// Git marks its object files read-only, which stops the delete on Windows.
		foreach (string file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
		{
			File.SetAttributes(file, FileAttributes.Normal);
		}

		Directory.Delete(Root, true);
	}
}
