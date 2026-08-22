// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components.Authorization;

namespace GoldBull.Workflow.Ui.Services;

/// <summary>
/// Reads the hubs the signed-in user may use, once for a tab.
/// </summary>
/// <remarks>
/// <para>
/// It asks the API's hub list directly, without asking the discovery document of a hub first: a user allowed only another
/// hub is refused the discovery of the configured one, and must still learn which hubs there are. It asks only for a
/// signed-in user, since an anonymous call would raise the shell's sign-in notice.
/// </para>
/// <para>
/// A list and a refusal of the list (<see cref="WorkflowHubListStatus.NotListable"/>) are kept until the authentication
/// state changes. Nothing else is: not being signed in, a rejected sign-in and a failed connection are asked again.
/// Questions asked while the list is read share that read. A read that takes longer than <see cref="ReadTimeout"/> is
/// given up and counts as a failed connection, since every page of a hub waits for it.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class WorkflowHubAccess : IDisposable
{
	private static readonly WorkflowHubList _signedOut = new([], WorkflowHubListStatus.SignedOut);
	private static readonly WorkflowHubList _notListable = new([], WorkflowHubListStatus.NotListable);
	private static readonly WorkflowHubList _unavailable = new([], WorkflowHubListStatus.Unavailable);

	private readonly AuthenticationStateProvider _authenticationStateProvider;
	private readonly IServiceProvider _services;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly Lock _gate = new();
	private Task<WorkflowHubList>? _read;
	private bool _disposed;

	/// <summary>Initializes the service.</summary>
	/// <param name="authenticationStateProvider">Tells whether the user is signed in, and when that changes.</param>
	/// <param name="services">Gives the client that reads the hub list, once it is needed: a host or a test that never calls the workflow API itself registers none, and is then told the list is not available.</param>
	public WorkflowHubAccess(AuthenticationStateProvider authenticationStateProvider, IServiceProvider services)
	{
		ArgumentNullException.ThrowIfNull(authenticationStateProvider);
		ArgumentNullException.ThrowIfNull(services);

		_authenticationStateProvider = authenticationStateProvider;
		_services = services;
		_authenticationStateProvider.AuthenticationStateChanged += OnAuthenticationStateChanged;
	}

	/// <summary>Gets how long the list may take to be read before it is given up.</summary>
	/// <value>Ten seconds, the limit of a permission lookup; shortened by tests.</value>
	internal TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(10);

	/// <summary>Tells which hubs the user may use.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the hubs and what the API answered.</returns>
	/// <remarks>The token ends the wait of this caller only; a read that is running goes on for the others.</remarks>
	/// <exception cref="ObjectDisposedException">The service has been disposed.</exception>
	/// <exception cref="OperationCanceledException">The wait was cancelled.</exception>
	public async ValueTask<WorkflowHubList> GetAsync(CancellationToken cancellationToken = default)
	{
		AuthenticationState state = await _authenticationStateProvider.GetAuthenticationStateAsync().WaitAsync(cancellationToken).ConfigureAwait(false);

		if (state.User.Identity?.IsAuthenticated != true)
		{
			return _signedOut;
		}

		return await GetOrStartRead().WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Cancels a read that is still running and stops watching the authentication state.</summary>
	public void Dispose()
	{
		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			_read = null;
		}

		_authenticationStateProvider.AuthenticationStateChanged -= OnAuthenticationStateChanged;
		_lifetime.Cancel();
		_lifetime.Dispose();
	}

	private Task<WorkflowHubList> GetOrStartRead()
	{
		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);

			if (_read is not null)
			{
				return _read;
			}

			Task<WorkflowHubList> read = ReadAsync(_lifetime.Token);
			_read = read;

			// Only a list and a refusal are kept; anything else is asked again by the next question.
			_ = read.ContinueWith(
				finished =>
				{
					lock (_gate)
					{
						if (ReferenceEquals(_read, finished) && finished is not { IsCompletedSuccessfully: true, Result.Status: WorkflowHubListStatus.Listed or WorkflowHubListStatus.NotListable })
						{
							_read = null;
						}
					}
				},
				CancellationToken.None,
				TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);

			return read;
		}
	}

	private async Task<WorkflowHubList> ReadAsync(CancellationToken cancellationToken)
	{
		if (_services.GetService(typeof(IWorkflowApiClient)) is not IWorkflowApiClient client)
		{
			return _unavailable;
		}

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(ReadTimeout);

		// The caller's token tells the two cancellations apart: the one of the time limit is a failure of the API.
		ApiResponse<HubListResponse>? response = await WorkflowApiCall
			.TrySendAsync(() => client.ListHubsAsync(limit.Token).WaitAsync(limit.Token), cancellationToken)
			.ConfigureAwait(false);

		if (response is { IsSuccessStatusCode: true, Content: { } list })
		{
			// A name no address can hold is left out here, so that whoever reads the list can build an address from each.
			return new WorkflowHubList([.. list.Hubs.Select(static hub => hub.Name).Where(static name => WorkflowHubName.IsValid(name))], WorkflowHubListStatus.Listed);
		}

		return response?.StatusCode == HttpStatusCode.Forbidden ? _notListable : _unavailable;
	}

	private void OnAuthenticationStateChanged(Task<AuthenticationState> state)
	{
		lock (_gate)
		{
			_read = null;
		}
	}
}
