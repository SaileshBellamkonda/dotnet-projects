// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>Writes the paths of the REST API, with every value of workflow input escaped.</summary>
internal static class GitLabPaths
{
	/// <summary>The path of a project.</summary>
	/// <param name="project">The id of the project, or its path such as <c>group/project</c>, with or without <c>/</c> written as <c>%2F</c>.</param>
	/// <returns>
	/// The path, with the whole of <paramref name="project"/> as one segment. A part that is <c>.</c> or <c>..</c> stays, which the building of the
	/// address refuses.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="project"/> is <see langword="null"/>, empty or blank.</exception>
	public static string Project(string project)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(project);

		// The path of a project cannot hold '%', so one in the input is an escape that is already there
		return "projects/" + Uri.EscapeDataString(Uri.UnescapeDataString(project));
	}

	/// <summary>Refuses a path that does not name a file below the root of a repository.</summary>
	/// <param name="file">The path of the file, with <c>/</c> between its parts.</param>
	/// <exception cref="ArgumentException">
	/// The path is <see langword="null"/>, empty or blank, or has a part that is empty, <c>.</c> or <c>..</c>, also when written with <c>%</c>.
	/// </exception>
	public static void CheckFile(string file)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(file);
		if (Uri.UnescapeDataString(file).Split('/').Any(static part => part is "" or "." or ".."))
		{
			throw new ArgumentException(
				"The path of a file starts at the root without '/', does not end with one and has no part that is empty, '.' or '..'.", nameof(file));
		}
	}
}
