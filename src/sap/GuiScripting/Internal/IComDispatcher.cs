// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Calls members of SAP GUI COM objects through <c>IDispatch</c> (late binding).
/// </summary>
/// <remarks>
/// <para>
/// This is the only seam through which the library reaches COM, so tests can replace it with a fake object graph. Failures surface as <see cref="SapGuiException"/>; see
/// <see cref="ComDispatcher"/>.
/// </para>
/// </remarks>
internal interface IComDispatcher
{
	/// <summary>
	/// Reads a property, or an indexed property when arguments are given.
	/// </summary>
	/// <param name="target">The COM object.</param>
	/// <param name="member">The property name.</param>
	/// <param name="args">The index arguments, if any.</param>
	/// <returns>The property value; COM objects arrive as opaque objects that the caller releases.</returns>
	object? GetProperty(object target, string member, params object?[] args);

	/// <summary>
	/// Writes a property.
	/// </summary>
	/// <param name="target">The COM object.</param>
	/// <param name="member">The property name.</param>
	/// <param name="value">The new value.</param>
	void SetProperty(object target, string member, object? value);

	/// <summary>
	/// Calls a method.
	/// </summary>
	/// <param name="target">The COM object.</param>
	/// <param name="member">The method name.</param>
	/// <param name="args">The arguments.</param>
	/// <returns>The return value, or <see langword="null"/> for a method that returns nothing.</returns>
	object? Invoke(object target, string member, params object?[] args);

	/// <summary>
	/// Releases one reference to a COM object that the caller acquired; does nothing for an object that is not a COM object.
	/// </summary>
	/// <param name="comObject">The object to release, or <see langword="null"/>.</param>
	void Release(object? comObject);
}
