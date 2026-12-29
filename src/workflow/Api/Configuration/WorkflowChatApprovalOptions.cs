// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Configuration;

/// <summary>Configures deciding approvals from chat services. A service that is not set here decides nothing.</summary>
/// <remarks>
/// Settable properties, not <c>init</c>, so that the configuration binder sets them: see
/// <see cref="WorkflowApiOptions"/>'s remarks.
/// </remarks>
public sealed class WorkflowChatApprovalOptions
{
	/// <summary>Gets or sets the settings of Slack.</summary>
	/// <value><see langword="null"/> by default: no approval is decided from Slack.</value>
	public WorkflowChatProviderOptions? Slack { get; set; }

	/// <summary>Gets or sets the settings of Microsoft Teams.</summary>
	/// <value><see langword="null"/> by default: no approval is decided from Teams.</value>
	public WorkflowChatProviderOptions? Teams { get; set; }

	/// <summary>Gets the settings of one chat service.</summary>
	/// <param name="provider">The chat service.</param>
	/// <returns>The settings, or <see langword="null"/> when the service is not set.</returns>
	internal WorkflowChatProviderOptions? For(WorkflowChatProvider provider)
		=> provider switch
		{
			WorkflowChatProvider.Slack => Slack,
			WorkflowChatProvider.Teams => Teams,
			_ => null,
		};
}
