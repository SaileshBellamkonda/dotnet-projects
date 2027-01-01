// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Changes;

/// <summary>
/// Represents the changed files of a work tree, or the reason they could not be listed.
/// </summary>
/// <remarks>
/// An empty <see cref="Files"/> means "nothing changed" only when <see cref="Succeeded"/> is <see langword="true"/>.
/// </remarks>
public sealed class GitChangeResult
{
	private GitChangeResult(string? workTreeRoot, IReadOnlyList<ChangedFile> files, string? failure)
	{
		WorkTreeRoot = workTreeRoot;
		Files = files;
		Failure = failure;
	}

	/// <summary>Gets a value indicating whether git listed the changes.</summary>
	/// <value><see langword="true"/> when <see cref="Files"/> is the full list; otherwise <see langword="false"/>.</value>
	[MemberNotNullWhen(true, nameof(WorkTreeRoot))]
	[MemberNotNullWhen(false, nameof(Failure))]
	public bool Succeeded => Failure is null;

	/// <summary>Gets the root folder of the work tree.</summary>
	/// <value>The full path with links followed, or <see langword="null"/> when the listing failed.</value>
	public string? WorkTreeRoot { get; }

	/// <summary>Gets the changed files.</summary>
	/// <value>One entry for each path, in ordinal order of the paths.</value>
	public IReadOnlyList<ChangedFile> Files { get; }

	/// <summary>Gets why the changes could not be listed.</summary>
	/// <value>The reason, or <see langword="null"/> when the listing succeeded.</value>
	public string? Failure { get; }

	internal static GitChangeResult Listed(string workTreeRoot, IReadOnlyList<ChangedFile> files) => new(workTreeRoot, files, null);

	internal static GitChangeResult NotRun(string failure) => new(null, [], failure);
}
