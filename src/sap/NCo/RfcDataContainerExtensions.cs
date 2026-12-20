// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

namespace GoldBull.Sap.NCo;

/// <summary>
/// Provides extension methods that copy objects to and from the parameters of an RFC function, or the fields of a structure or table row.
/// </summary>
/// <remarks>
/// <para>
/// A property is matched to the parameter or field that <see cref="RefNameAttribute"/> and the related attributes name, or to its own name, without regard to case.
/// </para>
/// <list type="bullet">
///   <item>A simple value, such as a string, number, date, time, flag, enumeration or byte array, is one parameter or field.</item>
///   <item>A collection is a table; its element type describes one row.</item>
///   <item>Any other class is a structure.</item>
/// </list>
/// </remarks>
public static class RfcDataContainerExtensions
{
	/// <summary>The format of an ABAP date.</summary>
	private const string SAP_DATE_FORMAT = "yyyyMMdd";

	/// <summary>The format of an ABAP time.</summary>
	private const string SAP_TIME_FORMAT = "HHmmss";

	/// <summary>The properties of each type, with their SAP names and converters.</summary>
	private static readonly ConcurrentDictionary<Type, MappedProperty[]> _mappedProperties = new();

	/// <summary>
	/// Sets the parameters or fields of <paramref name="container"/> from the public properties of <paramref name="source"/>.
	/// </summary>
	/// <param name="container">The function, structure or table row to set.</param>
	/// <param name="source">The object to read.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="container"/> or <paramref name="source"/> is <see langword="null"/>.</exception>
	/// <exception cref="RfcInvalidParameterException">Thrown when a property that has a value matches no parameter or field.</exception>
	/// <exception cref="RfcBaseException">Thrown when NCo cannot convert a value to the type of its parameter or field.</exception>
	/// <remarks>
	/// <para>
	/// A property that is <see langword="null"/> is not set, so SAP applies its default. A <see cref="bool"/> is written as <c>X</c> or blank, a <see cref="DateOnly"/> or
	/// <see cref="DateTime"/> as a date, and a <see cref="TimeOnly"/> or <see cref="TimeSpan"/> as a time; a <see cref="DateTime"/> for a time field gives its time of day. The
	/// items of a collection are appended to the table.
	/// </para>
	/// </remarks>
	public static void SetValues(this IRfcDataContainer container, object source)
	{
		ArgumentNullException.ThrowIfNull(container);
		ArgumentNullException.ThrowIfNull(source);

		HashSet<string> names = GetElementNames(container);
		foreach (MappedProperty mapped in GetMappedProperties(source.GetType()))
		{
			if (!mapped.Property.CanRead || mapped.Property.GetValue(source) is not { } value)
			{
				continue;
			}

			// A name that no element has is passed on, so that NCo reports it.
			string name = mapped.Names.FirstOrDefault(names.Contains) ?? mapped.Names[0];
			Type valueType = value.GetType();
			if (IsSimple(valueType))
			{
				SetSimpleValue(container, name, value);
			}
			else if (value is IEnumerable rows)
			{
				IRfcTable table = container.GetTable(name);
				foreach (object row in rows)
				{
					ThrowIfSimpleRow(row.GetType(), name);
					table.Append();
					table.CurrentRow.SetValues(row);
				}
			}
			else
			{
				container.GetStructure(name).SetValues(value);
			}
		}
	}

	/// <summary>
	/// Creates a <typeparamref name="T"/> from the parameters or fields of <paramref name="container"/>.
	/// </summary>
	/// <typeparam name="T">The type to create. Its writable properties are filled.</typeparam>
	/// <param name="container">The function, structure or table row to read.</param>
	/// <returns>The new object. A property that matches no parameter or field keeps the value a new instance has.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="container"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when a value cannot be converted to the type of its property.</exception>
	/// <exception cref="NotSupportedException">Thrown when a table is matched to a collection that cannot be created.</exception>
	/// <remarks>
	/// <para>
	/// Values are converted as <see cref="RfcDestinationExtensions.GetTable{T}"/> converts them. A collection property takes an array, or any type that a
	/// <see cref="List{T}"/> can be assigned to.
	/// </para>
	/// </remarks>
	public static T GetValues<T>(this IRfcDataContainer container)
		where T : new()
	{
		ArgumentNullException.ThrowIfNull(container);

		T result = new();
		Fill(container, result!);
		return result;
	}

