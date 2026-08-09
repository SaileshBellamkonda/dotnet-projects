// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ui;

/// <summary>
/// One component that a module puts into the header of a shell, such as a picker of what the module's pages are about.
/// </summary>
/// <remarks>
/// <para>
/// A module lists its items in <see cref="UiModule.HeaderItems"/>. A shell with a header renders the items of every module
/// there, ordered by <see cref="Order"/> and then by the order the modules were registered in; a shell without one ignores
/// them. The shell knows nothing of what an item is for.
/// </para>
/// <para>
/// This contract holds base class library types only, and a component is a type of <c>Microsoft.AspNetCore.Components</c>,
/// so <see cref="Component"/> is a plain <see cref="Type"/> and the contract refuses nothing about it. The registration of
/// the module (<c>AddUiModule</c>) refuses a type that is not a concrete component, so that a mistake stops the host at
/// start and not when the header is first shown.
/// </para>
/// <para>
/// The component is created by the renderer without parameters, so it takes what it needs from dependency injection.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// new UiModule("contoso", typeof(Program).Assembly)
/// {
///     HeaderItems = [new UiHeaderItem(typeof(ContosoRegionPicker), order: 10)],
/// };
/// </code>
/// </example>
public sealed record UiHeaderItem
{
	/// <summary>
	/// Describes a header item.
	/// </summary>
	/// <param name="component">The type of the component to render; a concrete component, which the registration of the module checks.</param>
	/// <param name="order">Where the item stands among the items of every module; the lower comes first.</param>
	/// <exception cref="ArgumentNullException"><paramref name="component"/> is <see langword="null"/>.</exception>
	public UiHeaderItem([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type component, int order)
	{
		ArgumentNullException.ThrowIfNull(component);

		Component = component;
		Order = order;
	}

	/// <summary>
	/// Gets the type of the component to render.
	/// </summary>
	/// <value>A <see cref="Type"/>; the registration of the module checks that it is a concrete component.</value>
	[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
	public Type Component { get; }

	/// <summary>
	/// Gets where the item stands among the items of every module.
	/// </summary>
	/// <value>An <see cref="int"/>; the lower comes first, and items of equal order follow the order of the modules.</value>
	public int Order { get; }
}
