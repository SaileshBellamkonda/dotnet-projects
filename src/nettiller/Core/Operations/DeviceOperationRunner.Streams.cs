// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0004 // operation streams are experimental; NetTiller.Core implements them

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>The long-lived operations, whose result is a stream of events.</summary>
internal sealed partial class DeviceOperationRunner
{
	/// <inheritdoc/>
	public ValueTask<DeviceEventStream<TEvent>> OpenStreamAsync<TEvent>(
		DeviceEndpointLease lease,
		DeviceOperationSpec spec,
		Func<DeviceOperationScope, CancellationToken, ValueTask<IAsyncEnumerable<TEvent>>> open,
		DeviceStreamOptions? options = null,
		CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The operation runner does not open streams yet.");
}