	/// <summary>Fills the writable properties of <paramref name="target"/> from <paramref name="container"/>.</summary>
	/// <param name="container">The container to read.</param>
	/// <param name="target">The object to fill.</param>
	private static void Fill(IRfcDataContainer container, object target)
	{
		HashSet<string> names = GetElementNames(container);
		foreach (MappedProperty mapped in GetMappedProperties(target.GetType()))
		{
			PropertyInfo property = mapped.Property;
			if (!property.CanWrite || mapped.Names.FirstOrDefault(names.Contains) is not { } name)
			{
				continue;
			}

			Type valueType = mapped.UnderlyingType ?? property.PropertyType;
			if (valueType == typeof(byte[]))
			{
				property.SetValue(target, container.GetByteArray(name));
			}
			else if (IsSimple(valueType))
			{
				RfcDestinationExtensions.SetPropertyValue(target, GetRawValue(container, name), property, mapped.UnderlyingType, mapped.Converter, name);
			}
			else if (typeof(IEnumerable).IsAssignableFrom(valueType))
			{
				property.SetValue(target, ReadRows(container.GetTable(name), valueType, name));
			}
			else
			{
				object structure = Activator.CreateInstance(valueType)!;
				Fill(container.GetStructure(name), structure);
				property.SetValue(target, structure);
			}
		}
	}

	/// <summary>Reads the rows of a table into an array or a list.</summary>
	/// <param name="table">The table.</param>
	/// <param name="collectionType">The type of the property.</param>
	/// <param name="name">The name of the table, for the error message.</param>
	/// <returns>The array or <see cref="List{T}"/> of rows.</returns>
	/// <exception cref="NotSupportedException">The property type is neither an array nor assignable from a list.</exception>
	private static object ReadRows(IRfcTable table, Type collectionType, string name)
	{
		Type? rowType = collectionType.IsArray
			? collectionType.GetElementType()
			: collectionType.IsGenericType ? collectionType.GetGenericArguments()[0] : null;
		if (rowType is null || (!collectionType.IsArray && !collectionType.IsAssignableFrom(typeof(List<>).MakeGenericType(rowType))))
		{
			throw new NotSupportedException($"Table '{name}' cannot be read into {collectionType.Name}. Use an array or a List<T>.");
		}

		ThrowIfSimpleRow(rowType, name);

		IList rows = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(rowType))!;
		foreach (IRfcStructure row in table)
		{
			object item = Activator.CreateInstance(rowType)!;
			Fill(row, item);
			rows.Add(item);
		}

		if (!collectionType.IsArray)
		{
			return rows;
		}

