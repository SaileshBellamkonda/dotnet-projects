// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.NCo.Exceptions;
using GoldBull.Sap.NCo.Models;

namespace GoldBull.Sap.NCo;

public static partial class RfcDestinationExtensions
{
	/// <summary>
	/// Invokes <c>RFC_READ_TABLE</c> with <c>NO_DATA = 'X'</c> to retrieve field metadata (names, offsets, lengths, types)
	/// for the specified <paramref name="tableName"/>.
	/// </summary>
	/// <param name="rfcDestination">The RFC destination to invoke the function against.</param>
	/// <param name="tableName">The name of the SAP transparent table.</param>
	/// <param name="fields">Specific field names to retrieve metadata for; pass <see langword="null"/> to retrieve all fields.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe before each attempt.</param>
	/// <returns>A list of <see cref="SapDbFieldInfo"/> describing each returned field's name, offset, length, type, and label.</returns>
	private static List<SapDbFieldInfo> UsingRfcReadTabeGetFields(
		RfcDestination rfcDestination,
		string tableName,
		List<string>? fields,
		CancellationToken cancellationToken)
	{
		List<SapDbFieldInfo> tableFields = [];

		RfcRepository rfcRepository = rfcDestination.Repository;

		#region RFC Function Creation
		// Create function to get field metadata
		IRfcFunction rfcReadTableFunction = rfcRepository.CreateFunction(RFC_READ_TABLE_FUNCTION_NAME);
		#endregion

		#region RFC Function Table Parameters
		// Get the FIELDS table parameter to specify which fields we want metadata for
		IRfcTable rfcReadTableFieldsParmTbl = rfcReadTableFunction.GetTable(RFC_READ_TABLE_PARAM_FIELDS);
		#endregion

		#region RFC Function Import Parameters
		// Set the name of the table we want to read
		rfcReadTableFunction.SetValue(RFC_READ_TABLE_PARAM_QUERY_TABLE, tableName);
		// Setting NO_DATA to 'X' tells SAP to return only the field metadata without any data rows
		rfcReadTableFunction.SetValue(RFC_READ_TABLE_PARAM_NO_DATA, "X");
		#endregion

		#region RFC Function Table Parameters Population
		// If specific fields are provided, populate the FIELDS table parameter with those field names
		if (fields?.Count > 0)
		{
			foreach (string field in fields)
			{
				rfcReadTableFieldsParmTbl.Append();
				rfcReadTableFieldsParmTbl.SetValue("FIELDNAME", field);
			}
		}
		#endregion

		// Invoke the RFC function to get the field metadata
		rfcReadTableFunction.InvokeWithRetry(rfcDestination, cancellationToken: cancellationToken);

		// Iterate through the returned field metadata and populate our list of SapDbFieldInfo
		foreach (IRfcStructure fieldInfo in rfcReadTableFieldsParmTbl)
		{
			tableFields.Add(new SapDbFieldInfo
			{
				Name = fieldInfo.GetString("FIELDNAME"),
				OffSet = fieldInfo.GetInt("OFFSET"),
				Length = fieldInfo.GetInt("LENGTH"),
				ShortType = fieldInfo.GetString("TYPE"),
				Text = fieldInfo.GetString("FIELDTEXT")
			});
		}

		return tableFields;
	}

