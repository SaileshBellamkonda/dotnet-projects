// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

internal sealed partial class HttpWorkflowStore
{
	/// <summary>The problem type the store plane gives the <c>404</c> for a connector version the hub does not have.</summary>
	private const string CONNECTOR_NOT_FOUND_PROBLEM_TYPE = "urn:goldbull:workflow:connector-not-found";

	#region IWorkflowConnectorStore

	/// <inheritdoc/>
	/// <remarks>Nothing is sent for a name no connector can have: <see langword="null"/>.</remarks>
	public async Task<WorkflowConnectorVersion?> GetConnectorAsync(string name, int version, string? knownSha256 = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		// The name is a segment of the path, so one such as ".." would address another route.
		if (!WorkflowConnectorLimits.IsValidName(name))
		{
			return null;
		}

		ApiResponse<WorkflowConnectorVersion> response = await ExecuteAsync(
			StoreMetrics.OPERATION_GET_CONNECTOR,
			ct => client.GetConnectorAsync(HubName, name, version, knownSha256, ct),
			cancellationToken).ConfigureAwait(false);

		if (response.StatusCode == HttpStatusCode.NotFound && HasProblemType(response, CONNECTOR_NOT_FOUND_PROBLEM_TYPE))
		{
			return null;
		}

		return response.IsSuccessStatusCode && response.Content is { } connector
			? connector
			: throw TranslateConnectorFailure(response);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<WorkflowConnectorVersion>> ListConnectorsAsync(CancellationToken cancellationToken = default)
	{
		ApiResponse<IReadOnlyList<WorkflowConnectorVersion>> response = await ExecuteAsync(
			StoreMetrics.OPERATION_LIST_CONNECTORS,
			ct => client.ListConnectorsAsync(HubName, ct),
			cancellationToken).ConfigureAwait(false);

		return response.IsSuccessStatusCode && response.Content is { } connectors
			? connectors
			: throw TranslateConnectorFailure(response);
	}

	#endregion
}
