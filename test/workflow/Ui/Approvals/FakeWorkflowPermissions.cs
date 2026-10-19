// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>
/// Stands in for the workflow module's permission provider: it grants the names a test leaves in <see cref="Granted"/>,
/// at first everything the approval screens ask about.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Exposed through a protected property on the public ApprovalsUiTestContext base class.")]
public sealed class FakeWorkflowPermissions : IUiPermissionProvider
{
	/// <inheritdoc/>
	public event EventHandler? Changed;

	/// <inheritdoc/>
	public string ModuleId => WorkflowUiModule.ID;

	/// <summary>Gets the names the user holds.</summary>
	public ISet<string> Granted { get; } = new HashSet<string>(StringComparer.Ordinal)
	{
		WorkflowApiFeatureNames.APPROVALS,
		WorkflowApiPolicyNames.APPROVALS_READ,
		WorkflowApiPolicyNames.APPROVALS_DECIDE,
	};

	/// <summary>Gets or sets what a lookup throws instead of answering.</summary>
	public Exception? Failure { get; set; }

	/// <summary>Raises <see cref="Changed"/>.</summary>
	public void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);

	/// <inheritdoc/>
	public ValueTask<bool> IsGrantedAsync(string permission, CancellationToken cancellationToken = default)
		=> Failure is { } failure ? ValueTask.FromException<bool>(failure) : ValueTask.FromResult(Granted.Contains(permission));
}
