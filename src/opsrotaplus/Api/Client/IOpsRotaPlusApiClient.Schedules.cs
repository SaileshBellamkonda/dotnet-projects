// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

public partial interface IOpsRotaPlusApiClient
{
	/// <summary>Lists assignment groups.</summary>
	/// <param name="skip">How many items to leave out, or <see langword="null"/> for none.</param>
	/// <param name="take">How many items to return, 1 to 500, or <see langword="null"/> for 100.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with one page of the list.</returns>
	[Get("/opsrotaplus/v1/assignment-groups")]
	Task<ApiResponse<ListResponse<AssignmentGroupResponse>>> ListAssignmentGroupsAsync(
		[Query] int? skip = null,
		[Query] int? take = null,
		CancellationToken cancellationToken = default);

	/// <summary>Gets an assignment group.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the assignment group.</returns>
	[Get("/opsrotaplus/v1/assignment-groups/{id}")]
	Task<ApiResponse<AssignmentGroupResponse>> GetAssignmentGroupAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Creates an assignment group.</summary>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the identifier.</returns>
	[Post("/opsrotaplus/v1/assignment-groups")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<CreatedResponse>> CreateAssignmentGroupAsync(
		[Body] CreateAssignmentGroupRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Changes an assignment group.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Patch("/opsrotaplus/v1/assignment-groups/{id}")]
	[Headers("Content-Type: application/json")]
	Task<IApiResponse> UpdateAssignmentGroupAsync(Guid id, [Body] UpdateAssignmentGroupRequest request, CancellationToken cancellationToken = default);

	/// <summary>Deletes an assignment group.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Delete("/opsrotaplus/v1/assignment-groups/{id}")]
	Task<IApiResponse> DeleteAssignmentGroupAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Lists shifts.</summary>
	/// <param name="assignmentGroupId">The assignment group whose shifts are listed. Give this or the user.</param>
	/// <param name="userId">The user whose shifts are listed. Give this or the assignment group.</param>
	/// <param name="from">The start of the window. Required by the API.</param>
	/// <param name="until">The end of the window. Required by the API.</param>
	/// <param name="skip">How many items to leave out, or <see langword="null"/> for none.</param>
	/// <param name="take">How many items to return, 1 to 500, or <see langword="null"/> for 100.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with one page of the list.</returns>
	[Get("/opsrotaplus/v1/shifts")]
	Task<ApiResponse<ListResponse<ShiftResponse>>> ListShiftsAsync(
		[Query] Guid? assignmentGroupId = null,
		[Query] Guid? userId = null,
		[Query(Format = "O")] DateTimeOffset? from = null,
		[Query(Format = "O")][AliasAs("to")] DateTimeOffset? until = null,
		[Query] int? skip = null,
		[Query] int? take = null,
		CancellationToken cancellationToken = default);

	/// <summary>Gets a shift.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the shift.</returns>
	[Get("/opsrotaplus/v1/shifts/{id}")]
	Task<ApiResponse<ShiftResponse>> GetShiftAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Creates a shift.</summary>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the identifier.</returns>
	[Post("/opsrotaplus/v1/shifts")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<CreatedResponse>> CreateShiftAsync([Body] CreateShiftRequest request, CancellationToken cancellationToken = default);

	/// <summary>Changes a shift.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Patch("/opsrotaplus/v1/shifts/{id}")]
	[Headers("Content-Type: application/json")]
	Task<IApiResponse> UpdateShiftAsync(Guid id, [Body] UpdateShiftRequest request, CancellationToken cancellationToken = default);

	/// <summary>Deletes a shift.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Delete("/opsrotaplus/v1/shifts/{id}")]
	Task<IApiResponse> DeleteShiftAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Lists escalation levels.</summary>
	/// <param name="assignmentGroupId">Only those of this assignment group, or <see langword="null"/> for all.</param>
	/// <param name="skip">How many items to leave out, or <see langword="null"/> for none.</param>
	/// <param name="take">How many items to return, 1 to 500, or <see langword="null"/> for 100.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with one page of the list.</returns>
	[Get("/opsrotaplus/v1/escalation-levels")]
	Task<ApiResponse<ListResponse<EscalationLevelResponse>>> ListEscalationLevelsAsync(
		[Query] Guid? assignmentGroupId = null,
		[Query] int? skip = null,
		[Query] int? take = null,
		CancellationToken cancellationToken = default);

	/// <summary>Gets an escalation level.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the escalation level.</returns>
	[Get("/opsrotaplus/v1/escalation-levels/{id}")]
	Task<ApiResponse<EscalationLevelResponse>> GetEscalationLevelAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Creates an escalation level.</summary>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the identifier.</returns>
	[Post("/opsrotaplus/v1/escalation-levels")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<CreatedResponse>> CreateEscalationLevelAsync(
		[Body] CreateEscalationLevelRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Changes an escalation level.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Patch("/opsrotaplus/v1/escalation-levels/{id}")]
	[Headers("Content-Type: application/json")]
	Task<IApiResponse> UpdateEscalationLevelAsync(Guid id, [Body] UpdateEscalationLevelRequest request, CancellationToken cancellationToken = default);

	/// <summary>Deletes an escalation level.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Delete("/opsrotaplus/v1/escalation-levels/{id}")]
	Task<IApiResponse> DeleteEscalationLevelAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Lists automation rules.</summary>
	/// <param name="skip">How many items to leave out, or <see langword="null"/> for none.</param>
	/// <param name="take">How many items to return, 1 to 500, or <see langword="null"/> for 100.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with one page of the list.</returns>
	[Get("/opsrotaplus/v1/automation-rules")]
	Task<ApiResponse<ListResponse<AutomationRuleResponse>>> ListAutomationRulesAsync(
		[Query] int? skip = null,
		[Query] int? take = null,
		CancellationToken cancellationToken = default);

	/// <summary>Gets an automation rule.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the automation rule.</returns>
	[Get("/opsrotaplus/v1/automation-rules/{id}")]
	Task<ApiResponse<AutomationRuleResponse>> GetAutomationRuleAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Creates an automation rule.</summary>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the identifier.</returns>
	[Post("/opsrotaplus/v1/automation-rules")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<CreatedResponse>> CreateAutomationRuleAsync(
		[Body] CreateAutomationRuleRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Changes an automation rule.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Patch("/opsrotaplus/v1/automation-rules/{id}")]
	[Headers("Content-Type: application/json")]
	Task<IApiResponse> UpdateAutomationRuleAsync(Guid id, [Body] UpdateAutomationRuleRequest request, CancellationToken cancellationToken = default);

	/// <summary>Deletes an automation rule.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Delete("/opsrotaplus/v1/automation-rules/{id}")]
	Task<IApiResponse> DeleteAutomationRuleAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Lists who is on call.</summary>
	/// <param name="at">The instant, or <see langword="null"/> for now.</param>
	/// <param name="assignmentGroupId">Only those of this assignment group, or <see langword="null"/> for all.</param>
	/// <param name="skip">How many items to leave out, or <see langword="null"/> for none.</param>
	/// <param name="take">How many items to return, 1 to 500, or <see langword="null"/> for 100.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with one page of the shifts that cover the instant.</returns>
	[Get("/opsrotaplus/v1/oncall")]
	Task<ApiResponse<ListResponse<OnCallResponse>>> ListOnCallAsync(
		[Query(Format = "O")] DateTimeOffset? at = null,
		[Query] Guid? assignmentGroupId = null,
		[Query] int? skip = null,
		[Query] int? take = null,
		CancellationToken cancellationToken = default);

	/// <summary>Lists SLA targets.</summary>
	/// <param name="assignmentGroupId">Only those of this assignment group, or <see langword="null"/> for all.</param>
	/// <param name="skip">How many items to leave out, or <see langword="null"/> for none.</param>
	/// <param name="take">How many items to return, 1 to 500, or <see langword="null"/> for 100.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with one page of the list.</returns>
	[Get("/opsrotaplus/v1/sla-targets")]
	Task<ApiResponse<ListResponse<SlaTargetResponse>>> ListSlaTargetsAsync(
		[Query] Guid? assignmentGroupId = null,
		[Query] int? skip = null,
		[Query] int? take = null,
		CancellationToken cancellationToken = default);

	/// <summary>Gets an SLA target.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the SLA target.</returns>
	[Get("/opsrotaplus/v1/sla-targets/{id}")]
	Task<ApiResponse<SlaTargetResponse>> GetSlaTargetAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Creates an SLA target.</summary>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the identifier.</returns>
	[Post("/opsrotaplus/v1/sla-targets")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<CreatedResponse>> CreateSlaTargetAsync([Body] CreateSlaTargetRequest request, CancellationToken cancellationToken = default);

	/// <summary>Changes an SLA target.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Patch("/opsrotaplus/v1/sla-targets/{id}")]
	[Headers("Content-Type: application/json")]
	Task<IApiResponse> UpdateSlaTargetAsync(Guid id, [Body] UpdateSlaTargetRequest request, CancellationToken cancellationToken = default);

	/// <summary>Deletes an SLA target.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Delete("/opsrotaplus/v1/sla-targets/{id}")]
	Task<IApiResponse> DeleteSlaTargetAsync(Guid id, CancellationToken cancellationToken = default);
}
