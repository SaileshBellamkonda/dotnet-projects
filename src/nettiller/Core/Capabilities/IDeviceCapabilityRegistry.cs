// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>
/// Lists the capability providers that were registered for a facility, in registration order.
/// </summary>
/// <remarks>
/// <para>
/// The registry is the only place that knows where providers come from, so a lease asks it and nothing else. The container-backed registry (<see cref="ServiceProviderCapabilityRegistry"/>) answers with the closed generic
/// registrations of <see cref="IDeviceCapabilityProvider{T}"/>, which is a plain service lookup that survives trimming and native AOT; a test supplies a list-backed one. The order is the order of registration, so the
/// provider that was registered first is asked first.
/// </para>
/// </remarks>
internal interface IDeviceCapabilityRegistry
{
	/// <summary>Lists the providers of a facility.</summary>
	/// <typeparam name="T">The facility.</typeparam>
	/// <returns>The providers in registration order; empty when no plugin offers the facility. A new list on every call.</returns>
	IReadOnlyList<IDeviceCapabilityProvider<T>> GetProviders<T>()
		where T : class;
}
