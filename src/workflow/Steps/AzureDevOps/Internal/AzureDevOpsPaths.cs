// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>Writes the paths of the REST API, with every value of workflow input escaped.</summary>
internal static class AzureDevOpsPaths
{
	/// <summary>Writes a value, such as the name of a project or of a repository, as one segment of a path.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The escaped segment.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="value"/> is <see langword="null"/>, empty, blank, <c>.</c> or <c>..</c>, or holds <c>/</c> or <c>\</c>, which no name in
	/// Azure DevOps does.
	/// </exception>
	public static string Segment(string value)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(value);
		if (value is "." or ".." || value.AsSpan().ContainsAny('/', '\\'))
		{
			throw new ArgumentException("A name in a path is not '.' or '..' and holds no '/' or '\\'.", nameof(value));
		}

		return Uri.EscapeDataString(value);
	}

	/// <summary>Adds <c>api-version</c> to the query of a path that has none.</summary>
	/// <param name="path">The path, with every value of workflow input escaped, so that none of them can name the version.</param>
	/// <param name="apiVersion">The version of the REST API.</param>
	/// <returns>The path with its version.</returns>
	public static string Versioned(string path, string apiVersion)
	{
		ArgumentNullException.ThrowIfNull(path);

		return path.Contains("?api-version=", StringComparison.Ordinal) || path.Contains("&api-version=", StringComparison.Ordinal)
			? path
			: $"{path}{(path.Contains('?', StringComparison.Ordinal) ? '&' : '?')}api-version={apiVersion}";
	}
}
