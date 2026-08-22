// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui.Approvals.Services;

/// <summary>
/// The permissions of the approval inbox module, answered by the workflow module's provider.
/// </summary>
/// <param name="services">The services of the scope, which hold the workflow module's provider.</param>
/// <remarks>
/// The workflow module's provider reads the discovery document of the selected hub once and drops it when the user or
/// the hub changes, which is just what these answers need. It is found on first use, because the providers cannot be
/// asked for while one of them is being built.
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class ApprovalPermissionProvider(IServiceProvider services) : IUiPermissionProvider
{
	private IUiPermissionProvider? _workflow;

	/// <inheritdoc/>
	public event EventHandler? Changed
	{
		add => Workflow().Changed += value;
		remove => Workflow().Changed -= value;
	}

	/// <inheritdoc/>
	public string ModuleId => WorkflowApprovalsUiModule.ID;

	/// <summary>Finds the workflow module's provider among the registered ones.</summary>
	/// <param name="providers">The registered providers.</param>
	/// <returns>The provider.</returns>
	/// <exception cref="InvalidOperationException">The workflow module has no provider.</exception>
	public static IUiPermissionProvider FindWorkflowProvider(IEnumerable<IUiPermissionProvider> providers)
	{
		ArgumentNullException.ThrowIfNull(providers);

		return providers.FirstOrDefault(static provider => string.Equals(provider.ModuleId, WorkflowUiModule.ID, StringComparison.Ordinal))
			?? throw new InvalidOperationException("The workflow module has no permission provider. Call AddWorkflowUi.");
	}

	/// <inheritdoc/>
	public ValueTask<bool> IsGrantedAsync(string permission, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(permission);

		return string.Equals(permission, WorkflowApprovalsUiPermissions.INBOX, StringComparison.Ordinal)
			? CanSeeInboxAsync(cancellationToken)
			: Workflow().IsGrantedAsync(permission, cancellationToken);
	}

	private async ValueTask<bool> CanSeeInboxAsync(CancellationToken cancellationToken)
		=> await Workflow().IsGrantedAsync(WorkflowApiFeatureNames.APPROVALS, cancellationToken).ConfigureAwait(false)
			&& await Workflow().IsGrantedAsync(WorkflowApiPolicyNames.APPROVALS_READ, cancellationToken).ConfigureAwait(false);

	private IUiPermissionProvider Workflow() => _workflow ??= FindWorkflowProvider(services.GetServices<IUiPermissionProvider>());
}
