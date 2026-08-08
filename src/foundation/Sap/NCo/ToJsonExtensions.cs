// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Provides extension methods that convert SAP NCo RFC metadata objects to <see cref="JsonObject"/> representations.
/// </summary>
/// <remarks>
/// <para>
/// These extensions are useful for inspecting, logging, or serializing SAP function module and
/// parameter metadata at runtime without taking a dependency on a specific serialization format.
/// </para>
/// <para>
/// Metadata can refer back to itself, as ABAP class metadata does. A structure, table or ABAP object type that is already being converted, or one nested too deeply, is written
/// as <c>{ "Name": &lt;name&gt;, "Recursive": true }</c> instead of being converted again.
/// </para>
/// </remarks>
public static class ToJsonExtensions
{
	/// <summary>
	/// The number of structure, table and ABAP object types that can be nested in one another. Three JSON levels per type keeps the result below the default depth of 64 that
	/// <see cref="System.Text.Json"/> reads.
	/// </summary>
	private const int MAXIMUM_TYPE_DEPTH = 16;

	/// <summary>
	/// Iterates all elements in <paramref name="containerMetadata"/> up to <paramref name="elementCount"/> and converts
	/// each to a <see cref="JsonObject"/>, returning the result as a <see cref="JsonArray"/>.
	/// </summary>
	/// <typeparam name="T">A concrete <see cref="RfcElementMetadata"/> subtype (e.g. <see cref="RfcParameterMetadata"/>, <see cref="RfcFieldMetadata"/>).</typeparam>
	/// <param name="containerMetadata">The RFC container whose elements are to be serialized.</param>
	/// <param name="elementCount">The number of elements to read from <paramref name="containerMetadata"/>.</param>
	/// <param name="path">The names of the types that are being converted.</param>
	/// <param name="depth">The number of types that are being converted.</param>
	/// <returns>A <see cref="JsonArray"/> containing one <see cref="JsonObject"/> per element.</returns>
	private static JsonArray ElementsToJson<T>(RfcContainerMetadata<T> containerMetadata, int elementCount, HashSet<string> path, int depth)
			where T : RfcElementMetadata
	{
		JsonArray jParameters = [];
		for (int i = 0; i < elementCount; i++)
		{
			RfcElementMetadata elementMetadata = containerMetadata[i];
			JsonObject jElementMetadata = ToJson(elementMetadata, path, depth);
			jParameters.Add(jElementMetadata);
		}

		return jParameters;
	}

	/// <summary>
	/// Converts an <see cref="RfcElementMetadata"/> instance to a <see cref="JsonObject"/> containing
	/// all relevant metadata fields.
	/// </summary>
	/// <param name="elementMetadata">The RFC element metadata to convert. Must not be <see langword="null"/>.</param>
	/// <returns>
	/// A <see cref="JsonObject"/> with the element's name, data type, lengths, documentation, and
	/// (when applicable) direction, optional flag, default value, offset, or nested complex-type metadata.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="elementMetadata"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The output shape varies with the runtime type of <paramref name="elementMetadata"/>:
	/// <list type="bullet">
	///   <item><see cref="RfcParameterMetadata"/> — adds <c>Direction</c>, <c>Optional</c>, <c>DefaultValue</c>.</item>
	///   <item><see cref="RfcAttributeMetadata"/> — adds <c>ReadOnly</c>, <c>DefaultValue</c>.</item>
	///   <item><see cref="RfcFieldMetadata"/> — adds <c>NucOffset</c>, <c>UcOffset</c>.</item>
	/// </list>
	/// For complex data types (<c>STRUCTURE</c>, <c>TABLE</c>, <c>CLASS</c>), a nested <c>DataTypeMetadata</c>
	/// object is included with the structure, table, or ABAP object metadata.
	/// </para>
	/// </remarks>
	public static JsonObject ToJson(this RfcElementMetadata elementMetadata)
	{
		ArgumentNullException.ThrowIfNull(elementMetadata);

		return ToJson(elementMetadata, new HashSet<string>(StringComparer.Ordinal), 0);
	}

