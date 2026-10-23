// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Describes the registrations of a service collection as text, so that a test can compare the whole set of registrations of a call with the set it pinned.
/// </summary>
/// <remarks>
/// <para>
/// A registration is described by its lifetime, its service type, its service key (when it has one) and the way it is implemented: the type, the type of the instance, or a factory. The text never names a lambda, so it does not
/// change when the body of a factory does. The order of the registrations is not part of the description, because the container decides by the type and, for several registrations of one type, by their order, and the tests that
/// care for that order assert it themselves.
/// </para>
/// <para>
/// The latch of the default groups (<see cref="DefaultSet"/>) is left out: it is an internal registration that no service resolves, so the sets that the tests pin are the services of NetTiller, and the tests of the latch assert it by name.
/// </para>
/// </remarks>
internal static class RegistrationSet
{
	/// <summary>Describes the registrations of a service collection, in a fixed order that does not depend on the order of the registrations.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>One line for each registration except the latch of the default groups, sorted ordinally; equal registrations appear as many times as they were registered.</returns>
	internal static string[] Of(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		return [.. services.Where(static descriptor => descriptor.ServiceType != typeof(DefaultSet)).Select(Describe).Order(StringComparer.Ordinal)];
	}

	/// <summary>Describes one registration.</summary>
	/// <param name="descriptor">The registration.</param>
	/// <returns>The lifetime, the service type, the service key when there is one, and the implementation.</returns>
	internal static string Describe(ServiceDescriptor descriptor)
	{
		ArgumentNullException.ThrowIfNull(descriptor);

		string key = descriptor.IsKeyedService ? " key=" + descriptor.ServiceKey : string.Empty;
		string implementation = descriptor.IsKeyedService
			? Implementation(descriptor.KeyedImplementationInstance, descriptor.KeyedImplementationType)
			: Implementation(descriptor.ImplementationInstance, descriptor.ImplementationType);

		return descriptor.Lifetime.ToString() + " " + descriptor.ServiceType + key + " => " + implementation;
	}

	private static string Implementation(object? instance, Type? type) =>
		instance is not null ? "instance " + instance.GetType() : type is not null ? "type " + type : "factory";
}
