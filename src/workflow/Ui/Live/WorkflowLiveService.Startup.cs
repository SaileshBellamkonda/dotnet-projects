// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui.Live;

internal sealed partial class WorkflowLiveService
{
	// What the browser remembers and what the API offers, each read once (the second for each task hub).
	private Task InitializeCoreAsync()
	{
		string taskHub = _hubs.Current;
		TaskCompletionSource? startSource = null;
		TaskCompletionSource? capabilitySource = null;
		Task started;
		Task capabilities;

		lock (_gate)
		{
			if (_started is null)
			{
				startSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				_started = startSource.Task;
			}

			started = _started;

			if (_capabilities is not { } known || !string.Equals(known.TaskHub, taskHub, StringComparison.Ordinal))
			{
				capabilitySource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				_capabilities = (taskHub, capabilitySource.Task);
			}

			capabilities = _capabilities.Value.Read;
		}

		// Started outside the lock: both read through the browser or the API, and may complete at once.
		if (startSource is not null)
		{
			_ = CompleteAsync(startSource, StartAsync);
		}

		if (capabilitySource is not null)
		{
			_ = CompleteAsync(capabilitySource, ReadCapabilitiesAsync);
		}

		return Task.WhenAll(started, capabilities);
	}

	// A start that fails leaves the defaults in place: the screens are then read on a timer, which needs nothing from it.
	private async Task CompleteAsync(TaskCompletionSource source, Func<Task> work)
	{
		try
		{
			await work().ConfigureAwait(false);
			source.TrySetResult();
		}
		catch (OperationCanceledException)
		{
			source.TrySetCanceled(_lifetimeToken);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			LogStartFailed(_logger, exception);
			source.TrySetResult();
		}
	}

	// The script that watches the tab, and the choice that was remembered. Neither exists before the tab is interactive.
	private async Task StartAsync()
	{
		try
		{
			_module = await _runtime.InvokeAsync<IJSObjectReference>("import", _lifetimeToken, VISIBILITY_SCRIPT).ConfigureAwait(false);
			_self = DotNetObjectReference.Create(this);
			_watcher = await _module.InvokeAsync<IJSObjectReference>("watchVisibility", _lifetimeToken, _self).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is JSException or JSDisconnectedException or OperationCanceledException or InvalidOperationException)
		{
			// Without the script the tab counts as visible, and it is followed whether it can be seen or not.
		}

		WorkflowLiveChoice? remembered = await WorkflowLiveChoiceStorage.TryReadAsync(_preferences, _runtime, _lifetimeToken).ConfigureAwait(false);

		if (remembered is not null)
		{
			Session? session;
			lock (_gate)
			{
				_choice = remembered;
				session = _current;
			}

			Replan(session);
		}

		PublishState();
	}

	// The discovery document says whether the API has the stream, and the user needs the right to read for it.
	private async Task ReadCapabilitiesAsync()
	{
		bool offered;

		try
		{
			offered = await _permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_EVENTS, _lifetimeToken).ConfigureAwait(false)
				&& await _permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_READ, _lifetimeToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (WorkflowApiCall.IsTransportFailure(exception, _lifetimeToken))
		{
			// Better to poll than to wait for an API that cannot say.
			offered = false;
		}
		catch (OperationCanceledException)
		{
			return;
		}

		Session? session;
		lock (_gate)
		{
			_pushCapable = offered;
			_pushRefused = false;
			session = _current;
		}

		Replan(session);
		PublishState();
	}
}
