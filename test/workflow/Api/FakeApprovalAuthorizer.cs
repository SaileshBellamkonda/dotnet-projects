// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Workflow.Api;

/// <summary>
/// An <see cref="IWorkflowApprovalAuthorizer"/> that puts every caller in the groups a test names.
/// </summary>
internal sealed class FakeApprovalAuthorizer : IWorkflowApprovalAuthorizer
{
	/// <summary>Gets or sets the groups every caller is in.</summary>
	public IReadOnlyList<string> Groups { get; set; } = [];

	/// <summary>Gets or sets the exception asking for groups throws.</summary>
	public Exception? Failure { get; set; }

	/// <summary>Gets the task hubs this authorizer was asked about.</summary>
	public List<string> AskedHubs { get; } = [];

	/// <inheritdoc/>
	public Task<IReadOnlyList<string>> GetGroupsAsync(ClaimsPrincipal caller, string taskHub, CancellationToken cancellationToken = default)
	{
		AskedHubs.Add(taskHub);
		return Failure is { } failure
			? Task.FromException<IReadOnlyList<string>>(failure)
			: Task.FromResult(Groups);
	}
}