	/// <summary>
	/// Converts element metadata that is reached through the types in <paramref name="path"/>.
	/// </summary>
	/// <param name="elementMetadata">The RFC element metadata to convert.</param>
	/// <param name="path">The names of the types that are being converted.</param>
	/// <param name="depth">The number of types that are being converted.</param>
	/// <returns>The JSON representation of the element.</returns>
	internal static JsonObject ToJson(RfcElementMetadata elementMetadata, HashSet<string> path, int depth)
	{
		JsonObject jElementMetadata = new()
		{
			["Name"] = elementMetadata.Name,
			["DataType"] = elementMetadata.DataType.ToString(),
			["Decimals"] = elementMetadata.Decimals,
			["NucLength"] = elementMetadata.NucLength,
			["UcLength"] = elementMetadata.UcLength,
			["Documentation"] = elementMetadata.Documentation ?? "<null>"
		};

		bool isParameterOrAttributeOrField = false;
		RfcDataType dataType = elementMetadata.DataType;

		if (elementMetadata is RfcParameterMetadata parameterMetadata)
		{
			isParameterOrAttributeOrField = true;

			jElementMetadata["Direction"] = parameterMetadata.Direction.ToString();
			jElementMetadata["Optional"] = parameterMetadata.Optional;
			jElementMetadata["DefaultValue"] = parameterMetadata.DefaultValue ?? "<null>";

			if (parameterMetadata.Direction == RfcDirection.TABLES)
			{
				dataType = RfcDataType.TABLE;
			}
		}

		if (elementMetadata is RfcAttributeMetadata attributeMetadata)
		{
			isParameterOrAttributeOrField = true;
			jElementMetadata["ReadOnly"] = attributeMetadata.ReadOnly;
			jElementMetadata["DefaultValue"] = attributeMetadata.DefaultValue ?? "<null>";
		}

		if (elementMetadata is RfcFieldMetadata fieldMetadata)
		{
			isParameterOrAttributeOrField = true;
			jElementMetadata["NucOffset"] = fieldMetadata.NucOffset;
			jElementMetadata["UcOffset"] = fieldMetadata.UcOffset;
		}

		JsonObject complexDataJson = isParameterOrAttributeOrField ? [] : jElementMetadata;
		bool isComplexDataType = dataType is RfcDataType.STRUCTURE or RfcDataType.TABLE or RfcDataType.CLASS;
		if (dataType == RfcDataType.STRUCTURE)
		{
			RfcStructureMetadata structureMetadata = elementMetadata.ValueMetadataAsStructureMetadata;
			foreach (KeyValuePair<string, JsonNode?> property in ToJson(structureMetadata, path, depth))
			{
				complexDataJson[property.Key] = property.Value?.DeepClone();
			}
		}

		if (dataType == RfcDataType.TABLE)
		{
			RfcTableMetadata tableMetadata = elementMetadata.ValueMetadataAsTableMetadata;
			foreach (KeyValuePair<string, JsonNode?> property in ToJson(tableMetadata, path, depth))
			{
				complexDataJson[property.Key] = property.Value?.DeepClone();
			}
		}

		if (dataType == RfcDataType.CLASS)
		{
			RfcAbapObjectMetadata abapObjectMetadata = elementMetadata.ValueMetadataAsAbapObjectMetadata;
			foreach (KeyValuePair<string, JsonNode?> property in ToJson(abapObjectMetadata, path, depth))
			{
				complexDataJson[property.Key] = property.Value?.DeepClone();
			}
		}

		if (isParameterOrAttributeOrField && isComplexDataType)
		{
			jElementMetadata["DataTypeMetadata"] = complexDataJson;
		}

		return jElementMetadata;
	}

