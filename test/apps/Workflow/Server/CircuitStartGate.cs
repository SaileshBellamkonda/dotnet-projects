// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.SignalR;

namespace GoldBull.Apps.Workflow.Server;

/// <summary>
/// Holds the start of every circuit of the host until it is released, so that a test can act in the time between a browser
/// asking for its circuit and the circuit rendering, which is a few tens of milliseconds otherwise.
/// </summary>
/// <remarks>
/// A circuit is told the address of the page it starts on, and only that, so what a browser does with its address in this
/// time is what the circuit does not know about. Once released, the gate lets every start through.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Handed to the factory of the host from the browser test projects via ProjectReference.")]
public sealed class CircuitStartGate : IHubFilter, IDisposable
{
	private const string START_CIRCUIT = "StartCircuit";

	// A test that never releases the gate must end, with a circuit that failed to start.
	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(30);

	private readonly ManualResetEventSlim _requested = new();
	private readonly Lock _sync = new();
	private bool _isDisposed;
	private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Waits until a browser has asked for a circuit.</summary>
	/// <param name="timeout">How long to wait.</param>
	/// <returns><see langword="true"/> when a browser asked for one; <see langword="false"/> when the time was up.</returns>
	public bool WaitForRequest(TimeSpan timeout) => _requested.Wait(timeout);

	/// <summary>Lets the circuits start, the one that is held and every later one.</summary>
	public void Release() => _released.TrySetResult();

	/// <inheritdoc/>
	public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
	{
		ArgumentNullException.ThrowIfNull(invocationContext);
		ArgumentNullException.ThrowIfNull(next);

		if (string.Equals(invocationContext.HubMethodName, START_CIRCUIT, StringComparison.Ordinal))
		{
			SignalRequest();
			await _released.Task.WaitAsync(_limit).ConfigureAwait(false);
		}

		return await next(invocationContext).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		Release();

		lock (_sync)
		{
			_isDisposed = true;
			_requested.Dispose();
		}
	}

	// A circuit of a host that is stopping can start after the test has disposed the gate.
	private void SignalRequest()
	{
		lock (_sync)
		{
			if (!_isDisposed)
			{
				_requested.Set();
			}
		}
	}
}
