// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>Steps that manage users of Microsoft Entra ID within the domains, groups and properties the host allows.</summary>
public interface IEntraSteps
{
	/// <summary>Reads one user.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or Microsoft Graph refuses or cannot be reached.</exception>
	[Step(Name = "Entra/GetUser", Version = "V1", Label = "Read an Entra user",
		Description = "Returns a user of an allowed domain.", ConnectionsMarked = true)]
	Task<EntraUserResultV1> GetUserV1Async(EntraUserRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Finds users by a property.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or Microsoft Graph refuses or cannot be reached.</exception>
	[Step(Name = "Entra/FindUsers", Version = "V1", Label = "Find Entra users",
		Description = "Returns the users of allowed domains that match.", ConnectionsMarked = true)]
	Task<EntraFindUsersResultV1> FindUsersV1Async(EntraFindUsersRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Creates a user with a password that is never returned.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or Microsoft Graph refuses or cannot be reached.</exception>
	[Step(Name = "Entra/CreateUser", Version = "V1", Label = "Create an Entra user",
		Description = "Creates a user in an allowed domain.", ConnectionsMarked = true)]
	Task<EntraWriteResultV1> CreateUserV1Async(EntraCreateUserRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Sets listed properties of a user.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or Microsoft Graph refuses or cannot be reached.</exception>
	[Step(Name = "Entra/UpdateUser", Version = "V1", Label = "Update an Entra user",
		Description = "Sets listed properties of a user.", ConnectionsMarked = true)]
	Task<EntraWriteResultV1> UpdateUserV1Async(EntraUpdateUserRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Enables or disables an account.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or Microsoft Graph refuses or cannot be reached.</exception>
	[Step(Name = "Entra/SetAccountEnabled", Version = "V1", Label = "Enable or disable an Entra account",
		Description = "Sets whether an account can sign in.", ConnectionsMarked = true)]
	Task<EntraWriteResultV1> SetAccountEnabledV1Async(EntraSetAccountEnabledRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Adds a user to an allowed group.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or Microsoft Graph refuses or cannot be reached.</exception>
	[Step(Name = "Entra/AddGroupMember", Version = "V1", Label = "Add an Entra group member",
		Description = "Adds a user to an allowed group.", ConnectionsMarked = true)]
	Task<EntraWriteResultV1> AddGroupMemberV1Async(EntraGroupMemberRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Removes a user from an allowed group.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or Microsoft Graph refuses or cannot be reached.</exception>
	[Step(Name = "Entra/RemoveGroupMember", Version = "V1", Label = "Remove an Entra group member",
		Description = "Removes a user from an allowed group.", ConnectionsMarked = true)]
	Task<EntraWriteResultV1> RemoveGroupMemberV1Async(EntraGroupMemberRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Ends the sign-in sessions of a user.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or Microsoft Graph refuses or cannot be reached.</exception>
	[Step(Name = "Entra/RevokeSignInSessions", Version = "V1", Label = "Revoke Entra sign-in sessions",
		Description = "Makes a user sign in again everywhere.", ConnectionsMarked = true)]
	Task<EntraWriteResultV1> RevokeSignInSessionsV1Async(EntraUserRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
