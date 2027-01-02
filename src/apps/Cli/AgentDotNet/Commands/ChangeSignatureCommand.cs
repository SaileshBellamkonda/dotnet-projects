// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Spectre.Console.Cli;

namespace GoldBull.Apps.Cli.AgentDotNet.Commands;

/// <summary>
/// Shows what new parameters of a method change, and applies it on request.
/// </summary>
internal sealed class ChangeSignatureCommand(CommandOutput output) : AsyncCommand<ChangeSignatureSettings>
{
	/// <inheritdoc/>
	public override Task<int> ExecuteAsync(CommandContext context, ChangeSignatureSettings settings, CancellationToken cancellationToken)
		=> RefactoringRun.ExecuteAsync(
			settings,
			output,
			(root, solution, token) => RefactoringService.ChangeSignatureAsync(
				new SignatureRequest
				{
					Root = root,
					Solution = solution,
					Name = settings.Symbol,
					Parameters = settings.Parameters,
					Id = settings.Id,
					Configuration = settings.Configuration,
					MaxResults = settings.MaxResults,
					Apply = settings.Apply,
					ExpectedPreviewId = settings.PreviewId,
				},
				token),
			cancellationToken);
}
