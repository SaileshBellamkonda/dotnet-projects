// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>Steps that search and manage a directory within the trees, groups and attributes the host allows.</summary>
public interface ILdapSteps
{
	/// <summary>Searches below an allowed base.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or the server refuses or cannot be reached.</exception>
	[Step(Name = "Ldap/Search", Version = "V1", Label = "Search an LDAP directory",
		Description = "Returns the readable attributes of the entries that match.", ConnectionsMarked = true)]
	Task<LdapSearchResultV1> SearchV1Async(LdapSearchRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads one entry.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or the server refuses or cannot be reached.</exception>
	[Step(Name = "Ldap/GetEntry", Version = "V1", Label = "Read an LDAP entry",
		Description = "Returns the readable attributes of one entry.", ConnectionsMarked = true)]
	Task<LdapGetEntryResultV1> GetEntryV1Async(LdapGetEntryRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Creates an entry.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or the server refuses or cannot be reached.</exception>
	[Step(Name = "Ldap/CreateEntry", Version = "V1", Label = "Create an LDAP entry",
		Description = "Creates an entry below an allowed base.", ConnectionsMarked = true)]
	Task<LdapWriteResultV1> CreateEntryV1Async(LdapCreateEntryRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Replaces attributes of an entry.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or the server refuses or cannot be reached.</exception>
	[Step(Name = "Ldap/SetAttributes", Version = "V1", Label = "Set LDAP attributes",
		Description = "Replaces writable attributes of an entry.", ConnectionsMarked = true)]
	Task<LdapWriteResultV1> SetAttributesV1Async(LdapSetAttributesRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Adds a member to an allowed group.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or the server refuses or cannot be reached.</exception>
	[Step(Name = "Ldap/AddGroupMember", Version = "V1", Label = "Add an LDAP group member",
		Description = "Adds an entry to an allowed group.", ConnectionsMarked = true)]
	Task<LdapWriteResultV1> AddGroupMemberV1Async(LdapGroupMemberRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Removes a member from an allowed group.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or the server refuses or cannot be reached.</exception>
	[Step(Name = "Ldap/RemoveGroupMember", Version = "V1", Label = "Remove an LDAP group member",
		Description = "Removes an entry from an allowed group.", ConnectionsMarked = true)]
	Task<LdapWriteResultV1> RemoveGroupMemberV1Async(LdapGroupMemberRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Enables an Active Directory account.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or the server refuses or cannot be reached.</exception>
	[Step(Name = "Ldap/EnableUser", Version = "V1", Label = "Enable a directory account",
		Description = "Clears the disabled flag of an account.", ConnectionsMarked = true)]
	Task<LdapWriteResultV1> EnableUserV1Async(LdapAccountRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Disables an Active Directory account.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or the server refuses or cannot be reached.</exception>
	[Step(Name = "Ldap/DisableUser", Version = "V1", Label = "Disable a directory account",
		Description = "Sets the disabled flag of an account.", ConnectionsMarked = true)]
	Task<LdapWriteResultV1> DisableUserV1Async(LdapAccountRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Moves an entry between allowed places.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">The running step, which the engine supplies. The connection is checked against its name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the call.</param>
	/// <remarks>A repeat succeeds when the old name is gone and the new one is there; a mistyped old name looks the same.</remarks>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result.</returns>
	/// <exception cref="StepFailureException">The request or the connection is refused, or the server refuses or cannot be reached.</exception>
	[Step(Name = "Ldap/Move", Version = "V1", Label = "Move an LDAP entry",
		Description = "Moves an entry to another parent.", ConnectionsMarked = true)]
	Task<LdapWriteResultV1> MoveV1Async(LdapMoveRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
