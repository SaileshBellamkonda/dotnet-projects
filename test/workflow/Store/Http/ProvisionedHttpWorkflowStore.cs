// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Store;

/// <summary>
/// A provisioned <see cref="HttpWorkflowStore"/> together with the pieces of its in-process host a test needs in
/// order to look beneath the store: the key it currently authenticates with, and a way to send raw requests to the
/// same host.
/// </summary>
/// <remarks>
/// Returned by <see cref="HttpWorkflowStoreProvisioning.CreateProvisionedStoreAsync"/>; the ordinary conformance and
/// timing tests only ever need <see cref="Store"/> (via <see cref="HttpWorkflowStoreProvisioning.CreateStoreAsync"/>).
/// Disposing <see cref="Store"/> also disposes <see cref="Keys"/>, its admin client and the host, which restores the
/// environment variables it was configured through.
/// </remarks>
/// <param name="store">The store, bound to the provisioned hub.</param>
/// <param name="keys">The handler that attaches, and re-issues after a hub delete, the store's API key.</param>
/// <param name="host">The in-process API host the store talks to.</param>
internal sealed class ProvisionedHttpWorkflowStore(HttpWorkflowStore store, ReissuingApiKeyHandler keys, WebApplicationFactory<Program> host)
{
	/// <summary>Gets the store, bound to the provisioned hub.</summary>
	public HttpWorkflowStore Store { get; } = store;

	/// <summary>Gets the handler holding the API key the store currently authenticates with.</summary>
	public ReissuingApiKeyHandler Keys { get; } = keys;

	/// <summary>Gets the store the host serves the hub with.</summary>
	public IWorkflowStore ServedStore => host.Services.GetRequiredKeyedService<IWorkflowStore>(Store.HubName);

	/// <summary>Creates a new client for the same in-process host, carrying no credentials at all.</summary>
	/// <returns>A client the caller owns and must dispose.</returns>
	public HttpClient CreateProbeClient() => host.CreateClient();
}
