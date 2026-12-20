// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Tests of the messages of a BAPI, over functions that are built in memory, without an SAP system.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(MetadataCollection.NAME)]
public sealed class BapiExtensionsTests
{
	/// <summary>
	/// Verifies that the rows of a <c>TABLES</c> parameter are read and that only an error throws.
	/// </summary>
	[Fact]
	public void ThrowIfBapiError_OnAnErrorInATable_ThrowsWithAllMessages()
	{
		// Arrange
		IRfcFunction function = CreateFunction(RfcDirection.TABLES, "NUMBER");
		IRfcTable table = function.GetTable("RETURN");
		AddRow(table, "W", "001", "careful");
		function.ThrowIfBapiError();
		AddRow(table, "E", "002", "broken");

		// Act
		BapiException exception = Assert.Throws<BapiException>(() => function.ThrowIfBapiError());

		// Assert
		Assert.Equal(["careful", "broken"], exception.Messages.Select(static message => message.Message));
		Assert.Equal("Z_BAPI failed with E ZZ 002: broken", exception.Message);
	}

	/// <summary>
	/// Verifies that a <c>RETURN</c> structure is read, with the code of <c>BAPIRETURN</c> as its number, and that an untouched one holds no message.
	/// </summary>
	[Fact]
	public void GetBapiMessages_OfAStructure_ReadsOneMessageOrNone()
	{
		// Arrange
		IRfcFunction function = CreateFunction(RfcDirection.EXPORT, "CODE");
		IReadOnlyList<BapiMessage> before = function.GetBapiMessages();
		IRfcStructure structure = function.GetStructure("RETURN");
		structure.SetValue("TYPE", "A");
		structure.SetValue("CODE", "007");

		// Act
		IReadOnlyList<BapiMessage> after = function.GetBapiMessages();

		// Assert
		Assert.Empty(before);
		BapiMessage message = Assert.Single(after);
		Assert.Equal("007", message.Number);
		Assert.True(message.IsError);
	}

	/// <summary>
	/// Verifies that a parameter the function does not have is reported rather than skipped.
	/// </summary>
	[Fact]
	public void GetBapiMessages_OnAMissingParameter_Throws()
	{
		IRfcFunction function = CreateFunction(RfcDirection.EXPORT, "NUMBER");

		ArgumentException exception = Assert.Throws<ArgumentException>(() => function.GetBapiMessages("ET_RETURN"));

		Assert.Equal("returnParameter", exception.ParamName);
	}

	/// <summary>Creates a BAPI whose <c>RETURN</c> is a structure or, for <see cref="RfcDirection.TABLES"/>, a table.</summary>
	/// <param name="direction">The direction of <c>RETURN</c>.</param>
	/// <param name="numberField">The name of the message number field.</param>
	/// <returns>The function.</returns>
	private static IRfcFunction CreateFunction(RfcDirection direction, string numberField)
	{
		RfcStructureMetadata row = new("BAPIRET");
		row.AddField(new RfcFieldMetadata("TYPE", RfcDataType.CHAR, 1, 0, 2, 0));
		row.AddField(new RfcFieldMetadata("ID", RfcDataType.CHAR, 20, 1, 40, 2));
		row.AddField(new RfcFieldMetadata(numberField, RfcDataType.NUM, 3, 21, 6, 42));
		row.AddField(new RfcFieldMetadata("MESSAGE", RfcDataType.CHAR, 220, 24, 440, 48));
		row.Lock();

		RfcTableMetadata table = new("BAPIRET_T", row);
		table.Lock();

		RfcFunctionMetadata function = new("Z_BAPI");
		function.AddParameter(direction == RfcDirection.TABLES
			? new RfcParameterMetadata("RETURN", table, direction, true)
			: new RfcParameterMetadata("RETURN", row, direction, true));
		return function.CreateFunction();
	}

	/// <summary>Appends a message row.</summary>
	/// <param name="table">The table.</param>
	/// <param name="type">The message type.</param>
	/// <param name="number">The message number.</param>
	/// <param name="text">The message text.</param>
	private static void AddRow(IRfcTable table, string type, string number, string text)
	{
		table.Append();
		table.SetValue("TYPE", type);
		table.SetValue("ID", "ZZ");
		table.SetValue("NUMBER", number);
		table.SetValue("MESSAGE", text);
	}
}