		Array array = Array.CreateInstance(rowType, rows.Count);
		rows.CopyTo(array, 0);
		return array;
	}

	/// <summary>Sets one simple value in the format of SAP.</summary>
	/// <param name="container">The container.</param>
	/// <param name="name">The parameter or field.</param>
	/// <param name="value">The value.</param>
	private static void SetSimpleValue(IRfcDataContainer container, string name, object value)
	{
		object converted = value switch
		{
			bool flag => flag ? "X" : " ",
			DateOnly date => date.ToString(SAP_DATE_FORMAT, CultureInfo.InvariantCulture),
			TimeOnly time => time.ToString(SAP_TIME_FORMAT, CultureInfo.InvariantCulture),
			TimeSpan time => TimeOnly.FromTimeSpan(time).ToString(SAP_TIME_FORMAT, CultureInfo.InvariantCulture),
			DateTime moment => container.GetElementMetadata(name).DataType switch
			{
				RfcDataType.DATE => moment.ToString(SAP_DATE_FORMAT, CultureInfo.InvariantCulture),
				RfcDataType.TIME => moment.ToString(SAP_TIME_FORMAT, CultureInfo.InvariantCulture),
				_ => moment,
			},
			Enum or char or Guid => value.ToString()!,
			_ => value,
		};

		container.SetValue(name, converted);
	}

	/// <summary>Gets the text of a value, with dates and times in the form that a table row has.</summary>
	/// <param name="container">The container.</param>
	/// <param name="name">The parameter or field.</param>
	/// <returns>The value; a date is <c>yyyyMMdd</c> and a time <c>HHmmss</c>.</returns>
	private static string GetRawValue(IRfcDataContainer container, string name)
	{
		string value = container.GetString(name);
		return container.GetElementMetadata(name).DataType switch
		{
			RfcDataType.DATE => value.Replace("-", string.Empty, StringComparison.Ordinal),
			RfcDataType.TIME => value.Replace(":", string.Empty, StringComparison.Ordinal),
			_ => value,
		};
	}

	/// <summary>Gets the names of the parameters or fields of <paramref name="container"/>.</summary>
	/// <param name="container">The container.</param>
	/// <returns>The names, compared without regard to case.</returns>
	private static HashSet<string> GetElementNames(IRfcDataContainer container)
	{
		HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < container.ElementCount; i++)
		{
			names.Add(container.GetElementMetadata(i).Name);
		}

		return names;
	}

	/// <summary>Gets the public instance properties of a type with their SAP names, read once per type.</summary>
	/// <param name="type">The type.</param>
	/// <returns>The properties, without indexers.</returns>
	private static MappedProperty[] GetMappedProperties(Type type) =>
		_mappedProperties.GetOrAdd(type, static key =>
		[
			.. key.GetProperties(BindingFlags.Public | BindingFlags.Instance)
				.Where(static property => property.GetIndexParameters().Length == 0)
				.Select(static property =>
				{
					Type? underlyingType = Nullable.GetUnderlyingType(property.PropertyType);
					return new MappedProperty(property, RfcDestinationExtensions.GetFieldNames(property), underlyingType, TypeDescriptor.GetConverter(underlyingType ?? property.PropertyType));
				}),
		]);

	/// <summary>Determines whether a type is one value rather than a structure or a table.</summary>
	/// <param name="type">The type.</param>
	/// <returns><see langword="true"/> for a simple value.</returns>
	private static bool IsSimple(Type type) =>
		type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(object) || type == typeof(byte[]) || type == typeof(decimal)
		|| type == typeof(DateTime) || type == typeof(DateOnly) || type == typeof(TimeOnly) || type == typeof(TimeSpan) || type == typeof(Guid);

	/// <summary>Throws when the rows of a table are simple values, which name no field.</summary>
	/// <param name="rowType">The type of a row.</param>
	/// <param name="name">The name of the table, for the error message.</param>
	/// <exception cref="NotSupportedException">The type is a simple value.</exception>
	private static void ThrowIfSimpleRow(Type rowType, string name)
	{
		if (IsSimple(rowType))
		{
			throw new NotSupportedException($"A row of table '{name}' needs a class whose properties name the fields, not {rowType.Name}.");
		}
	}

	/// <summary>A property with its SAP names and converter.</summary>
	/// <param name="Property">The property.</param>
	/// <param name="Names">The SAP names, in priority order.</param>
	/// <param name="UnderlyingType">The type inside a <see cref="Nullable{T}"/> property, or <see langword="null"/>.</param>
	/// <param name="Converter">The converter of the property type.</param>
	private sealed record MappedProperty(PropertyInfo Property, string[] Names, Type? UnderlyingType, TypeConverter Converter);
}
