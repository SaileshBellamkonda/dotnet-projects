// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="INetTillerOperationFilter"/> that reports when it runs and what it saw, and can refuse an operation.
/// </summary>
/// <param name="name">The name that prefixes the events of this filter.</param>
/// <param name="events">The log that receives <c>name:before</c> and <c>name:after</c>.</param>
internal sealed class RecordingOperationFilter(string name, EventLog events) : INetTillerOperationFilter
{
	private readonly Lock _gate = new();

	private readonly List<DeviceOperationContext> _contexts = [];

	/// <summary>Gets a snapshot of the contexts the filter saw, in order.</summary>
	public IReadOnlyList<DeviceOperationContext> Contexts
	{
		get
		{
			lock (_gate)
			{
				return [.. _contexts];
			}
		}
	}

	/// <summary>Gets or sets an exception that the filter throws instead of calling the continuation.</summary>
	public Exception? Refuse { get; set; }

	/// <inheritdoc/>
	public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(continuation);

		lock (_gate)
		{
			_contexts.Add(context);
		}

		events.Add(name + ":before");
		if (Refuse is { } refusal)
		{
			throw refusal;
		}

		try
		{
			return await continuation(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			events.Add(name + ":after");
		}
	}
}
