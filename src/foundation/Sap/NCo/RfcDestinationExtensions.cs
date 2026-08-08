// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.NCo.Exceptions;
using GoldBull.Sap.NCo.Models;

namespace GoldBull.Sap.NCo;

/// <summary>
/// Provides extension methods for <see cref="RfcDestination"/> to read SAP transparent table data and map it to CLR objects.
/// </summary>
/// <remarks>
/// <para>
/// The primary entry point is <see cref="GetTable{T}"/>, which reads rows from a SAP transparent table via the
/// <c>RFC_READ_TABLE</c> function module and yields each row as a mapped instance of <c>T</c>.
/// </para>
/// <para>
/// Property mapping is driven by <see cref="RefNameAttribute"/> and related
/// attributes (attribute-first), with a property-name convention fallback. Setter caches are keyed by the
/// <see cref="Type"/> and computed once per process.
/// </para>
/// </remarks>
public static class RfcDestinationExtensions
{
	/// <summary>The format of an ABAP date (type <c>DATS</c>) in a table row.</summary>
	private const string SAP_DATE_FORMAT = "yyyyMMdd";

	/// <summary>The ABAP initial value of a date, which stands for no date.</summary>
	private const string SAP_INITIAL_DATE = "00000000";

	/// <summary>The format of an ABAP time (type <c>TIMS</c>) in a table row: six digits, which are always a time of day.</summary>
	private const string SAP_TIME_FORMAT = "HHmmss";

	/// <summary>The ABAP true value of a flag; a blank field is the false value.</summary>
	private const string SAP_TRUE_FLAG = "X";

