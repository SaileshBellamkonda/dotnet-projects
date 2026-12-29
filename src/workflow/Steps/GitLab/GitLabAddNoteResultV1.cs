// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The result of <c>GitLab/AddNote</c>.</summary>
/// <param name="Id">The id of the note.</param>
/// <param name="AlreadyExisted">Whether the step found one and created nothing.</param>
public sealed record GitLabAddNoteResultV1(
	long Id,
	bool AlreadyExisted) : BaseResult;
