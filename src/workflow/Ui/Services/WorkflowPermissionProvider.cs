// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Components.Authorization;

namespace GoldBull.Workflow.Ui.Services;

/// <summary>
/// The permissions of the workflow module, read from the discovery document of the selected task hub.
/// </summary>
/// <remarks>
/// One document answers every question until the user or the hub changes. A hub that answers 403 or 404 is an answer
/// too: it is kept and holds only <see cref="WorkflowUiPermissions.HUB_REFUSED"/>. Any other failed read, a rejected
/// sign-in (401) or a connection that failed included, is not kept: the next question reads again, which is what a "try again" does. A user who is not signed in holds
/// nothing, and the API is not asked: without a sign-in there is no token to ask it with.
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class WorkflowPermissionProvider : CachedUiPermissionProvider
{
	private readonly IWorkflowApiClient _client;
	private readonly WorkflowHubSelection _hubs;

	/// <summary>Initializes the provider.</summary>
	/// <param name="authenticationStateProvider">Tells who the current user is.</param>
	/// <param name="client">Reads the discovery document.</param>
	/// <param name="hubs">The task hub to read it for.</param>
	public WorkflowPermissionProvider(AuthenticationStateProvider authenticationStateProvider, IWorkflowApiClient client, WorkflowHubSelection hubs)
		: base(authenticationStateProvider)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(hubs);

		_client = client;
		_hubs = hubs;
		_hubs.Switching += Invalidate;
	}

	/// <inheritdoc/>
	public override string ModuleId => WorkflowUiModule.ID;

	/// <inheritdoc/>
	protected override async Task<IReadOnlySet<string>> LoadPermissionsAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(user);

		if (user.Identity?.IsAuthenticated != true)
		{
			return new HashSet<string>(StringComparer.Ordinal);
		}

		string hub = _hubs.Current;
		ApiResponse<EntrypointResponse> response = await _client.GetEntrypointAsync(hub, cancellationToken).ConfigureAwait(false);

		if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
		{
			return new HashSet<string>([WorkflowUiPermissions.HUB_REFUSED], StringComparer.Ordinal);
		}

		if (response is not { IsSuccessStatusCode: true, Content: { } entrypoint })
		{
			throw new HttpRequestException("The discovery document of the workflow API could not be read.", response.Error, response.StatusCode);
		}

		return WorkflowUiPermissions.From(entrypoint);
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_hubs.Switching -= Invalidate;
		}

		base.Dispose(disposing);
	}
}
