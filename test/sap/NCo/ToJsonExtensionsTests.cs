// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Tests of <see cref="ToJsonExtensions"/> over metadata that is built in memory, without an SAP system.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(MetadataCollection.NAME)]
public sealed class ToJsonExtensionsTests
{
	/// <summary>
	/// Verifies that a function has its parameters, with the fields of a structure and of a <c>TABLES</c> parameter.
	/// </summary>
	[Fact]
	public void ToJson_OfAFunction_HasItsParametersAndTheirFields()
	{
		// Arrange
		RfcStructureMetadata line = new("ZLINE");
		line.AddField(new RfcFieldMetadata("TEXT", RfcDataType.CHAR, 72, 0, 144, 0));
		line.Lock();

		RfcTableMetadata table = new("ZLINES", line);
		table.Lock();

		RfcFunctionMetadata function = new("Z_DEMO");
		function.AddParameter(new RfcParameterMetadata("QUERY_TABLE", RfcDataType.CHAR, 30, RfcDirection.IMPORT, false));
		function.AddParameter(new RfcParameterMetadata("HEADER", line, RfcDirection.EXPORT, true));
		function.AddParameter(new RfcParameterMetadata("OPTIONS", table, RfcDirection.TABLES, true));

		// Act
		JsonObject json = function.ToJson();

		// Assert
		Assert.Equal("Z_DEMO", json["Name"]!.GetValue<string>());
		JsonArray parameters = json["Parameters"]!.AsArray();
		Assert.Equal(["QUERY_TABLE", "HEADER", "OPTIONS"], parameters.Select(static p => p!["Name"]!.GetValue<string>()));
		Assert.Null(parameters[0]!["DataTypeMetadata"]);
		Assert.Equal("TEXT", parameters[1]!["DataTypeMetadata"]!["Fields"]![0]!["Name"]!.GetValue<string>());
		Assert.Equal("TEXT", parameters[2]!["DataTypeMetadata"]!["Fields"]![0]!["Name"]!.GetValue<string>());
	}
}
