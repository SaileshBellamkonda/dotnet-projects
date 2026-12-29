// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The input of <c>JiraServiceDesk/AddComment</c>.</summary>
/// <param name="Connection">The name of a <c>jira</c> connection.</param>
/// <param name="IssueKey">The key or id of the issue of the request, such as <c>HELP-12</c>.</param>
/// <param name="Text">The comment as plain text.</param>
/// <param name="Public">Whether the customer sees the comment. Without it, only agents do.</param>
/// <param name="IdempotencyKey">A key that names this comment, or <see langword="null"/> for none. With one, a later run of the step finds what it
/// created before and creates nothing.</param>
public sealed record JiraServiceDeskAddCommentRequestV1(
	[ConnectionName("jira")] string Connection,
	string IssueKey,
	string Text,
	bool Public = false,
	string? IdempotencyKey = null) : BaseInput;
