// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.CircuitBreaker;

/// <summary>
/// The registrations that the verbs of the circuit breaker made in a service collection, kept in the collection itself, so that the verb that removes the breaker takes out exactly those and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// A registration cannot always be found by its type (the validation of the options at the start of the host is registered as a factory, which no type identifies), and a removal by service type would take out registrations that other packages made, among
/// them the connection guards of other packages. The set is therefore recorded when the registrations are made: <see cref="CircuitBreakerBuilderExtensions.AddCircuitBreaker"/> and <see cref="CircuitBreakerBuilderExtensions.UpdateCircuitBreaker"/> add the descriptors
/// they made to <see cref="Descriptors"/>, and <see cref="CircuitBreakerBuilderExtensions.RemoveCircuitBreaker"/> removes those descriptors, by reference, and then this object. The presence of this object in the collection is also how a second addition of the
/// breaker knows that it has been made.
/// </para>
/// </remarks>
internal sealed class CircuitBreakerRegistrations
{
	/// <summary>Gets the descriptors that the verbs made and that the removal takes out again.</summary>
	/// <value>The descriptors, in the order they were registered. Registrations that are shared with other packages and are registered once for everyone (the open generic services of the options, the startup validator) are not among them.</value>
	internal List<ServiceDescriptor> Descriptors { get; } = [];
}
