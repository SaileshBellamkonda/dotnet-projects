// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Testing.Internal;

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// A control of a mocked screen. A test sets its state before the code under test runs, and reads it afterwards.
/// </summary>
public class SapGuiMockElement
{
	internal SapGuiMockElement(string id, SapGuiComponentType type)
	{
		Id = id;
		Type = type;
	}

	/// <summary>Gets the component ID relative to the window.</summary>
	/// <value>For example <c>usr/txtRSYST-BNAME</c>.</value>
	public string Id { get; }

	/// <summary>Gets the component name.</summary>
	/// <value>The last part of the ID without its type prefix.</value>
	public string Name => MockIds.Name(Id);

	/// <summary>Gets the component type.</summary>
	/// <value>The type.</value>
	public SapGuiComponentType Type { get; }

	/// <summary>Gets or sets the text of the control.</summary>
	/// <value>The text.</value>
	public string Text { get; set; } = string.Empty;

	/// <summary>Gets or sets the tooltip.</summary>
	/// <value>The tooltip.</value>
	public string Tooltip { get; set; } = string.Empty;

	/// <summary>Gets or sets a value indicating whether the control accepts input.</summary>
	/// <value>The default is <see langword="true"/>.</value>
	public bool IsChangeable { get; set; } = true;

	/// <summary>Gets or sets a value indicating whether a check box, radio button or tab is selected.</summary>
	/// <value><see langword="true"/> when selected.</value>
	public bool IsSelected { get; set; }

	/// <summary>Gets or sets a value indicating whether a field is mandatory.</summary>
	/// <value><see langword="true"/> for a required field.</value>
	public bool IsRequired { get; set; }

	/// <summary>Gets or sets a value indicating whether a field takes numbers only.</summary>
	/// <value><see langword="true"/> for a numeric field.</value>
	public bool IsNumerical { get; set; }

	/// <summary>Gets or sets the longest content of a field.</summary>
	/// <value>The length; 0 when the test does not set it.</value>
	public int MaxLength { get; set; }

	/// <summary>Gets or sets the caret position in a field.</summary>
	/// <value>The position.</value>
	public int CaretPosition { get; set; }

	internal string? SubType { get; init; }

	// Character position, which FindByLabel reads.
	internal int Row { get; set; }

	internal int Column { get; set; }

	internal virtual object? Get(MockElementCall call) => call.Member switch
	{
		"Selected" => IsSelected,
		"DisplayedText" => Text,
		"Required" => IsRequired,
		"Numerical" => IsNumerical,
		"MaxLength" => MaxLength,
		"CaretPosition" => CaretPosition,
		_ => throw call.Unsupported(),
	};

	internal virtual void Set(MockElementCall call, object? value)
	{
		switch (call.Member)
		{
			case "Text":
				ThrowIfReadOnly(call);
				string text = MockComObject.Text(value);
				call.Session.Record(Type == SapGuiComponentType.PasswordField ? SapGuiMockAction.Secret(call.FullId, text) : SapGuiMockAction.Input(call.FullId, text));
				Text = text;
				break;
			case "Selected":
				ThrowIfReadOnly(call);
				IsSelected = MockComObject.Flag(value);
				call.Input(IsSelected ? "X" : string.Empty);
				break;
			case "CaretPosition":
				CaretPosition = MockComObject.Number(value);
				break;
			default:
				throw call.Unsupported();
		}
	}

	internal virtual object? Call(MockElementCall call)
	{
		switch (call.Member)
		{
			case "Press" when Type == SapGuiComponentType.Button:
				ThrowIfReadOnly(call);
				// SAP closes a popup when one of its buttons is pressed.
				call.RoundTrip(SapGuiMockAction.Press(call.FullId), call.Session.ClosePopup(call.Screen));
				return null;
			case "Select" when Type is SapGuiComponentType.RadioButton or SapGuiComponentType.Tab or SapGuiComponentType.Menu:
				ThrowIfReadOnly(call);
				SelectAmongSiblings(call.Screen);
				call.RoundTrip(SapGuiMockAction.Select(call.FullId), hasDefault: Type != SapGuiComponentType.Menu);
				return null;
			default:
				throw call.Unsupported();
		}
	}

	private protected void ThrowIfReadOnly(MockElementCall call)
	{
		if (!IsChangeable)
		{
			throw new SapGuiException($"The component '{call.FullId}' is not changeable.") { MemberName = call.Member };
		}
	}

	private void SelectAmongSiblings(SapGuiMockScreen screen)
	{
		if (Type == SapGuiComponentType.Menu)
		{
			return;
		}

		foreach (SapGuiMockElement sibling in screen.ChildrenOf(MockIds.Parent(Id)).Where(sibling => sibling.Type == Type))
		{
			sibling.IsSelected = false;
		}

		IsSelected = true;
	}
}
