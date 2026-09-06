// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Wraps every operation of the client: the place to check, record, limit or time an operation without touching the engine.
/// </summary>
/// <remarks>
/// <para>
/// The client checks a request first (no connection is made for a request that is refused), then runs the filters, then takes a lease, connects, runs the operation and releases. A filter sees the
/// whole of that: code before <c>continuation</c> runs before the lease is requested, code after it runs after the connection is released, and an exception that leaves <c>continuation</c> is the failure of the
/// operation. The filter may throw to refuse an operation, return without calling <c>continuation</c>, or call <c>continuation</c> more than once (a retry); it decides what the caller gets back.
/// </para>
/// <para>
/// Filters registered in the service collection run in registration order, the first one outermost. The client runs its own telemetry filter outside of all of them, and cannot be told to skip the
/// pipeline: every member of <see cref="INetTillerClient"/> that reaches a device goes through it. Register a filter with <c>AddOperationFilter</c> in the governance scope of the builder or as a singleton service.
/// </para>
/// <para>
/// A filter is shared by all callers and credential domains, so it must be safe for concurrent calls and keep its state per call in <see cref="DeviceOperationContext.Items"/> or in its own locals.
/// It must never write a command, an output or a secret to a log: the context holds none, and the filter should not fetch them from anywhere else.
/// </para>
/// </remarks>
public interface INetTillerOperationFilter
{
	/// <summary>Runs one operation, around the rest of the pipeline.</summary>
	/// <typeparam name="T">The result of the operation.</typeparam>
	/// <param name="context">What the filter may know about the operation; the same instance goes to every filter of the call.</param>
	/// <param name="continuation">The rest of the pipeline.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the result of the operation, or the filter's own result when it did not call <paramref name="continuation"/>.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken);
}
