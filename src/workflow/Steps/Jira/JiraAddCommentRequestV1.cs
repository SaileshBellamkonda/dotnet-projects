// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The input of <c>Jira/AddComment</c>.</summary>
/// <param name="Connection">The name of a <c>jira</c> connection.</param>
/// <param name="IssueKey">The key or id of the issue, such as <c>OPS-12</c>.</param>
/// <param name="Text">The comment as plain text. Jira shows it as it is written.</param>
/// <param name="IdempotencyKey">
/// A key that names this comment, or <see langword="null"/> for none. With one, the comment gets a property made from the key, and a later run
/// of the step that finds it among the 100 newest comments of the issue, added by the account of the connection, adds nothing. Runs at the same
/// time can each add one.
/// </param>
public sealed record JiraAddCommentRequestV1(
	[ConnectionName("jira")] string Connection,
	string IssueKey,
	string Text,
	string? IdempotencyKey = null) : BaseInput;
