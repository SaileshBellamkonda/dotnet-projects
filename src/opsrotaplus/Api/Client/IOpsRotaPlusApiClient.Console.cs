// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

public partial interface IOpsRotaPlusApiClient
{
	/// <summary>Gets who the caller is as a user of the rota, and what the caller may do.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the caller.</returns>
	[Get("/opsrotaplus/v1/me")]
	Task<ApiResponse<MeResponse>> GetMeAsync(CancellationToken cancellationToken = default);

	/// <summary>Lists the overrides that overlap a period.</summary>
	/// <param name="assignmentGroupId">The assignment group, or <see langword="null"/> for every group.</param>
	/// <param name="from">The start of the period. Required by the API.</param>
	/// <param name="until">The end of the period. Required by the API.</param>
	/// <param name="includeCancelled">Whether cancelled overrides are listed too.</param>
	/// <param name="skip">How many items to leave out, or <see langword="null"/> for none.</param>
	/// <param name="take">How many items to return, 1 to 500, or <see langword="null"/> for 100.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with one page of the list.</returns>
	[Get("/opsrotaplus/v1/overrides")]
	Task<ApiResponse<ListResponse<OverrideResponse>>> ListOverridesAsync(
		[Query] Guid? assignmentGroupId = null,
		[Query(Format = "O")] DateTimeOffset? from = null,
		[Query(Format = "O")][AliasAs("to")] DateTimeOffset? until = null,
		[Query] bool? includeCancelled = null,
		[Query] int? skip = null,
		[Query] int? take = null,
		CancellationToken cancellationToken = default);

	/// <summary>Gets an override.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the override.</returns>
	[Get("/opsrotaplus/v1/overrides/{id}")]
	Task<ApiResponse<OverrideResponse>> GetOverrideAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Hands on-call time over to another person.</summary>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the identifier.</returns>
	[Post("/opsrotaplus/v1/overrides")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<CreatedResponse>> CreateOverrideAsync([Body] CreateOverrideRequest request, CancellationToken cancellationToken = default);

	/// <summary>Cancels an override.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Delete("/opsrotaplus/v1/overrides/{id}")]
	Task<IApiResponse> CancelOverrideAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Lists who is on call in an assignment group over a period, cut into stretches.</summary>
	/// <param name="id">The assignment group.</param>
	/// <param name="from">The start of the period. Required by the API.</param>
	/// <param name="until">The end of the period, at most 366 days later. Required by the API.</param>
	/// <param name="skip">How many items to leave out, or <see langword="null"/> for none.</param>
	/// <param name="take">How many items to return, 1 to 500, or <see langword="null"/> for 100.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with one page of the list.</returns>
	[Get("/opsrotaplus/v1/assignment-groups/{id}/schedule")]
	Task<ApiResponse<ListResponse<ScheduleSegmentResponse>>> GetScheduleAsync(
		Guid id,
		[Query(Format = "O")] DateTimeOffset? from = null,
		[Query(Format = "O")][AliasAs("to")] DateTimeOffset? until = null,
		[Query] int? skip = null,
		[Query] int? take = null,
		CancellationToken cancellationToken = default);

	/// <summary>Lists calendar feeds: the caller's own, or all of them for a manager.</summary>
	/// <param name="skip">How many items to leave out, or <see langword="null"/> for none.</param>
	/// <param name="take">How many items to return, 1 to 500, or <see langword="null"/> for 100.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with one page of the list.</returns>
	[Get("/opsrotaplus/v1/calendar-feeds")]
	Task<ApiResponse<ListResponse<CalendarFeedResponse>>> ListCalendarFeedsAsync(
		[Query] int? skip = null,
		[Query] int? take = null,
		CancellationToken cancellationToken = default);

	/// <summary>Creates a calendar feed. The answer is the only one that holds its address.</summary>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the identifier and the address.</returns>
	[Post("/opsrotaplus/v1/calendar-feeds")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<CreatedCalendarFeedResponse>> CreateCalendarFeedAsync([Body] CreateCalendarFeedRequest request, CancellationToken cancellationToken = default);

	/// <summary>Revokes a calendar feed, so that its address stops working.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Delete("/opsrotaplus/v1/calendar-feeds/{id}")]
	Task<IApiResponse> RevokeCalendarFeedAsync(Guid id, CancellationToken cancellationToken = default);
}
