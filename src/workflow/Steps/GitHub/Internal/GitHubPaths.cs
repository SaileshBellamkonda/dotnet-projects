// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>Writes the paths of the REST API, with every value of workflow input escaped.</summary>
internal static class GitHubPaths
{
	/// <summary>The path of a repository.</summary>
	/// <param name="owner">The user or organization that owns it.</param>
	/// <param name="repository">Its name.</param>
	/// <returns>The path. A part that is <c>.</c> or <c>..</c> stays, which the building of the address refuses.</returns>
	/// <exception cref="ArgumentException">A part is <see langword="null"/>, empty or blank.</exception>
	public static string Repository(string owner, string repository)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(repository);

		return $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repository)}";
	}

	/// <summary>The path of the content of a file.</summary>
	/// <param name="owner">The user or organization that owns the repository.</param>
	/// <param name="repository">The name of the repository.</param>
	/// <param name="file">The path of the file from the root of the repository, with <c>/</c> between its parts.</param>
	/// <returns>The path, escaped part by part. A part that is <c>.</c> or <c>..</c> stays, which the building of the address refuses.</returns>
	/// <exception cref="ArgumentException">A value is <see langword="null"/>, empty or blank, or <paramref name="file"/> has an empty part.</exception>
	public static string Content(string owner, string repository, string file)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(file);
		string[] parts = file.Split('/');
		return parts.Any(static part => part.Length == 0)
			? throw new ArgumentException("The path of a file starts at the root without '/', does not end with one and has no empty part.", nameof(file))
			: $"{Repository(owner, repository)}/contents/{string.Join('/', parts.Select(Uri.EscapeDataString))}";
	}
}
