// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>Converts between the name of a branch and the name of its ref.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class AzureDevOpsRefs
{
	// The start of the ref of a branch
	private const string HEADS = "refs/heads/";

	/// <summary>Gets the ref of a branch, which a request body takes.</summary>
	/// <param name="branch">The name of the branch, with or without <c>refs/heads/</c>.</param>
	/// <returns>The name with <c>refs/heads/</c>.</returns>
	/// <exception cref="ArgumentException"><paramref name="branch"/> is <see langword="null"/>, empty or blank.</exception>
	public static string Full(string branch)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(branch);
		return branch.StartsWith(HEADS, StringComparison.Ordinal) ? branch : HEADS + branch;
	}

	/// <summary>Gets the name of the branch of a ref.</summary>
	/// <param name="name">The ref, or <see langword="null"/>.</param>
	/// <returns>The name without <c>refs/heads/</c>, or <see langword="null"/> when there is no ref.</returns>
	public static string? Short(string? name)
		=> name?.StartsWith(HEADS, StringComparison.Ordinal) == true ? name[HEADS.Length..] : name;
}
