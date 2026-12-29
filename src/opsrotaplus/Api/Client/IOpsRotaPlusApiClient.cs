// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// The OpsRotaPlus REST API. The acknowledge link is a page for a person and has no method.
/// </summary>
/// <remarks>
/// No credential is added: register a <see cref="DelegatingHandler"/> that adds the bearer token. A refused or failed
/// request is a response with its status code, not an exception.
/// </remarks>
[Headers("Accept: application/json")]
public partial interface IOpsRotaPlusApiClient
{
	/// <summary>Lists users.</summary>
	/// <param name="skip">How many items to leave out, or <see langword="null"/> for none.</param>
	/// <param name="take">How many items to return, 1 to 500, or <see langword="null"/> for 100.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with one page of the list.</returns>
	[Get("/opsrotaplus/v1/users")]
	Task<ApiResponse<ListResponse<UserResponse>>> ListUsersAsync(
		[Query] int? skip = null,
		[Query] int? take = null,
		CancellationToken cancellationToken = default);

	/// <summary>Gets an user.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the user.</returns>
	[Get("/opsrotaplus/v1/users/{id}")]
	Task<ApiResponse<UserResponse>> GetUserAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Creates an user.</summary>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the identifier.</returns>
	[Post("/opsrotaplus/v1/users")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<CreatedResponse>> CreateUserAsync([Body] CreateUserRequest request, CancellationToken cancellationToken = default);

	/// <summary>Changes an user.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Patch("/opsrotaplus/v1/users/{id}")]
	[Headers("Content-Type: application/json")]
	Task<IApiResponse> UpdateUserAsync(Guid id, [Body] UpdateUserRequest request, CancellationToken cancellationToken = default);

	/// <summary>Deletes an user.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Delete("/opsrotaplus/v1/users/{id}")]
	Task<IApiResponse> DeleteUserAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Lists groups.</summary>
	/// <param name="skip">How many items to leave out, or <see langword="null"/> for none.</param>
	/// <param name="take">How many items to return, 1 to 500, or <see langword="null"/> for 100.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with one page of the list.</returns>
	[Get("/opsrotaplus/v1/groups")]
	Task<ApiResponse<ListResponse<GroupResponse>>> ListGroupsAsync(
		[Query] int? skip = null,
		[Query] int? take = null,
		CancellationToken cancellationToken = default);

	/// <summary>Gets a group.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the group.</returns>
	[Get("/opsrotaplus/v1/groups/{id}")]
	Task<ApiResponse<GroupResponse>> GetGroupAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Creates a group.</summary>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with the identifier.</returns>
	[Post("/opsrotaplus/v1/groups")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<CreatedResponse>> CreateGroupAsync([Body] CreateGroupRequest request, CancellationToken cancellationToken = default);

	/// <summary>Changes a group.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="request">What to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Patch("/opsrotaplus/v1/groups/{id}")]
	[Headers("Content-Type: application/json")]
	Task<IApiResponse> UpdateGroupAsync(Guid id, [Body] UpdateGroupRequest request, CancellationToken cancellationToken = default);

	/// <summary>Deletes a group.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Delete("/opsrotaplus/v1/groups/{id}")]
	Task<IApiResponse> DeleteGroupAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>Lists the users of a group.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="skip">How many items to leave out, or <see langword="null"/> for none.</param>
	/// <param name="take">How many items to return, 1 to 500, or <see langword="null"/> for 100.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response with one page of the users.</returns>
	[Get("/opsrotaplus/v1/groups/{id}/users")]
	Task<ApiResponse<ListResponse<UserResponse>>> ListGroupUsersAsync(
		Guid id,
		[Query] int? skip = null,
		[Query] int? take = null,
		CancellationToken cancellationToken = default);

	/// <summary>Adds a user to a group.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="userId">The identifier of the user.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Put("/opsrotaplus/v1/groups/{id}/users/{userId}")]
	Task<IApiResponse> AddGroupUserAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);

	/// <summary>Removes a user from a group.</summary>
	/// <param name="id">The identifier.</param>
	/// <param name="userId">The identifier of the user.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	[Delete("/opsrotaplus/v1/groups/{id}/users/{userId}")]
	Task<IApiResponse> RemoveGroupUserAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);
}
