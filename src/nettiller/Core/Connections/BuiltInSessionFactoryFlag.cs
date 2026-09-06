// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The flag that says whether the session factory of the default credential domain is the built-in one.
/// </summary>
/// <remarks>
/// <para>
/// A keyed credential domain builds the built-in factory over its own transport factories, unless the factory of the default domain is another one: a factory that the application registered, or that a verb selected
/// (<see cref="ConnectBuilderExtensions.UseSessionFactory{T}"/>), serves every domain that has none of its own. The container tells the two cases apart with this flag, which the built-in registration sets when it creates
/// the factory. The flag is read right after the factory of the default domain was resolved, so it is set when the built-in factory was created, which the container does to serve the default domain; a factory that is
/// resolved in its place leaves the flag clear unless something else asked the container for the built-in one. The check does not look at the type of the factory, which a decorator or a test double can imitate.
/// </para>
/// </remarks>
internal sealed class BuiltInSessionFactoryFlag
{
	private int _set;

	/// <summary>Gets whether the container created the built-in session factory of the default domain.</summary>
	/// <value><see langword="true"/> once <see cref="Set"/> was called.</value>
	internal bool IsSet => Volatile.Read(ref _set) == 1;

	/// <summary>Records that the container created the built-in session factory of the default domain.</summary>
	internal void Set() => Volatile.Write(ref _set, 1);
}
