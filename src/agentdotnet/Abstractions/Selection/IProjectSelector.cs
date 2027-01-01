// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Selection;

/// <summary>
/// Selects the projects that a change affects.
/// </summary>
public interface IProjectSelector
{
	/// <summary>
	/// Selects the projects that a change affects.
	/// </summary>
	/// <param name="changes">The changed files.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the selection.</returns>
	Task<SelectionResult> SelectAsync(ChangeSet changes, CancellationToken cancellationToken = default);
}
