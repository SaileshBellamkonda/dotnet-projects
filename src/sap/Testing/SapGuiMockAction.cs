// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// Something that the code under test did in SAP GUI, or a pattern that selects such actions in <see cref="SapGuiMock.Setup"/> and <see cref="SapGuiMock.Verify"/>.
/// </summary>
/// <remarks>
/// <para>
/// A component ID may be relative to its window (<c>usr/btnGO</c>) or name the window too (<c>wnd[0]/usr/btnGO</c>). A pattern without an argument matches every argument.
/// </para>
/// </remarks>
public sealed record SapGuiMockAction
{
	private SapGuiMockAction(SapGuiMockActionKind kind, string target, string? argument, bool isSecret = false)
	{
		Kind = kind;
		Target = target;
		Argument = argument;
		IsSecret = isSecret;
	}

	/// <summary>
	/// Gets the kind of the action.
	/// </summary>
	/// <value>The kind.</value>
	public SapGuiMockActionKind Kind { get; }

	/// <summary>
	/// Gets what the action was applied to.
	/// </summary>
	/// <value>A transaction code, a command, a key name, a user name or a component ID.</value>
	public string Target { get; }

	/// <summary>
	/// Gets the detail of the action.
	/// </summary>
	/// <value>The written value, function code, cell or node, or <see langword="null"/>.</value>
	public string? Argument { get; }

	private bool IsSecret { get; }

	/// <summary>Describes the start of a transaction.</summary>
	/// <param name="transactionCode">The transaction code, without the <c>/n</c> prefix.</param>
	/// <returns>The action.</returns>
	public static SapGuiMockAction Transaction(string transactionCode) => Create(SapGuiMockActionKind.Transaction, transactionCode, null);

	/// <summary>Describes a command field command.</summary>
	/// <param name="command">The command as it is sent, for example <c>/nex</c>.</param>
	/// <returns>The action.</returns>
	public static SapGuiMockAction Command(string command) => Create(SapGuiMockActionKind.Command, command, null);

	/// <summary>Describes a virtual key.</summary>
	/// <param name="key">The key.</param>
	/// <returns>The action.</returns>
	public static SapGuiMockAction Key(SapGuiVKey key) => Create(SapGuiMockActionKind.Key, key.ToString(), null);

	/// <summary>Describes a button press.</summary>
	/// <param name="id">The ID of the button, or of the grid, toolbar or tree that holds it.</param>
	/// <param name="argument">The function code, button ID, <c>row,column</c> or <c>node,item</c> for a button inside a control, or <see langword="null"/>.</param>
	/// <returns>The action.</returns>
	public static SapGuiMockAction Press(string id, string? argument = null) => Create(SapGuiMockActionKind.Press, id, argument);

	/// <summary>Describes a selection.</summary>
	/// <param name="id">The component ID.</param>
	/// <param name="argument">The node, item or function code inside the control, or <see langword="null"/>.</param>
	/// <returns>The action.</returns>
	public static SapGuiMockAction Select(string id, string? argument = null) => Create(SapGuiMockActionKind.Select, id, argument);

	/// <summary>Describes a click.</summary>
	/// <param name="id">The component ID.</param>
	/// <param name="argument">The <c>row,column</c> or <c>node,item</c>, or <see langword="null"/>.</param>
	/// <returns>The action.</returns>
	public static SapGuiMockAction Click(string id, string? argument = null) => Create(SapGuiMockActionKind.Click, id, argument);

	/// <summary>Describes a double click.</summary>
	/// <param name="id">The component ID.</param>
	/// <param name="argument">The <c>row,column</c>, node key or <c>node,item</c>, or <see langword="null"/>.</param>
	/// <returns>The action.</returns>
	public static SapGuiMockAction DoubleClick(string id, string? argument = null) => Create(SapGuiMockActionKind.DoubleClick, id, argument);

	/// <summary>Describes a value written into a control.</summary>
	/// <param name="id">The component ID.</param>
	/// <param name="value">The written value, or <see langword="null"/> for any value.</param>
	/// <returns>The action.</returns>
	public static SapGuiMockAction Input(string id, string? value = null) => Create(SapGuiMockActionKind.Input, id, value);

	/// <summary>Describes a successful logon.</summary>
	/// <param name="userName">The user name.</param>
	/// <returns>The action.</returns>
	public static SapGuiMockAction Logon(string userName) => Create(SapGuiMockActionKind.Logon, userName, null);

	/// <summary>Returns the action as text; a password is not included.</summary>
	/// <returns>The kind, the target and the argument.</returns>
	public override string ToString() => Argument is null ? $"{Kind} {Target}" : $"{Kind} {Target} [{(IsSecret ? "***" : Argument)}]";

	internal static SapGuiMockAction Secret(string id, string value) => new(SapGuiMockActionKind.Input, id, value, isSecret: true);

	internal bool Matches(SapGuiMockAction actual)
	{
		if (Kind != actual.Kind || (Argument is not null && !string.Equals(Argument, actual.Argument, StringComparison.Ordinal)))
		{
			return false;
		}

		if (string.Equals(Target, actual.Target, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}

		// A pattern that names no window matches the same control in every window.
		return !Target.StartsWith("wnd[", StringComparison.Ordinal)
			&& actual.Target.StartsWith("wnd[", StringComparison.Ordinal)
			&& string.Equals(Target, Internal.MockIds.Relative(actual.Target), StringComparison.OrdinalIgnoreCase);
	}

	private static SapGuiMockAction Create(SapGuiMockActionKind kind, string target, string? argument)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(target);
		return new SapGuiMockAction(kind, Internal.MockIds.WithoutSession(target), argument);
	}
}
