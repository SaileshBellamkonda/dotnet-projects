// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Tests of <see cref="SapGuiComponentFactory"/>: the mapping of a component type to its wrapper, the fallback for an unknown type, and the conversion of COM flags.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness owns the session and disposes it.")]
public sealed class SapGuiComponentFactoryTests
{
	/// <summary>
	/// Verifies that each component type maps to its wrapper and keeps the type it was created with.
	/// </summary>
	/// <param name="type">The component type.</param>
	/// <param name="expected">The wrapper type.</param>
	[Theory]
	[InlineData(SapGuiComponentType.FrameWindow, typeof(SapGuiWindow))]
	[InlineData(SapGuiComponentType.MainWindow, typeof(SapGuiWindow))]
	[InlineData(SapGuiComponentType.ModalWindow, typeof(SapGuiPopup))]
	[InlineData(SapGuiComponentType.MessageWindow, typeof(SapGuiPopup))]
	[InlineData(SapGuiComponentType.Label, typeof(SapGuiLabel))]
	[InlineData(SapGuiComponentType.TextField, typeof(SapGuiTextField))]
	[InlineData(SapGuiComponentType.CTextField, typeof(SapGuiTextField))]
	[InlineData(SapGuiComponentType.PasswordField, typeof(SapGuiTextField))]
	[InlineData(SapGuiComponentType.OkCodeField, typeof(SapGuiTextField))]
	[InlineData(SapGuiComponentType.ComboBox, typeof(SapGuiComboBox))]
	[InlineData(SapGuiComponentType.Button, typeof(SapGuiButton))]
	[InlineData(SapGuiComponentType.RadioButton, typeof(SapGuiRadioButton))]
	[InlineData(SapGuiComponentType.CheckBox, typeof(SapGuiCheckBox))]
	[InlineData(SapGuiComponentType.TableControl, typeof(SapGuiTableControl))]
	[InlineData(SapGuiComponentType.Tab, typeof(SapGuiTab))]
	[InlineData(SapGuiComponentType.Menu, typeof(SapGuiMenu))]
	[InlineData(SapGuiComponentType.UserArea, typeof(SapGuiComponent))]
	[InlineData(SapGuiComponentType.Statusbar, typeof(SapGuiComponent))]
	public void Create_MapsTheTypeToTheWrapper(SapGuiComponentType type, Type expected)
	{
		// Arrange
		using FakeSessionHarness harness = new();

		// Act
		SapGuiComponent component = SapGuiComponentFactory.Create(harness.Session, FakeComNode.Component("id", type));

		// Assert
		Assert.IsType(expected, component);
		Assert.Equal(type, component.ComponentType);
	}

	/// <summary>
	/// Verifies that a type number that the library does not define falls back to the plain component and reports <see cref="SapGuiComponentType.Unknown"/>.
	/// </summary>
	[Fact]
	public void Create_UndefinedTypeNumber_FallsBackToThePlainComponent()
	{
		// Arrange
		using FakeSessionHarness harness = new();

		// Act
		SapGuiComponent component = SapGuiComponentFactory.Create(harness.Session, FakeComNode.Component("id", (SapGuiComponentType)9999));

		// Assert
		Assert.IsType<SapGuiComponent>(component);
		Assert.Equal(SapGuiComponentType.Unknown, component.ComponentType);
	}

	/// <summary>
	/// Verifies that a shell is told apart by its sub type, case-insensitively, and that an unknown or unreadable sub type falls back to the plain component.
	/// </summary>
	/// <param name="subType">The sub type, or <see langword="null"/> when the member is not available.</param>
	/// <param name="expected">The wrapper type.</param>
	[Theory]
	[InlineData("GridView", typeof(SapGuiGridView))]
	[InlineData("gridview", typeof(SapGuiGridView))]
	[InlineData("Tree", typeof(SapGuiTree))]
	[InlineData("Toolbar", typeof(SapGuiToolbarControl))]
	[InlineData("Calendar", typeof(SapGuiComponent))]
	[InlineData("", typeof(SapGuiComponent))]
	[InlineData(null, typeof(SapGuiComponent))]
	public void Create_Shell_IsMappedBySubType(string? subType, Type expected)
	{
		// Arrange
		using FakeSessionHarness harness = new();

		// Act
		SapGuiComponent component = SapGuiComponentFactory.Create(harness.Session, FakeComNode.Component("shell", SapGuiComponentType.Shell, subType));

		// Assert
		Assert.IsType(expected, component);
	}

	/// <summary>
	/// Verifies which component types <c>ReadType</c> accepts.
	/// </summary>
	[Fact]
	public void ReadType_DefinedAndUndefinedNumbers()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();

		// Act & Assert
		Assert.Equal(SapGuiComponentType.Button, SapGuiComponentFactory.ReadType(dispatcher, FakeComNode.Component("a", SapGuiComponentType.Button)));
		Assert.Equal(SapGuiComponentType.Unknown, SapGuiComponentFactory.ReadType(dispatcher, FakeComNode.Component("b", (SapGuiComponentType)777)));
	}

	/// <summary>
	/// Verifies that the COM flag representations that SAP GUI returns are all read as booleans.
	/// </summary>
	/// <param name="raw">The value that the COM object returns.</param>
	/// <param name="expected">The expected flag.</param>
	[Theory]
	[InlineData(true, true)]
	[InlineData(false, false)]
	[InlineData((byte)1, true)]
	[InlineData((byte)0, false)]
	[InlineData((short)-1, true)]
	[InlineData((short)0, false)]
	[InlineData(1, true)]
	[InlineData(null, false)]
	public void Flags_AreConvertedFromEveryRepresentation(object? raw, bool expected)
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode node = FakeComNode.Component("id", SapGuiComponentType.CheckBox).WithValue("Changeable", raw).WithValue("Selected", raw);
		SapGuiComponent component = SapGuiComponentFactory.Create(harness.Session, node);

		// Act & Assert
		Assert.Equal(expected, component.IsChangeable);
		Assert.Equal(expected, ((SapGuiCheckBox)component).IsSelected);
	}

	/// <summary>
	/// Verifies that a text field lookup by label tries the three text-field types in order.
	/// </summary>
	[Fact]
	public void GetLabelLookupTypes_TextField_AreTheTextFieldTypes()
	{
		// Act
		IReadOnlyList<SapGuiComponentType> types = SapGuiComponentFactory.GetLabelLookupTypes(typeof(ISapGuiTextField));

		// Assert
		Assert.Equal([SapGuiComponentType.TextField, SapGuiComponentType.CTextField, SapGuiComponentType.PasswordField], types);
	}

	/// <summary>
	/// Verifies the label lookup types of the other interfaces.
	/// </summary>
	[Fact]
	public void GetLabelLookupTypes_OtherInterfaces()
	{
		// Act & Assert
		Assert.Equal([SapGuiComponentType.ComboBox], SapGuiComponentFactory.GetLabelLookupTypes(typeof(ISapGuiComboBox)));
		Assert.Equal([SapGuiComponentType.CheckBox], SapGuiComponentFactory.GetLabelLookupTypes(typeof(ISapGuiCheckBox)));
		Assert.Equal([SapGuiComponentType.RadioButton], SapGuiComponentFactory.GetLabelLookupTypes(typeof(ISapGuiRadioButton)));
		Assert.Equal(6, SapGuiComponentFactory.GetLabelLookupTypes(typeof(ISapGuiComponent)).Count);
		Assert.Empty(SapGuiComponentFactory.GetLabelLookupTypes(typeof(ISapGuiButton)));
	}
}
