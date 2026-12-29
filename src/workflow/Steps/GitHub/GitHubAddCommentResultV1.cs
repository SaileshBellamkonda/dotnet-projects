// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The result of <c>GitHub/AddComment</c>.</summary>
/// <param name="Id">The id of the comment.</param>
/// <param name="Url">The address of the comment in the browser.</param>
/// <param name="AlreadyExisted">Whether the comment was there before the step ran, so that the step created nothing.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that GitHub sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that GitHub sent, with secrets taken out, which need not parse.")]
public sealed record GitHubAddCommentResultV1(
	long Id,
	string Url,
	bool AlreadyExisted) : BaseResult;
