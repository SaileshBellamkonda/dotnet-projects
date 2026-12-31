// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// Defines the HTTP client interface for the workflow REST API's limit and fairness routes: the limits of a task hub, its
/// fairness settings, the configuration of single fairness keys, and what runs and waits under them.
/// </summary>
/// <remarks>
/// <strong>Separate from <see cref="IWorkflowApiClient"/> because the routes are opt-in.</strong> A host maps them only by
/// choosing to (<c>MapWorkflowLimitApi</c>); read <see cref="WorkflowApiFeatureNames.LIMITS"/> in
/// <see cref="EntrypointResponse.Features"/> before offering them. Where they are not mapped, every operation answers
/// <c>404</c>, as an unknown hub does.
/// <para>
/// Every method returns <see cref="ApiResponse{T}"/> for the same reason <see cref="IWorkflowApiClient"/> does, and
/// answers <c>501</c> where the hub's store enforces no limits. Reading needs the
/// <see cref="WorkflowApiPolicyNames.LIMITS_READ"/> scope; everything else needs
/// <see cref="WorkflowApiPolicyNames.LIMITS_MANAGE"/>. The data covers the whole hub, so a caller restricted to some
/// workflow names is refused.
/// </para>
/// </remarks>
[Headers("Accept: application/json")]
public interface IWorkflowLimitApiClient
{
	/// <summary>Lists the limits the hub defines, ordered by name.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with the limits.</returns>
	[Get("/v1/api/{taskHub}/limits")]
	Task<ApiResponse<IReadOnlyList<WorkflowLimitDefinitionModel>>> ListLimitsAsync(string taskHub, CancellationToken cancellationToken = default);

	/// <summary>Reads one limit and what runs and waits under it.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="name">The name of the limit.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with the limit, or <c>404</c> when the hub neither defines it nor has a step that names it.</returns>
	[Get("/v1/api/{taskHub}/limits/{name}")]
	Task<ApiResponse<WorkflowLimitStatusResponse>> GetLimitAsync(string taskHub, string name, CancellationToken cancellationToken = default);

	/// <summary>Adds a limit or replaces the one of the same name.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="name">The name of the limit.</param>
	/// <param name="definition">The limit; its name is <paramref name="name"/>.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>204</c>, or <c>400</c> for a definition that breaks a rule or names another limit.</returns>
	[Put("/v1/api/{taskHub}/limits/{name}")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> SetLimitAsync(string taskHub, string name, [Body] WorkflowLimitDefinitionModel definition, CancellationToken cancellationToken = default);

	/// <summary>Removes a limit. Steps that name it wait until it is defined again.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="name">The name of the limit.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>204</c>, or <c>404</c> when there is no such limit.</returns>
	[Delete("/v1/api/{taskHub}/limits/{name}")]
	Task<ApiResponse<string>> DeleteLimitAsync(string taskHub, string name, CancellationToken cancellationToken = default);

	/// <summary>Reads the fairness settings of the hub.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with the settings.</returns>
	[Get("/v1/api/{taskHub}/fairness")]
	Task<ApiResponse<WorkflowFairnessSettingsModel>> GetFairnessSettingsAsync(string taskHub, CancellationToken cancellationToken = default);

	/// <summary>Replaces the fairness settings of the hub.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="settings">The new settings.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>204</c>, or <c>400</c> for settings that break a rule.</returns>
	[Put("/v1/api/{taskHub}/fairness")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> SetFairnessSettingsAsync(string taskHub, [Body] WorkflowFairnessSettingsModel settings, CancellationToken cancellationToken = default);

	/// <summary>Sets the weight and running cap of one fairness key.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="key">The fairness key.</param>
	/// <param name="configuration">The configuration; its key is <paramref name="key"/>.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>204</c>, or <c>400</c> for a configuration that breaks a rule or names another key.</returns>
	[Put("/v1/api/{taskHub}/fairness/keys/{key}")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> SetFairnessKeyAsync(string taskHub, string key, [Body] WorkflowFairnessKeyModel configuration, CancellationToken cancellationToken = default);

	/// <summary>Removes the configuration of a fairness key, which takes the defaults of the hub again.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="key">The fairness key.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>204</c>, or <c>404</c> when the key has no configuration.</returns>
	[Delete("/v1/api/{taskHub}/fairness/keys/{key}")]
	Task<ApiResponse<string>> DeleteFairnessKeyAsync(string taskHub, string key, CancellationToken cancellationToken = default);

	/// <summary>Reads what runs and waits under the 100 fairness keys with the most waiting steps.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with one entry for each key.</returns>
	[Get("/v1/api/{taskHub}/fairness/usage")]
	Task<ApiResponse<IReadOnlyList<WorkflowFairnessUsageResponse>>> GetFairnessUsageAsync(string taskHub, CancellationToken cancellationToken = default);
}
