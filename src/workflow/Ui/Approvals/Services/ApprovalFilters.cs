// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Approvals.Services;

/// <summary>What the inbox lists, as the query of its address says it.</summary>
/// <param name="Status">The published name of a status, or <see cref="ALL"/>.</param>
/// <param name="GroupName">One of the user's groups, or <see langword="null"/> for all of them.</param>
/// <param name="InstanceId">The instance that asked, or <see langword="null"/> for any.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed record ApprovalFilters(string Status, string? GroupName, string? InstanceId)
{
	/// <summary>The status filter that leaves no status out.</summary>
	public const string ALL = "All";

	/// <summary>The name of the status in the query.</summary>
	public const string STATUS_PARAMETER = "status";

	/// <summary>The name of the group in the query.</summary>
	public const string GROUP_PARAMETER = "group";

	/// <summary>The name of the instance in the query.</summary>
	public const string INSTANCE_PARAMETER = "instance";

	private static readonly string[] _statuses =
		[ApprovalText.PENDING, ApprovalText.APPROVED, ApprovalText.DENIED, ApprovalText.TIMED_OUT, ApprovalText.CLOSED, ALL];

	/// <summary>Gets the statuses that can be chosen, the pending one first.</summary>
	public static IReadOnlyList<string> Statuses => _statuses;

	/// <summary>Gets whether anything but the default is chosen.</summary>
	public bool IsDefault => Status == ApprovalText.PENDING && GroupName is null && InstanceId is null;

	/// <summary>Reads the filters of an address.</summary>
	/// <param name="address">An absolute address.</param>
	/// <returns>The filters; a status the query does not name, or names wrongly, is the pending one.</returns>
	public static ApprovalFilters From(string address)
	{
		string? requested = ApprovalAddress.QueryValue(address, STATUS_PARAMETER);

		return new ApprovalFilters(
			Array.Find(_statuses, status => string.Equals(status, requested, StringComparison.OrdinalIgnoreCase)) ?? ApprovalText.PENDING,
			ApprovalAddress.QueryValue(address, GROUP_PARAMETER),
			ApprovalAddress.QueryValue(address, INSTANCE_PARAMETER));
	}
}