	/// <summary>
	/// Reads all rows from a SAP transparent table via RFC_READ_TABLE and maps each row to an instance of <typeparamref name="T"/>.
	/// </summary>
	/// <typeparam name="T">
	/// The CLR type to map each SAP row into. Must have a public parameterless constructor.
	/// Properties are mapped using <see cref="RefNameAttribute"/>, <see cref="RefNameListAttribute"/>,
	/// <see cref="MultiRefNameAttribute"/>, or <see cref="MultiRefNameListAttribute"/> (attribute-first),
	/// with property name as the convention fallback. Type conversion uses <see cref="TypeConverter"/>, after the SAP formats described in the remarks.
	/// </typeparam>
	/// <param name="destination">The RFC destination to invoke the function against.</param>
	/// <param name="tableName">The name of the SAP transparent table (e.g., "MARA").</param>
	/// <param name="fields">The SAP field names to retrieve. If null, all fields are retrieved.</param>
	/// <param name="offset">Zero-based row offset to start reading from. Default is 0.</param>
	/// <param name="maxRows">Maximum total rows to return. -1 means unlimited. Default is -1.</param>
	/// <param name="batchSize">Number of rows to fetch per RFC call. Default is 1000.</param>
	/// <param name="query">
	/// Optional <c>WHERE</c> clause for <c>RFC_READ_TABLE</c>, of any length. It is split between words into the 72-character rows that SAP takes. Default is null.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A lazy <see cref="IEnumerable{T}"/> that yields mapped instances as batches are retrieved.</returns>
	/// <exception cref="NotSupportedException">
	/// Thrown when the expected row string length exceeds 512 characters but the target SAP system does not support
	/// the <c>USE_ET_DATA_4_RETURN</c> and <c>ET_DATA</c> parameters on <c>RFC_READ_TABLE</c>.
	/// </exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is null.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="tableName"/> is null or whitespace, or when <paramref name="query"/> cannot be split into rows: a word of more than 72 characters outside a quoted value, or a <c>"</c> on a later row of one.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown when <paramref name="offset"/> is negative, <paramref name="batchSize"/> is not positive or <paramref name="maxRows"/> is less than -1.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown during enumeration when no field is returned for the table, or when a non-empty value cannot be converted to the type of its property.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The arguments are checked when the method is called. The SAP system is called when the result is enumerated. A call that fails for a communication or resource reason is retried, as
	/// <see cref="RfcFunctionExtensions.InvokeWithRetry"/> does, since reading a table is safe to repeat. <see cref="RfcQuery.Where"/> builds a <paramref name="query"/> from values.
	/// </para>
	/// <para>
	/// Automatically selects the efficient <c>ET_DATA</c> retrieval path (using <see cref="SEPARATOR_UNIT"/>
	/// as delimiter) when the expected row string length exceeds 512 characters; falls back to <c>DATA</c> (fixed-width substring) otherwise.
	/// </para>
	/// <para>These SAP formats are read for a property of the type, or of its nullable form:</para>
	/// <list type="bullet">
	///   <item>
	///   <see cref="DateTime"/> and <see cref="DateOnly"/>: an eight-digit <c>yyyyMMdd</c> date; a <see cref="DateTime"/> is midnight of unspecified kind. The initial date
	///   <c>00000000</c> and a blank field mean no date: a nullable property becomes <see langword="null"/>, any other keeps the value a new instance has.
	///   </item>
	///   <item>
	///   <see cref="TimeSpan"/> and <see cref="TimeOnly"/>: a six-digit <c>HHmmss</c> time of day, as in <c>143015</c> for 14:30:15. <c>000000</c> is midnight, a value and not a missing one.
	///   A blank field means no time: a nullable property becomes <see langword="null"/>, any other keeps the value a new instance has. Any other text, such as <c>240000</c>,
	///   <c>126000</c>, <c>12345</c> or <c>12:30:15</c>, is an error, and is never read as a number of days.
	///   </item>
	///   <item><see cref="bool"/>: <c>X</c> is <see langword="true"/> and a blank field is <see langword="false"/>, also for a nullable property.</item>
	///   <item>Numbers: a minus sign after the digits, as in <c>12.50-</c>.</item>
	/// </list>
	/// <para>A date or time that does not exist, any other flag value and any other text that the converter of the type cannot read are errors.</para>
	/// <para>Property mapping attribute priority:</para>
	/// <list type="number">
	///   <item><see cref="MultiRefNameListAttribute"/> (AllowMultiple=true, multiple names per instance)</item>
	///   <item><see cref="MultiRefNameAttribute"/> (AllowMultiple=true, one name per instance)</item>
	///   <item><see cref="RefNameListAttribute"/> (single instance, multiple names)</item>
	///   <item><see cref="RefNameAttribute"/> (single instance, one name)</item>
	///   <item>Convention — property name matches SAP field name (case-insensitive)</item>
	/// </list>
	/// <para>Property setter cache is keyed by the <see cref="Type"/> and is built once per type per process lifetime.</para>
	/// </remarks>
	public static IEnumerable<T> GetTable<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] T>(
		this RfcDestination destination,
		string tableName,
		IEnumerable<string>? fields = null,
		int offset = 0,
		int maxRows = -1,
		int batchSize = 1000,
		string? query = null,
		CancellationToken cancellationToken = default)
		where T : new()
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
		ArgumentNullException.ThrowIfNull(destination);

		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(batchSize, 0);
		ArgumentOutOfRangeException.ThrowIfLessThan(maxRows, -1);
		IReadOnlyList<string> options = string.IsNullOrWhiteSpace(query) ? [] : SplitIntoOptionRows(query);

		return ReadTable<T>(destination, tableName, fields, offset, maxRows, batchSize, options, cancellationToken);
	}

	/// <summary>
	/// The iterator of <see cref="GetTable{T}"/>, whose arguments are already checked.
	/// </summary>
	private static IEnumerable<T> ReadTable<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] T>(
		RfcDestination destination,
		string tableName,
		IEnumerable<string>? fields,
		int offset,
		int maxRows,
		int batchSize,
		IReadOnlyList<string> options,
		CancellationToken cancellationToken)
		where T : new()
	{
		RfcRepository repository = destination.Repository;

		// Check if RFC_READ_TABLE has the USE_ET_DATA_4_RETURN parameter to determine if we can use the more efficient data
		// retrieval method that returns data in the ET_DATA table parameter instead of DATA
		bool canUseEtData4Return = CheckIfRfcFunctionHasParameters(destination, RFC_READ_TABLE_FUNCTION_NAME, [RFC_READ_TABLE_PARAM_ET_DATA, RFC_READ_TABLE_PARAM_USE_ET_DATA_4_RETURN]);

		// Check if RFC_READ_TABLE has the GET_SORTED parameter to determine if we can get sorted data which is required for consistent field offsets
		bool canGetSorted = CheckIfRfcFunctionHasParameters(destination, RFC_READ_TABLE_FUNCTION_NAME, [RFC_READ_TABLE_PARAM_GET_SORTED]);

		// Initial call to get field metadata and calculate expected row string length
		List<string>? requestedFields = fields?.ToList();
		List<SapDbFieldInfo> tableFields = UsingRfcReadTabeGetFields(destination, tableName, requestedFields, cancellationToken);
		if (tableFields.Count == 0)
		{
			string requested = requestedFields?.Count > 0 ? string.Join(", ", requestedFields) : "all";
			throw new InvalidOperationException(
				$"{RFC_READ_TABLE_FUNCTION_NAME} returned no field for table '{tableName}' (requested fields: {requested}). Check that the table and the fields exist.");
		}

		SapDbFieldInfo lastField = tableFields.OrderBy(a => a.OffSet).Last();
		int expectedRowStringLength = lastField.OffSet + lastField.Length;
		bool useEtData4Return = expectedRowStringLength > 512;

		// If the expected row string length exceeds 512 characters, we must use the ET_DATA parameter for data retrieval.
		// If the RFC function does not support this, we cannot proceed.
		if (useEtData4Return && !canUseEtData4Return)
		{
			throw new NotSupportedException($"The RFC function {RFC_READ_TABLE_FUNCTION_NAME} does not support the required parameters for efficient data retrieval. Expected row string length is {expectedRowStringLength} which exceeds the 512 character limit for the DATA parameter. Please ensure that the SAP system is updated to a version that supports the {RFC_READ_TABLE_PARAM_ET_DATA} and {RFC_READ_TABLE_PARAM_USE_ET_DATA_4_RETURN} parameters.");
		}

		useEtData4Return |= canUseEtData4Return;

		// Step 2: Get data in batches
		{
			int rowIndex = offset;
			while ((rowIndex - offset) < maxRows || maxRows == -1)
			{
				cancellationToken.ThrowIfCancellationRequested();

				int effectiveBatchSize = (maxRows == -1) ? batchSize : Math.Min(batchSize, maxRows - (rowIndex - offset));

				IRfcFunction rfcFunction = repository.CreateFunction(RFC_READ_TABLE_FUNCTION_NAME);

				IRfcTable rfcDataTable = rfcFunction.GetTable(useEtData4Return ? RFC_READ_TABLE_PARAM_ET_DATA : RFC_READ_TABLE_PARAM_DATA);
				IRfcTable rfcFieldsTable = rfcFunction.GetTable(RFC_READ_TABLE_PARAM_FIELDS);
				IRfcTable rfcOptionsTable = rfcFunction.GetTable(RFC_READ_TABLE_PARAM_OPTIONS);

				rfcFunction.SetValue(RFC_READ_TABLE_PARAM_QUERY_TABLE, tableName);
				rfcFunction.SetValue(RFC_READ_TABLE_PARAM_ROW_COUNT, effectiveBatchSize);
				rfcFunction.SetValue(RFC_READ_TABLE_PARAM_ROW_SKIPS, rowIndex);
				if (canGetSorted)
				{
					rfcFunction.SetValue(RFC_READ_TABLE_PARAM_GET_SORTED, "X");
				}

				if (useEtData4Return)
				{
					rfcFunction.SetValue(RFC_READ_TABLE_PARAM_USE_ET_DATA_4_RETURN, "X");
					rfcFunction.SetValue(RFC_READ_TABLE_PARAM_DELIMITER, SEPARATOR_UNIT);
				}
				// For consistency, prevent field order from changing
				foreach (string field in tableFields.Select(a => a.Name))
				{
					rfcFieldsTable.Append();
					rfcFieldsTable.SetValue("FIELDNAME", field);
				}
				foreach (string row in options)
				{
					rfcOptionsTable.Append();
					rfcOptionsTable.SetValue("TEXT", row);
				}

				cancellationToken.ThrowIfCancellationRequested();
				rfcFunction.InvokeWithRetry(destination, cancellationToken: cancellationToken);

				int rowsFetched = rfcDataTable.RowCount;
				if (rowsFetched == 0)
				{
					break;
				}

				foreach (IRfcStructure rfcTableRow in rfcDataTable)
				{
					cancellationToken.ThrowIfCancellationRequested();

					Dictionary<string, string> rowData = [];

					if (useEtData4Return)
					{
						string rowString = rfcTableRow.GetString("LINE") ?? string.Empty;
						string[] fieldValues = rowString.Split(SEPARATOR_UNIT);

						if (fieldValues.Length != tableFields.Count)
						{
							throw new SapTableRowFieldCountMismatchException(rowString, tableFields.Count, fieldValues.Length);
						}

						for (int i = 0; i < tableFields.Count; i++)
						{
							SapDbFieldInfo field = tableFields[i];
							rowData[field.Name] = (i < fieldValues.Length) ? fieldValues[i] : string.Empty;
						}
					}
					else
					{
						string rowString = rfcTableRow.GetString("WA").PadRight(expectedRowStringLength);
						foreach (SapDbFieldInfo field in tableFields)
						{
							rowData[field.Name] = rowString.Substring(field.OffSet, field.Length).TrimEnd();
						}
					}

					// Map rowData to T using cached property setters
					T instance = new();
					Dictionary<string, Action<object?, object?>> setterCache =
						_propertiesReflectionCache.GetOrAdd(typeof(T), static _ => BuildPropertySetterCache<T>());
					foreach (KeyValuePair<string, string> kv in rowData)
					{
						if (setterCache.TryGetValue(kv.Key, out Action<object?, object?>? setter))
						{
							setter(instance, kv.Value);
						}
					}
					yield return instance;
				}

				rowIndex += rowsFetched;

				if (rowsFetched < effectiveBatchSize)
				{
					break;
				}
			}
		}
	}
}