	/// <summary>The property types whose values SAP may write with the minus sign after the digits.</summary>
	private static readonly HashSet<Type> _numericTypes =
	[
		typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong),
		typeof(float), typeof(double), typeof(decimal),
	];

	/// <summary>Thread-safe per-type cache of property setter actions keyed by SAP/external field name (uppercase).</summary>
	private static readonly ConcurrentDictionary<Type, Dictionary<string, Action<object?, object?>>> _propertiesReflectionCache = new();

	/// <summary>Thread-safe cache of SAP system metadata (System ID and Client) keyed by RFC destination name (uppercase).</summary>
	private static readonly ConcurrentDictionary<string, SapSystemData> _sapSystemDataCache = new();

	/// <summary>
	/// Builds a thread-safe cache of property setter actions for a given CLR type, indexed by SAP field name (UPPERCASE).
	/// </summary>
	/// <typeparam name="T">The CLR type to build the cache for.</typeparam>
	/// <returns>
	/// A <see cref="Dictionary{TKey, TValue}"/> where keys are SAP field names (UPPERCASE) and values are setter actions
	/// that accept an instance of T and a raw string value.
	/// </returns>
	/// <remarks>
	/// <para>
	/// The cache is built once per type and is thread-safe. For each writable property on T, the method:
	/// <list type="number">
	///   <item>Collects all SAP field name aliases from RefName* attributes (attribute-first)</item>
	///   <item>Falls back to the property name if no attributes are found (UPPERCASE)</item>
	///   <item>Builds a TypeConverter-based setter that coerces string values to the target type</item>
	///   <item>Handles nullable types by setting to null on empty strings and on the initial SAP date, except a blank flag, which is <see langword="false"/></item>
	///   <item>Reads SAP dates, SAP times, <c>X</c> flags and numbers with a trailing minus sign</item>
	///   <item>Raises an <see cref="InvalidOperationException"/> for a non-empty value that cannot be converted</item>
	/// </list>
	/// </para>
	/// <para>
	/// Attribute priority:
	/// <list type="number">
	///   <item><see cref="MultiRefNameListAttribute"/> (AllowMultiple=true, multiple names per instance)</item>
	///   <item><see cref="MultiRefNameAttribute"/> (AllowMultiple=true, one name per instance)</item>
	///   <item><see cref="RefNameListAttribute"/> (single instance, multiple names)</item>
	///   <item><see cref="RefNameAttribute"/> (single instance, one name)</item>
	///   <item>Convention — property name (UPPERCASE)</item>
	/// </list>
	/// </para>
	/// </remarks>
	private static Dictionary<string, Action<object?, object?>> BuildPropertySetterCache<T>()
	{
		Dictionary<string, Action<object?, object?>> setters = [];

		foreach (PropertyInfo property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite))
		{
			// Collect all SAP field name aliases using attribute priority
			HashSet<string> fieldNames = [];

			// Priority 1: MultiRefNameListAttribute (AllowMultiple=true, multiple names per instance)
			foreach (MultiRefNameListAttribute? attr in property.GetCustomAttributes<MultiRefNameListAttribute>())
			{
				foreach (string name in attr.ReferenceNames)
				{
					fieldNames.Add(name.ToUpperInvariant());
				}
			}

			// Priority 2: MultiRefNameAttribute (AllowMultiple=true, one name per instance)
			foreach (MultiRefNameAttribute? attr in property.GetCustomAttributes<MultiRefNameAttribute>())
			{
				fieldNames.Add(attr.ReferenceName.ToUpperInvariant());
			}

			// Priority 3: RefNameListAttribute (single instance, multiple names)
			if (property.GetCustomAttribute<RefNameListAttribute>() is { } refNameList)
			{
				foreach (string name in refNameList.ReferenceNames)
				{
					fieldNames.Add(name.ToUpperInvariant());
				}
			}

			// Priority 4: RefNameAttribute (single instance, one name)
			if (property.GetCustomAttribute<RefNameAttribute>() is { } refName)
			{
				fieldNames.Add(refName.ReferenceName.ToUpperInvariant());
			}

			// Priority 5: Convention fallback — property name
			if (fieldNames.Count == 0)
			{
				fieldNames.Add(property.Name.ToUpperInvariant());
			}

			// Build the setter action for this property
			Type? underlyingType = Nullable.GetUnderlyingType(property.PropertyType);
			TypeConverter converter = TypeDescriptor.GetConverter(underlyingType ?? property.PropertyType);

			// Register one setter per field name alias, so that a failure can name the SAP field (last property wins on conflict)
			foreach (string fieldName in fieldNames)
			{
				setters[fieldName] = (instance, rawValue) => SetPropertyValue(instance, rawValue, property, underlyingType, converter, fieldName);
			}
		}

		return setters;
	}

	/// <summary>
	/// Converts the value of one SAP field and assigns it to a property.
	/// </summary>
	/// <param name="instance">The object that has the property.</param>
	/// <param name="rawValue">The value of the field; anything but a <see cref="string"/> is ignored.</param>
	/// <param name="property">The property to assign.</param>
	/// <param name="underlyingType">The type inside a <see cref="Nullable{T}"/> property, or <see langword="null"/>.</param>
	/// <param name="converter">The converter of the property type.</param>
	/// <param name="fieldName">The SAP field name, for the error message.</param>
	/// <exception cref="InvalidOperationException">A non-empty value cannot be converted to the property type or assigned.</exception>
	private static void SetPropertyValue(object? instance, object? rawValue, PropertyInfo property, Type? underlyingType, TypeConverter converter, string fieldName)
	{
		if (rawValue is not string text)
		{
			return;
		}

		string value = text.Trim();
		Type valueType = underlyingType ?? property.PropertyType;
		bool isDate = valueType == typeof(DateTime) || valueType == typeof(DateOnly);
		bool isTime = valueType == typeof(TimeSpan) || valueType == typeof(TimeOnly);

		// A blank flag is not a missing value: it is the ABAP false. A blank or initial date is a missing one. The time 000000 is midnight, a value.
		bool isMissing = (value.Length == 0 && valueType != typeof(bool)) || (isDate && value == SAP_INITIAL_DATE);
		if (underlyingType is not null && isMissing)
		{
			property.SetValue(instance, null);
			return;
		}

		bool convertsFromString = converter.CanConvertFrom(typeof(string));

		// A missing value leaves a property that cannot hold an empty value at its default.
		if (isMissing && valueType != typeof(string) && valueType != typeof(object) && (isDate || isTime || !(convertsFromString && converter.IsValid(value))))
		{
			return;
		}

		try
		{
			if (valueType == typeof(bool) && (value.Length == 0 || value == SAP_TRUE_FLAG))
			{
				property.SetValue(instance, value.Length > 0);
			}
			else if (isDate && value.Length == SAP_DATE_FORMAT.Length && value.All(char.IsAsciiDigit))
			{
				DateOnly date = DateOnly.ParseExact(value, SAP_DATE_FORMAT, CultureInfo.InvariantCulture);
				property.SetValue(instance, valueType == typeof(DateOnly) ? date : date.ToDateTime(TimeOnly.MinValue));
			}
			else if (isTime)
			{
				// The converters read a bare integer as days and the clock text as a time: neither is an ABAP time, so no other text reaches them.
				if (value.Length != SAP_TIME_FORMAT.Length || !value.All(char.IsAsciiDigit))
				{
					throw new FormatException("The value is not six digits.");
				}

				TimeOnly time = TimeOnly.ParseExact(value, SAP_TIME_FORMAT, CultureInfo.InvariantCulture);
				property.SetValue(instance, valueType == typeof(TimeOnly) ? time : time.ToTimeSpan());
			}
			else
			{
				if (value.EndsWith('-') && _numericTypes.Contains(valueType))
				{
					value = "-" + value[..^1].TrimEnd();
				}

				property.SetValue(instance, convertsFromString
					? converter.ConvertFromInvariantString(value)
					: Convert.ChangeType(value, valueType, CultureInfo.InvariantCulture));
			}
		}
		catch (Exception ex)
		{
			// No inner exception: the messages of the converters quote the value, which may be data.
			throw new InvalidOperationException(
				$"The value of SAP field '{fieldName}' cannot be converted to {valueType.Name} for property '{property.DeclaringType?.Name}.{property.Name}' ({ex.GetType().Name}).");
		}
	}

	/// <summary>
	/// Checks whether the <c>RFC_READ_TABLE</c> function module on <paramref name="rfcDestination"/> exposes
	/// all of the specified <paramref name="parameterNames"/>.
	/// </summary>
	/// <param name="rfcDestination">The RFC destination to probe.</param>
	/// <param name="functionName">The name of the RFC function to inspect.</param>
	/// <param name="parameterNames">The parameter names that must all be present.</param>
	/// <returns>
	/// <see langword="true"/> when the function has at least one parameter and all names in
	/// <paramref name="parameterNames"/> are found; <see langword="false"/> otherwise, including when
	/// metadata retrieval throws.
	/// </returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Metadata retrieval may fail for various transient SAP errors; returning false is the correct resilient fallback.")]
	internal static bool CheckIfRfcFunctionHasParameters(this RfcDestination rfcDestination,
		string functionName,
		IEnumerable<string> parameterNames)
	{
		try
		{
			RfcFunctionMetadata rfcFunctionMetadata = rfcDestination.Repository.GetFunctionMetadata(functionName);
			return rfcFunctionMetadata.ParameterCount > 0
				&& parameterNames.All(paramName => rfcFunctionMetadata.TryNameToIndex(paramName) != -1);
		}
		catch
		{
			return false;
		}
	}

	/// <summary>
	/// Invokes <c>RFC_READ_TABLE</c> with <c>NO_DATA = 'X'</c> to retrieve field metadata (names, offsets, lengths, types)
	/// for the specified <paramref name="tableName"/>.
	/// </summary>
	/// <param name="rfcDestination">The RFC destination to invoke the function against.</param>
	/// <param name="tableName">The name of the SAP transparent table.</param>
	/// <param name="fields">Specific field names to retrieve metadata for; pass <see langword="null"/> to retrieve all fields.</param>
	/// <returns>A list of <see cref="SapDbFieldInfo"/> describing each returned field's name, offset, length, type, and label.</returns>
	private static List<SapDbFieldInfo> UsingRfcReadTabeGetFields(
		RfcDestination rfcDestination,
		string tableName,
		List<string>? fields)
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
		rfcReadTableFunction.Invoke(rfcDestination);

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
	/// Retrieves and caches SAP system metadata (System ID and Client) for the specified RFC destination.
	/// </summary>
	/// <param name="destination">The RFC destination to retrieve system metadata from. Must not be <see langword="null"/>.</param>
	/// <remarks>
	/// <para>
	/// This method first attempts to retrieve system metadata from the destination's properties.
	/// If those are not available, it invokes the <c>GET_SYSTEM_DATA_RFC</c> function module on the SAP system.
	/// Regardless of success or failure, the result is cached to avoid repeated invocations for the same destination.
	/// </para>
	/// <para>
	/// If the <c>GET_SYSTEM_DATA_RFC</c> function module is not available (typically on older SAP releases),
	/// the method silently continues without caching, allowing fallback logic in callers.
	/// </para>
	/// <para>
	/// The cache is keyed by the uppercase destination name and persists for the application's lifetime.
	/// </para>
	/// </remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Metadata retrieval may fail for various transient SAP errors; returning false is the correct resilient fallback.")]
	private static void CacheSapSystemData(RfcDestination destination)
	{
		string cacheKey = destination.Name.ToUpperInvariant();
		if (!_sapSystemDataCache.ContainsKey(cacheKey))
		{
			if (!string.IsNullOrWhiteSpace(destination.SystemID)
				&& !string.IsNullOrWhiteSpace(destination.Client))
			{
				_sapSystemDataCache[cacheKey] = new()
				{
					SystemId = destination.SystemID,
					Client = destination.Client
				};
			}
			else
			{
				try
				{
					RfcRepository repository = destination.Repository;
					IRfcFunction rfcFunction = repository.CreateFunction("GET_SYSTEM_DATA_RFC");
					rfcFunction.Invoke(destination);

					string systemId = rfcFunction.GetString("EV_SYSID");
					string client = rfcFunction.GetString("EV_CLIENT");

					if (!string.IsNullOrWhiteSpace(systemId) && !string.IsNullOrWhiteSpace(client))
					{
						_sapSystemDataCache[cacheKey] = new()
						{
							SystemId = systemId,
							Client = client
						};
					}
				}
				catch (RfcInvalidStateException ex) when (ex.Message?.Contains("FU_NOT_FOUND", StringComparison.OrdinalIgnoreCase) == true)
				{
					// The GET_SYSTEM_DATA_RFC function module is not available on this SAP system, likely due to an older release version.
					// In this case, we cannot retrieve the system ID and client, so we will leave the cache entry unset.
				}
			}
		}
	}

	/// <summary>
	/// Retrieves the SAP System ID from the specified RFC destination.
	/// </summary>
	/// <param name="destination">The RFC destination to retrieve the System ID from. Must not be <see langword="null"/>.</param>
	/// <returns>
	/// The SAP System ID (e.g., "PRD", "QAS", "DEV") from the destination.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the System ID cannot be retrieved from the destination. This typically indicates that the destination is not correctly configured or the SAP system does not support metadata retrieval.</exception>
	/// <remarks>
	/// <para>
	/// System metadata is cached after the first successful retrieval, so subsequent calls for the same destination
	/// do not incur additional RFC function invocations. The cache persists for the application's lifetime.
	/// </para>
	/// </remarks>
	public static string GetSystemId(this RfcDestination destination)
	{
		ArgumentNullException.ThrowIfNull(destination);
		CacheSapSystemData(destination);

		if (!_sapSystemDataCache.TryGetValue(destination.Name.ToUpperInvariant(), out SapSystemData? systemData) || string.IsNullOrWhiteSpace(systemData.SystemId))
		{
			throw new InvalidOperationException($"Unable to retrieve System ID for destination '{destination.Name}'. Ensure that the destination is correctly configured.");
		}

		return systemData.SystemId;
	}

	/// <summary>
	/// Retrieves the SAP Client from the specified RFC destination.
	/// </summary>
	/// <param name="destination">The RFC destination to retrieve the Client from. Must not be <see langword="null"/>.</param>
	/// <returns>
	/// The SAP Client ID (e.g., "100", "200") from the destination.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the Client cannot be retrieved from the destination. This typically indicates that the destination is not correctly configured or the SAP system does not support metadata retrieval.</exception>
	/// <remarks>
	/// <para>
	/// System metadata is cached after the first successful retrieval, so subsequent calls for the same destination
	/// do not incur additional RFC function invocations. The cache persists for the application's lifetime.
	/// </para>
	/// </remarks>
	public static string GetClient(this RfcDestination destination)
	{
		ArgumentNullException.ThrowIfNull(destination);
		CacheSapSystemData(destination);

		if (!_sapSystemDataCache.TryGetValue(destination.Name.ToUpperInvariant(), out SapSystemData? systemData) || string.IsNullOrWhiteSpace(systemData.Client))
		{
			throw new InvalidOperationException($"Unable to retrieve Client for destination '{destination.Name}'. Ensure that the destination is correctly configured.");
		}

		return systemData.Client;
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
	/// <param name="query">Optional RFC_READ_TABLE WHERE clause (max 72 chars per chunk; automatically split). Default is null.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A lazy <see cref="IEnumerable{T}"/> that yields mapped instances as batches are retrieved.</returns>
	/// <exception cref="NotSupportedException">
	/// Thrown when the expected row string length exceeds 512 characters but the target SAP system does not support
	/// the <c>USE_ET_DATA_4_RETURN</c> and <c>ET_DATA</c> parameters on <c>RFC_READ_TABLE</c>.
	/// </exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is null.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="tableName"/> is null or whitespace.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown when <paramref name="offset"/> is negative, <paramref name="batchSize"/> is not positive or <paramref name="maxRows"/> is less than -1.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown during enumeration when no field is returned for the table, or when a non-empty value cannot be converted to the type of its property.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The arguments are checked when the method is called. The SAP system is called when the result is enumerated.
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
		// Query is only used when it is not null or whitespace, so no need to validate it.

		return ReadTable<T>(destination, tableName, fields, offset, maxRows, batchSize, query, cancellationToken);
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
		string? query,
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
		List<SapDbFieldInfo> tableFields = UsingRfcReadTabeGetFields(destination, tableName, requestedFields);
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
				if (!string.IsNullOrWhiteSpace(query))
				{
					foreach (string optionsChunk in query.Chunk(72).Select(a => new string(a)))
					{
						rfcOptionsTable.Append();
						rfcOptionsTable.SetValue("TEXT", optionsChunk);
					}
				}

				cancellationToken.ThrowIfCancellationRequested();
				rfcFunction.Invoke(destination);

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
