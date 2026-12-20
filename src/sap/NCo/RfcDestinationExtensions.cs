// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.NCo.Diagnostics;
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
public static partial class RfcDestinationExtensions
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
	/// Builds the property setter actions for a given CLR type, indexed by SAP field name (UPPERCASE).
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
	internal static Dictionary<string, Action<object?, object?>> BuildPropertySetterCache<T>()
	{
		Dictionary<string, Action<object?, object?>> setters = [];

		foreach (PropertyInfo property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite))
		{
			// Build the setter action for this property
			Type? underlyingType = Nullable.GetUnderlyingType(property.PropertyType);
			TypeConverter converter = TypeDescriptor.GetConverter(underlyingType ?? property.PropertyType);

			// Register one setter per field name alias, so that a failure can name the SAP field (last property wins on conflict)
			foreach (string fieldName in GetFieldNames(property))
			{
				setters[fieldName] = (instance, rawValue) => SetPropertyValue(instance, rawValue, property, underlyingType, converter, fieldName);
			}
		}

		return setters;
	}

	/// <summary>
	/// Gets the SAP names of a property, in attribute priority order, or its own name when it has no attribute.
	/// </summary>
	/// <param name="property">The property.</param>
	/// <returns>The names in upper case; never empty.</returns>
	internal static string[] GetFieldNames(PropertyInfo property)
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

		return [.. fieldNames];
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
	internal static void SetPropertyValue(object? instance, object? rawValue, PropertyInfo property, Type? underlyingType, TypeConverter converter, string fieldName)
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
	/// the function does not exist.
	/// </returns>
	/// <exception cref="RfcBaseException">Thrown when the metadata cannot be read for another reason, such as a communication or logon failure.</exception>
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
		catch (RfcInvalidStateException ex) when (IsFunctionNotFound(ex))
		{
			return false;
		}
	}

	/// <summary>Determines whether <paramref name="exception"/> says that the SAP system has no such function module.</summary>
	/// <param name="exception">The exception of a metadata query.</param>
	/// <returns><see langword="true"/> when the message has the <c>FU_NOT_FOUND</c> key.</returns>
	private static bool IsFunctionNotFound(RfcInvalidStateException exception) =>
		exception.Message.Contains("FU_NOT_FOUND", StringComparison.OrdinalIgnoreCase);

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
					SapNcoTelemetry.Invoke(rfcFunction, destination);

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
				catch (RfcInvalidStateException ex) when (IsFunctionNotFound(ex))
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
}
