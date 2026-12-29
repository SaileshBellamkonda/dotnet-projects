// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>What <c>GitLab/AddNote</c> adds a note to.</summary>
public enum GitLabNoteTarget
{
	/// <summary>An issue.</summary>
	Issue = 0,

	/// <summary>A merge request.</summary>
	MergeRequest = 1,
}
