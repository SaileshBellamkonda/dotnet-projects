// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>A Refit client over the routes of the connectors published to a task hub.</summary>
/// <remarks>
/// A host serves these routes only by choosing to (<c>MapWorkflowConnectorApi</c>); read
/// <see cref="WorkflowApiFeatureNames.CONNECTORS"/> in discovery. Reading needs <see cref="WorkflowApiPolicyNames.CONNECTORS_READ"/>.
/// Everything else needs <see cref="WorkflowApiPolicyNames.CONNECTORS_PUBLISH"/> and a deployment that enables publishing, and
/// a test run also needs <see cref="WorkflowApiPolicyNames.WORKFLOWS_CREATE"/>.
/// </remarks>
[Headers("Accept: application/json")]
public interface IWorkflowConnectorApiClient
{
	/// <summary>Lists the connector versions of a hub, without their documents.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the versions a caller may see.</returns>
	[Get("/v1/api/{taskHub}/connectors")]
	Task<ApiResponse<IReadOnlyList<WorkflowConnectorResponse>>> ListConnectorsAsync(string taskHub, CancellationToken cancellationToken = default);

	/// <summary>Reads one connector version with its document and step names.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="name">The name of the connector.</param>
	/// <param name="version">The version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the version, or <c>404</c> for one the hub does not have or the caller may not see.</returns>
	[Get("/v1/api/{taskHub}/connectors/{name}/versions/{version}")]
	Task<ApiResponse<WorkflowConnectorDetailResponse>> GetConnectorAsync(string taskHub, string name, int version, CancellationToken cancellationToken = default);

	/// <summary>Checks a connector document without storing it.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="document">The document text.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the problems, or what publishing the document would add.</returns>
	[Post("/v1/api/{taskHub}/connectors/validate")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowConnectorValidationResponse>> ValidateConnectorAsync(string taskHub, [Body] string document, CancellationToken cancellationToken = default);

	/// <summary>Drafts a connector document from an OpenAPI document. Nothing is stored and no address is fetched.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="name">The name of the connector to draft.</param>
	/// <param name="description">The OpenAPI document, in JSON or YAML.</param>
	/// <param name="version">The version of the connector; 1 when left out.</param>
	/// <param name="operations">Patterns over operation ids or paths; every operation when left out.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the draft, or the errors that stopped the import.</returns>
	[Post("/v1/api/{taskHub}/connectors/import")]
	Task<ApiResponse<WorkflowConnectorImportResponse>> ImportConnectorAsync(
		string taskHub,
		[Query] string name,
		[Body] Stream description,
		[Query] int? version = null,
		[Query(CollectionFormat.Multi), AliasAs("operation")] IEnumerable<string>? operations = null,
		CancellationToken cancellationToken = default);

	/// <summary>Publishes a connector document. The name in the document has to be <paramref name="name"/>.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="name">The name of the connector.</param>
	/// <param name="document">The document text, which is stored as it is.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the published version.</returns>
	[Post("/v1/api/{taskHub}/connectors/{name}")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowConnectorResponse>> PublishConnectorAsync(string taskHub, string name, [Body] string document, CancellationToken cancellationToken = default);

	/// <summary>Retires a version: it leaves the step catalogue and running instances still use it.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="name">The name of the connector.</param>
	/// <param name="version">The version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the version with its new status.</returns>
	[Post("/v1/api/{taskHub}/connectors/{name}/versions/{version}/retire")]
	Task<ApiResponse<WorkflowConnectorResponse>> RetireConnectorAsync(string taskHub, string name, int version, CancellationToken cancellationToken = default);

	/// <summary>Blocks a version: every later call of it fails. It cannot be undone.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="name">The name of the connector.</param>
	/// <param name="version">The version.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the version with its new status.</returns>
	[Post("/v1/api/{taskHub}/connectors/{name}/versions/{version}/block")]
	Task<ApiResponse<WorkflowConnectorResponse>> BlockConnectorAsync(string taskHub, string name, int version, CancellationToken cancellationToken = default);

	/// <summary>Runs one operation in a workflow on a worker, through the named connection.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="name">The name of the connector.</param>
	/// <param name="version">The version.</param>
	/// <param name="operation">The operation.</param>
	/// <param name="request">The connection and the arguments.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the instance that runs the test.</returns>
	[Post("/v1/api/{taskHub}/connectors/{name}/versions/{version}/operations/{operation}/test")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<StartWorkflowResponse>> TestConnectorAsync(string taskHub, string name, int version, string operation, [Body] TestWorkflowConnectorRequest request, CancellationToken cancellationToken = default);
}
