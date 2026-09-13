// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Runs a multi-step flow against a device and disposes of any connection it opened.
/// </summary>
internal interface IDeviceRunner
{
	/// <summary>
	/// Runs <paramref name="operation"/> against <paramref name="target"/>.
	/// </summary>
	/// <typeparam name="T">The flow's result type.</typeparam>
	/// <param name="target">The device.</param>
	/// <param name="operation">The flow. It must not use the operations concurrently.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The flow's result.</returns>
	Task<T> RunAsync<T>(DeviceTarget target, Func<IDeviceOperations, CancellationToken, Task<T>> operation, CancellationToken cancellationToken);
}