	/// <summary>
	/// Converts an <see cref="RfcFunctionMetadata"/> instance to a <see cref="JsonObject"/> containing
	/// the function module's metadata and all its parameters.
	/// </summary>
	/// <param name="functionMetadata">The RFC function metadata to convert. Must not be <see langword="null"/>.</param>
	/// <returns>
	/// A <see cref="JsonObject"/> with the function's name, parameter count, container type,
	/// BasXml flag, exception count, locked state, and a <c>Parameters</c> array of converted <see cref="RfcParameterMetadata"/> entries.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="functionMetadata"/> is <see langword="null"/>.</exception>
	public static JsonObject ToJson(this RfcFunctionMetadata functionMetadata)
	{
		ArgumentNullException.ThrowIfNull(functionMetadata);

		JsonObject jFunctionMetadata = new()
		{
			["Name"] = functionMetadata.Name,
			["ParameterCount"] = functionMetadata.ParameterCount,
			["ContainerType"] = functionMetadata.ContainerType.ToString(),
			["BasXmlEnabled"] = functionMetadata.BasXmlEnabled,
			["ExceptionCount"] = functionMetadata.ExceptionCount,
			["Locked"] = functionMetadata.Locked
		};

		jFunctionMetadata["Parameters"] = ElementsToJson(functionMetadata, functionMetadata.ParameterCount, new HashSet<string>(StringComparer.Ordinal), 0);

		return jFunctionMetadata;
	}

	/// <summary>
	/// Converts an <see cref="RfcTableMetadata"/> instance to a <see cref="JsonObject"/> containing
	/// the table's metadata and all its fields.
	/// </summary>
	/// <param name="tableMetadata">The RFC table metadata to convert. Must not be <see langword="null"/>.</param>
	/// <returns>
	/// A <see cref="JsonObject"/> with the table's name, container type, field count, locked state,
	/// and a <c>Fields</c> array of converted <see cref="RfcFieldMetadata"/> entries.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="tableMetadata"/> is <see langword="null"/>.</exception>
	public static JsonObject ToJson(this RfcTableMetadata tableMetadata)
	{
		ArgumentNullException.ThrowIfNull(tableMetadata);

		return ToJson(tableMetadata, new HashSet<string>(StringComparer.Ordinal), 0);
	}

	/// <summary>
	/// Converts table metadata that is reached through the types in <paramref name="path"/>.
	/// </summary>
	/// <param name="tableMetadata">The RFC table metadata to convert.</param>
	/// <param name="path">The names of the types that are being converted.</param>
	/// <param name="depth">The number of types that are being converted.</param>
	/// <returns>The JSON representation of the table, or the recursion marker.</returns>
	internal static JsonObject ToJson(RfcTableMetadata tableMetadata, HashSet<string> path, int depth)
	{
		string name = string.IsNullOrWhiteSpace(tableMetadata.Name) ? tableMetadata.LineType.Name : tableMetadata.Name;

		return ConvertType(name, path, depth, () =>
		{
			JsonObject jTableMetadata = new()
			{
				["Name"] = name,
				["ContainerType"] = tableMetadata.ContainerType.ToString(),
				["FieldCount"] = tableMetadata.LineType.FieldCount,
				["Locked"] = tableMetadata.Locked
			};

			jTableMetadata["Fields"] = ElementsToJson(tableMetadata, tableMetadata.LineType.FieldCount, path, depth + 1);
			return jTableMetadata;
		});
	}

	/// <summary>
	/// Converts an <see cref="RfcStructureMetadata"/> instance to a <see cref="JsonObject"/> containing
	/// the structure's metadata and all its fields.
	/// </summary>
	/// <param name="structureMetadata">The RFC structure metadata to convert. Must not be <see langword="null"/>.</param>
	/// <returns>
	/// A <see cref="JsonObject"/> with the structure's name, container type, field count, locked state,
	/// and a <c>Fields</c> array of converted <see cref="RfcFieldMetadata"/> entries.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="structureMetadata"/> is <see langword="null"/>.</exception>
	public static JsonObject ToJson(this RfcStructureMetadata structureMetadata)
	{
		ArgumentNullException.ThrowIfNull(structureMetadata);

		return ToJson(structureMetadata, new HashSet<string>(StringComparer.Ordinal), 0);
	}

