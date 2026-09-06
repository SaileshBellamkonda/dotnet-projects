// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Composes the filters of the client around one operation.
/// </summary>
/// <remarks>
/// <para>
/// The first filter is the outermost. The client builds the list once: its own telemetry filter first, then the filters registered in the service collection in registration order, so the pipeline
/// of a call cannot lose the telemetry and a registered filter cannot run before it. The operation itself is the innermost delegate.
/// </para>
/// </remarks>
internal sealed class OperationPipeline
{
	private readonly INetTillerOperationFilter[] _filters;

	/// <summary>Initializes a new instance of the <see cref="OperationPipeline"/> class.</summary>
	/// <param name="filters">The filters, outermost first.</param>
	/// <exception cref="ArgumentNullException"><paramref name="filters"/> is <see langword="null"/> or holds a <see langword="null"/> filter.</exception>
	internal OperationPipeline(IEnumerable<INetTillerOperationFilter> filters)
	{
		ArgumentNullException.ThrowIfNull(filters);

		_filters = [.. filters];
		foreach (INetTillerOperationFilter filter in _filters)
		{
			ArgumentNullException.ThrowIfNull(filter);
		}
	}

	/// <summary>Gets the number of filters in the pipeline.</summary>
	/// <value>The count, telemetry filter included.</value>
	internal int Count => _filters.Length;

	/// <summary>Runs an operation through the filters.</summary>
	/// <typeparam name="T">The result of the operation.</typeparam>
	/// <param name="context">The context shared by the filters.</param>
	/// <param name="operation">The operation, innermost.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns what the outermost filter returns.</returns>
	internal ValueTask<T> RunAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> operation, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(operation);

		DeviceOperationContinuation<T> next = operation;
		for (int index = _filters.Length - 1; index >= 0; index--)
		{
			INetTillerOperationFilter filter = _filters[index];
			DeviceOperationContinuation<T> inner = next;
			next = token => filter.InvokeAsync(context, inner, token);
		}

		return next(cancellationToken);
	}
}
