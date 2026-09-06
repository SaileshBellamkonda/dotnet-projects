// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The rest of the pipeline of an operation: the filters after the current one and, at the end, the operation itself.
/// </summary>
/// <typeparam name="T">The result of the operation.</typeparam>
/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
/// <returns>A <see cref="ValueTask{TResult}"/> that returns the result of the operation.</returns>
/// <remarks>
/// <para>Each call runs everything after the filter again: the lease, the connection, the operation and the release. A filter that calls it twice (a retry) opens a second connection.</para>
/// </remarks>
public delegate ValueTask<T> DeviceOperationContinuation<T>(CancellationToken cancellationToken);