	/// <summary>
	/// Converts structure metadata that is reached through the types in <paramref name="path"/>.
	/// </summary>
	/// <param name="structureMetadata">The RFC structure metadata to convert.</param>
	/// <param name="path">The names of the types that are being converted.</param>
	/// <param name="depth">The number of types that are being converted.</param>
	/// <returns>The JSON representation of the structure, or the recursion marker.</returns>
	internal static JsonObject ToJson(RfcStructureMetadata structureMetadata, HashSet<string> path, int depth) =>
		ConvertType(structureMetadata.Name, path, depth, () =>
		{
			JsonObject jStructureMetadata = new()
			{
				["Name"] = structureMetadata.Name,
				["ContainerType"] = structureMetadata.ContainerType.ToString(),
				["FieldCount"] = structureMetadata.FieldCount,
				["Locked"] = structureMetadata.Locked
			};

			jStructureMetadata["Fields"] = ElementsToJson(structureMetadata, structureMetadata.FieldCount, path, depth + 1);
			return jStructureMetadata;
		});

	/// <summary>
	/// Converts an <see cref="RfcAbapObjectMetadata"/> instance to a <see cref="JsonObject"/> containing
	/// the ABAP object's metadata and all its attributes.
	/// </summary>
	/// <param name="abapObjectMetadata">The RFC ABAP object metadata to convert. Must not be <see langword="null"/>.</param>
	/// <returns>
	/// A <see cref="JsonObject"/> with the ABAP object's name, container type, attribute count, locked state,
	/// implemented interface count, parent class count, and an <c>Attributes</c> array of converted <see cref="RfcFieldMetadata"/> entries.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="abapObjectMetadata"/> is <see langword="null"/>.</exception>
	public static JsonObject ToJson(this RfcAbapObjectMetadata abapObjectMetadata)
	{
		ArgumentNullException.ThrowIfNull(abapObjectMetadata);

		return ToJson(abapObjectMetadata, new HashSet<string>(StringComparer.Ordinal), 0);
	}

	/// <summary>
	/// Converts ABAP object metadata that is reached through the types in <paramref name="path"/>.
	/// </summary>
	/// <param name="abapObjectMetadata">The RFC ABAP object metadata to convert.</param>
	/// <param name="path">The names of the types that are being converted.</param>
	/// <param name="depth">The number of types that are being converted.</param>
	/// <returns>The JSON representation of the ABAP object, or the recursion marker.</returns>
	internal static JsonObject ToJson(RfcAbapObjectMetadata abapObjectMetadata, HashSet<string> path, int depth) =>
		ConvertType(abapObjectMetadata.Name, path, depth, () =>
		{
			JsonObject jAbapObjectMetadata = new()
			{
				["Name"] = abapObjectMetadata.Name,
				["ContainerType"] = abapObjectMetadata.ContainerType.ToString(),
				["AttributeCount"] = abapObjectMetadata.AttributeCount,
				["Locked"] = abapObjectMetadata.Locked,
				["ImplementedInterfaceCount"] = abapObjectMetadata.ImplementedInterfaceCount,
				["ParentClassCount"] = abapObjectMetadata.ParentClassCount
			};

			jAbapObjectMetadata["Attributes"] = ElementsToJson(abapObjectMetadata, abapObjectMetadata.AttributeCount, path, depth + 1);
			return jAbapObjectMetadata;
		});

	/// <summary>
	/// Converts a type unless it is already being converted further up, or the nesting limit is reached.
	/// </summary>
	/// <param name="name">The type name; a type without a name is only bounded by the depth.</param>
	/// <param name="path">The names of the types that are being converted; the name is on it while <paramref name="convert"/> runs, so that siblings of one type are all converted.</param>
	/// <param name="depth">The number of types that are being converted.</param>
	/// <param name="convert">The conversion of the type.</param>
	/// <returns>The result of <paramref name="convert"/>, or the recursion marker.</returns>
	private static JsonObject ConvertType(string name, HashSet<string> path, int depth, Func<JsonObject> convert)
	{
		bool isNamed = !string.IsNullOrWhiteSpace(name);
		if (depth >= MAXIMUM_TYPE_DEPTH || (isNamed && !path.Add(name)))
		{
			return new JsonObject
			{
				["Name"] = name,
				["Recursive"] = true
			};
		}

		try
		{
			return convert();
		}
		finally
		{
			if (isNamed)
			{
				path.Remove(name);
			}
		}
	}
}
