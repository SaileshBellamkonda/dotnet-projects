// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Fixes many <c>GBAG001</c> diagnostics at once. Several of them can point at one declaration, which a batch of single
/// fixes would edit in conflicting ways, so their kinds are merged first.
/// </summary>
internal sealed class AddMissingEffectFixAllProvider : FixAllProvider
{
	/// <summary>
	/// Creates the action that fixes every diagnostic in the scope.
	/// </summary>
	/// <param name="fixAllContext">The context, which also carries the cancellation token.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the action, or <see langword="null"/> when the scope has no diagnostic.</returns>
	public override async Task<CodeAction?> GetFixAsync(FixAllContext fixAllContext)
	{
		List<Diagnostic> diagnostics = [];

		if (fixAllContext.Scope == FixAllScope.Document && fixAllContext.Document is { } document)
		{
			diagnostics.AddRange(await fixAllContext.GetDocumentDiagnosticsAsync(document).ConfigureAwait(false));
		}
		else if (fixAllContext.Scope == FixAllScope.Project)
		{
			diagnostics.AddRange(await fixAllContext.GetAllDiagnosticsAsync(fixAllContext.Project).ConfigureAwait(false));
		}
		else if (fixAllContext.Scope == FixAllScope.Solution)
		{
			foreach (Project project in fixAllContext.Solution.Projects)
			{
				diagnostics.AddRange(await fixAllContext.GetAllDiagnosticsAsync(project).ConfigureAwait(false));
			}
		}

		if (diagnostics.Count == 0)
		{
			return null;
		}

		Solution solution = fixAllContext.Solution;

		return CodeAction.Create(
			"Add the missing effects to their declarations",
			cancellationToken => AddMissingEffectCodeFixProvider.AddAsync(solution, diagnostics, cancellationToken),
			AddMissingEffectCodeFixProvider.EQUIVALENCE_KEY);
	}
}
