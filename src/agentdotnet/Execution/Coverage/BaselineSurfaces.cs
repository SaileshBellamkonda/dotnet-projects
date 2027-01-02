// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Execution.Processes;
using GoldBull.AgentDotNet.Execution.Projects;

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Reads what the changed C# files declared at the base of a change.
/// </summary>
internal static class BaselineSurfaces
{
	/// <summary>
	/// Gets the <see cref="DeclarationSurface"/> hash of each C# file as it is at a ref.
	/// </summary>
	/// <param name="root">The workspace root.</param>
	/// <param name="baseRef">The commit, branch or tag that the change is measured against.</param>
	/// <param name="files">The changed files, with full paths.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the hashes by full path, without the files that the ref does not have or that cannot be read.</returns>
	public static async Task<Dictionary<string, string>> ReadAsync(
		string root,
		string baseRef,
		IEnumerable<string> files,
		CancellationToken cancellationToken = default)
	{
		Dictionary<string, string> surfaces = new(PathResolver.Comparer);
		string[] sources = [.. files.Where(static file => file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).Distinct(PathResolver.Comparer)];

		// Git would read such a ref as an option.
		if (sources.Length == 0 || baseRef.StartsWith('-') || ProgramLocator.Find("git", root) is not string git)
		{
			return surfaces;
		}

		string commit;
		try
		{
			commit = (await GitChangeSource.RunAsync(git, root, ["rev-parse", "--verify", "--end-of-options", baseRef + "^{commit}"], cancellationToken)
				.ConfigureAwait(false)).Trim();
		}
		catch (Exception exception) when (exception is Win32Exception or IOException or InvalidOperationException)
		{
			return surfaces;
		}

		foreach (string file in sources)
		{
			if (CoverageInputs.Relative(root, file) is not string name)
			{
				continue;
			}

			try
			{
				string content = await GitChangeSource.RunAsync(git, root, ["cat-file", "blob", commit + ":" + name], cancellationToken)
					.ConfigureAwait(false);
				if (DeclarationSurface.Hash(content) is string surface)
				{
					surfaces[file] = surface;
				}
			}
			catch (Exception exception) when (exception is Win32Exception or IOException or InvalidOperationException)
			{
				// A file that is new, or cannot be read, has nothing to compare with.
			}
		}

		return surfaces;
	}
}
