// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiLabel"/>.
/// </summary>
/// <remarks>
/// <para>
/// A label is read-only, so writing <see cref="Text"/> raises a <see cref="SapGuiException"/> instead of failing inside COM.
/// </para>
/// </remarks>
internal sealed class SapGuiLabel : SapGuiComponent, ISapGuiLabel
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiLabel"/> class.
	/// </summary>
	/// <param name="session">The session that tracks the COM object.</param>
	/// <param name="comObject">The component COM object.</param>
	/// <param name="componentType">The component type that SAP GUI reported.</param>
	internal SapGuiLabel(SapGuiSession session, object comObject, SapGuiComponentType componentType)
		: base(session, comObject, componentType)
	{
	}

	/// <inheritdoc />
	public override string Text
	{
		get => base.Text;
		set => throw Session.Failed(new SapGuiException("A label is read-only.") { MemberName = SapGuiMembers.TEXT });
	}
}
