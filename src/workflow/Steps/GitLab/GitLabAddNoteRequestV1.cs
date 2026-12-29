// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The input of <c>GitLab/AddNote</c>.</summary>
/// <param name="Connection">The name of a <c>gitlab</c> connection.</param>
/// <param name="Project">The id of the project, or its path such as <c>group/project</c>.</param>
/// <param name="Target">What the note is added to.</param>
/// <param name="Iid">The number of the issue or merge request in the project, which GitLab calls <c>iid</c>.</param>
/// <param name="Body">The text of the note as Markdown.</param>
/// <param name="IdempotencyKey">
/// A key that names this note, or <see langword="null"/> for none. With one, a later run of the step finds what it created before and creates nothing.
/// </param>
/// <param name="AllowQuickActions">
/// Whether a line of the text that starts with <c>/</c> is sent as it is, so that GitLab runs it as a quick action with the rights of the token.
/// Without it such a line is sent with <c>\</c> before the <c>/</c> and shows as text.
/// </param>
public sealed record GitLabAddNoteRequestV1(
	[ConnectionName("gitlab")] string Connection,
	string Project,
	GitLabNoteTarget Target,
	long Iid,
	string Body,
	string? IdempotencyKey = null,
	bool AllowQuickActions = false) : BaseInput;
