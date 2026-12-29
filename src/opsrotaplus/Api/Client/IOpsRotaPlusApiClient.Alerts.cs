// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

public partial interface IOpsRotaPlusApiClient
{
	/// <summary>Lists alerts, newest first.</summary>
	/// <param name="status">Only alerts of these statuses.</param>
	/// <param name="severity">Only alerts of these severities.</param>
	/// <param name="assignmentGroupId">Only those of this assignment group, or <see langword="null"/> for all.</param>
	/// <param name="assigneeUserId">Only alerts assigned to this user.</param>
	/// <param name="openedFrom">Only alerts opened at or after this time.</param>
	/// <param name="openedBefore">Only alerts opened before this time.</param>
	/// <param name="pageSize">How many alerts to return, 1 to 500, or <see langword="null"/> for 100.</param>
	/// <param name="continuationToken">The token of the previous page.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with one page of alerts.</returns>
	[Get("/opsrotaplus/v1/alerts")]
	Task<ApiResponse<AlertPageResponse>> ListAlertsAsync(
		[Query(CollectionFormat.Multi)] string[]? status = null,
		[Query(CollectionFormat.Multi)] string[]? severity = null,
		[Query] Guid? assignmentGroupId = null,
		[Query] Guid? assigneeUserId = null,
		[Query(Format = "O")] DateTimeOffset? openedFrom = null,
		[Query(Format = "O")] DateTimeOffset? openedBefore = null,
		[Query] int? pageSize = null,
		[Query] string? continuationToken = null,
		CancellationToken cancellationToken = default);

	/// <summary>Gets an alert with its history.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the alert.</returns>
	[Get("/opsrotaplus/v1/alerts/{id}")]
	Task<ApiResponse<AlertDetailsResponse>> GetAlertAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Opens an alert, or updates the open alert of the same key.</summary>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the alert.</returns>
	[Post("/opsrotaplus/v1/alerts")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<OpenAlertResponse>> OpenAlertAsync([Body] OpenAlertRequest request, CancellationToken cancellationToken = default);

	/// <summary>Acknowledges an alert as the caller.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the status the alert had.</returns>
	[Post("/opsrotaplus/v1/alerts/{id}/acknowledge")]
	Task<ApiResponse<AlertStatusChangeResponse>> AcknowledgeAlertAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Resolves an alert as the caller.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the status the alert had.</returns>
	[Post("/opsrotaplus/v1/alerts/{id}/resolve")]
	Task<ApiResponse<AlertStatusChangeResponse>> ResolveAlertAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Moves an alert to another assignment group and pages it.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Post("/opsrotaplus/v1/alerts/{id}/reassign")]
	[Headers("Content-Type: application/json")]
	Task<IApiResponse> ReassignAlertAsync(Guid id, [Body] ReassignAlertRequest request, CancellationToken cancellationToken = default);

	/// <summary>Asks for the deadline of an alert to be read again.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Post("/opsrotaplus/v1/alerts/{id}/refresh-deadline")]
	Task<IApiResponse> RefreshAlertDeadlineAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Links a ticket to an alert.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Post("/opsrotaplus/v1/alerts/{id}/ticket")]
	[Headers("Content-Type: application/json")]
	Task<IApiResponse> LinkAlertTicketAsync(Guid id, [Body] LinkTicketRequest request, CancellationToken cancellationToken = default);
}
