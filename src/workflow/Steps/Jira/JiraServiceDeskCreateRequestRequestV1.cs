// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The input of <c>JiraServiceDesk/CreateRequest</c>.</summary>
/// <param name="Connection">The name of a <c>jira</c> connection.</param>
/// <param name="ServiceDeskId">The id of the service desk.</param>
/// <param name="RequestTypeId">The id of the request type.</param>
/// <param name="Summary">The summary, of one line.</param>
/// <param name="Description">The description as plain text, or <see langword="null"/> for none.</param>
/// <param name="IdempotencyKey">A key that names this request of the service desk, or <see langword="null"/> for none. With one, the request type
/// needs the field <c>Labels</c>, and a later run of the step returns the request it created before. A run right after one whose answer was lost
/// can miss that request, because the search of Jira can lag behind.</param>
public sealed record JiraServiceDeskCreateRequestRequestV1(
	[ConnectionName("jira")] string Connection,
	string ServiceDeskId,
	string RequestTypeId,
	string Summary,
	string? Description = null,
	string? IdempotencyKey = null) : BaseInput;
