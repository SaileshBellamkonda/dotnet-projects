// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Attaches one hub's current dynamic API key to every store-plane request, and keeps that key usable across a hub
/// delete and re-create the way a real operator would: by issuing a new one.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Why a handler rather than a fixed default header.</strong> Deleting a hub deliberately revokes every
/// dynamic API key issued for it (<c>DELETE /v1/api/{taskHub}/admin</c> does it explicitly, and the
/// <c>SP_DELETE_HUB</c> stored procedure does it again), so a key minted before the delete is dead afterwards — an
/// operator who re-creates the hub must issue a new key. A fixed <c>X-API-Key</c> default header would keep sending
/// the revoked key and fail with <c>401</c> on the first store call after
/// <c>IWorkflowStoreLifecycle.DeleteAsync</c> + <c>CreateIfNotExistsAsync</c>, which the conformance kit's
/// <c>DeleteAsync_RemovesEveryInstanceTheTaskHubHeld</c> exercises.
/// </para>
/// <para>
/// <strong>What it watches.</strong> After a successful <c>DELETE /v1/api/{taskHub}/admin</c> it forgets the key
/// (the server just revoked it). After a successful <c>POST /v1/api/{taskHub}/admin/create</c> it issues a fresh
/// key through <see cref="HttpWorkflowStoreProvisioning.IssueStoreApiKeyAsync"/> — but only when no usable key is
/// held, so the idempotent <c>CreateIfNotExistsAsync</c> on a hub that still exists does not pile up keys. Admin
/// requests (<c>/v1/api/{taskHub}/admin*</c>) never carry the key; they authenticate with the admin JWT the
/// owning <see cref="HttpClient"/> sends as its default <c>Authorization</c> header.
/// </para>
/// <para>
/// <strong>Thread safety.</strong> The current key is read and replaced atomically, so concurrent store calls (the
/// conformance kit issues overlapping claims) always see either the previous key or the new one, never a torn
/// value. Two racing re-creates may each issue a key; the first one published wins and the other is simply never
/// used, which is harmless.
/// </para>
/// </remarks>
/// <param name="hubName">The task hub whose admin routes this handler watches.</param>
/// <param name="initialKey">The key already issued for the hub when the handler is created.</param>
/// <param name="adminClient">
/// A client carrying the admin JWT, used to issue replacement keys. Owned by this handler and disposed with it.
/// </param>
/// <param name="owner">
/// What keeps the in-process host the store talks to alive, disposed after <paramref name="adminClient"/> so the host stops and
/// takes its process-wide configuration with it. <see langword="null"/> when the host belongs to someone else.
/// </param>
internal sealed class ReissuingApiKeyHandler(string hubName, string initialKey, HttpClient adminClient, IDisposable? owner = null) : DelegatingHandler
{
	private const string API_KEY_HEADER = "X-API-Key";

	private readonly string _adminPath = $"/v1/api/{Uri.EscapeDataString(hubName)}/admin";
	private string? _currentKey = initialKey;

	/// <summary>Gets the key currently attached to store-plane requests, or <see langword="null"/> while the hub is deleted and no replacement has been issued.</summary>
	public string? CurrentKey => Volatile.Read(ref _currentKey);

	/// <inheritdoc/>
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		string path = request.RequestUri?.AbsolutePath ?? string.Empty;
		if (!IsAdminPath(path) && CurrentKey is { } apiKey)
		{
			request.Headers.Remove(API_KEY_HEADER);
			request.Headers.Add(API_KEY_HEADER, apiKey);
		}

		HttpResponseMessage response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
		try
		{
			if (response.IsSuccessStatusCode)
			{
				await ObserveHubLifecycleAsync(request.Method, path, cancellationToken).ConfigureAwait(false);
			}
		}
		catch
		{
			response.Dispose();
			throw;
		}

		return response;
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			adminClient.Dispose();
			owner?.Dispose();
		}

		base.Dispose(disposing);
	}

	/// <summary>Forgets the key after a successful hub delete, and issues a new one after a successful hub create when none is held.</summary>
	/// <param name="method">The HTTP method of the request that just succeeded.</param>
	/// <param name="path">The absolute path of the request that just succeeded.</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	private async Task ObserveHubLifecycleAsync(HttpMethod method, string path, CancellationToken cancellationToken)
	{
		if (method == HttpMethod.Delete && string.Equals(path, _adminPath, StringComparison.OrdinalIgnoreCase))
		{
			Volatile.Write(ref _currentKey, null);
		}
		else if (method == HttpMethod.Post
			&& string.Equals(path, $"{_adminPath}/create", StringComparison.OrdinalIgnoreCase)
			&& CurrentKey is null)
		{
			string freshKey = await HttpWorkflowStoreProvisioning.IssueStoreApiKeyAsync(adminClient, hubName, cancellationToken).ConfigureAwait(false);
			Interlocked.CompareExchange(ref _currentKey, freshKey, null);
		}
	}

	/// <summary>Determines whether a path is the hub's admin plane — <c>.../admin</c> itself or anything beneath it.</summary>
	/// <param name="path">The absolute path of the request.</param>
	/// <returns><see langword="true"/> for an admin-plane path; otherwise <see langword="false"/>.</returns>
	private bool IsAdminPath(string path)
		=> path.StartsWith(_adminPath, StringComparison.OrdinalIgnoreCase)
			&& (path.Length == _adminPath.Length || path[_adminPath.Length] == '/');
}
