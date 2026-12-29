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
}
