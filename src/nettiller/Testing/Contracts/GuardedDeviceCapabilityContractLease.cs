// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// A capability lease whose teardown never replaces the verdict of a scenario.
/// </summary>
/// <remarks>See <see cref="GuardedTransportContractSession"/>.</remarks>
/// <typeparam name="T">The facility type of the provider.</typeparam>
/// <param name="inner">The lease of the harness.</param>
internal sealed class GuardedDeviceCapabilityContractLease<T>(IDeviceCapabilityContractLease<T> inner) : IDeviceCapabilityContractLease<T>
	where T : class
{
	/// <inheritdoc/>
	public DeviceCapabilityContext Context => inner.Context;

	/// <inheritdoc/>
	public bool IsAlive => inner.IsAlive;

	/// <inheritdoc/>
	public ValueTask ProbeAsync(T facility, CancellationToken cancellationToken) => inner.ProbeAsync(facility, cancellationToken);

	/// <inheritdoc/>
	public ValueTask EndAsync(CancellationToken cancellationToken) => inner.EndAsync(cancellationToken);

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failing teardown must not replace the verdict of the scenario; the disposal clauses have scenarios of their own.")]
	public async ValueTask DisposeAsync()
	{
		try
		{
			await inner.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			_ = ex;
		}
	}
}
