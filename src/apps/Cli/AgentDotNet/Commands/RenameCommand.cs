// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Shows what renaming a type or member changes, and applies it on request.
/// </summary>
internal sealed class RenameCommand(CommandOutput output) : AsyncCommand<RenameSettings>
{
	/// <inheritdoc/>
	public override Task<int> ExecuteAsync(CommandContext context, RenameSettings settings, CancellationToken cancellationToken)
		=> RefactoringRun.ExecuteAsync(
			settings,
			output,
			(root, solution, token) => RefactoringService.RenameAsync(
				new RenameRequest
				{
					Root = root,
					Solution = solution,
					Name = settings.Symbol,
					NewName = settings.NewName,
					Id = settings.Id,
					Configuration = settings.Configuration,
					MaxResults = settings.MaxResults,
					Apply = settings.Apply,
					ExpectedPreviewId = settings.PreviewId,
				},
				token),
			cancellationToken);
}
