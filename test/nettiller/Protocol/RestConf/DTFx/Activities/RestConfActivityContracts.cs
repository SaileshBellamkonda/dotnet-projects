// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// Finds the types of the contract of the RESTCONF activities and builds the sample value that the golden file of each is compared with.
/// </summary>
/// <remarks>
/// <para>
/// The types are found by reflection, so a record or an enumeration that is added to the contract fails the tests that pin the list and the golden files until it is covered. In a sample every member of every record is set to a non-default
/// value, the init-only members and the inherited <c>AdditionalData</c> bag included, so that renaming, retyping or dropping any member changes the JSON. A text is the name of the member that holds it, which shows in a golden file which member
/// each value belongs to; a number is derived from the member name and is never zero; an enumeration takes its last value; a list or a dictionary holds one element.
/// </para>
/// </remarks>
internal static class RestConfActivityContracts
{
	/// <summary>Gets the records and enumerations of the contract, by name.</summary>
	/// <value>The public records and enumerations of the contract assembly; the interface and the static classes are not data and are left out.</value>
	internal static IReadOnlyDictionary<string, Type> Types { get; } = typeof(IRestConfActivities).Assembly.GetExportedTypes()
		.Where(static type => type.IsEnum || (type.IsClass && !type.IsAbstract && type.GetProperty("EqualityContract", BindingFlags.Instance | BindingFlags.NonPublic) is not null))
		.ToDictionary(static type => type.Name, StringComparer.Ordinal);

	/// <summary>Gets the top-level request records of the contract.</summary>
	/// <value>The records whose names end in <c>ActivityRequestV1</c>.</value>
	internal static IReadOnlyList<Type> Requests { get; } = [.. Types.Values.Where(static type => type.Name.EndsWith("ActivityRequestV1", StringComparison.Ordinal)).OrderBy(static type => type.Name, StringComparer.Ordinal)];

	/// <summary>Gets the top-level result records of the contract.</summary>
	/// <value>The records whose names end in <c>ActivityResultV1</c>.</value>
	internal static IReadOnlyList<Type> Results { get; } = [.. Types.Values.Where(static type => type.Name.EndsWith("ActivityResultV1", StringComparison.Ordinal)).OrderBy(static type => type.Name, StringComparer.Ordinal)];

	/// <summary>Gets the names of the contract types.</summary>
	/// <value>The names in ordinal order.</value>
	internal static IReadOnlyList<string> TypeNames { get; } = [.. Types.Keys.Order(StringComparer.Ordinal)];

	/// <summary>Gets the names of the contract records.</summary>
	/// <value>The names in ordinal order.</value>
	internal static IReadOnlyList<string> RecordNames { get; } = [.. Types.Where(static pair => !pair.Value.IsEnum).Select(static pair => pair.Key).Order(StringComparer.Ordinal)];

	/// <summary>Builds the sample of a contract type.</summary>
	/// <param name="type">A contract record or enumeration.</param>
	/// <returns>The record with every member set, or, for an enumeration, the array of every value it declares.</returns>
	internal static object Create(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		return type.IsEnum ? Enum.GetValues(type) : Build(type, type.Name, []);
	}

	private static object Build(Type type, string name, HashSet<Type> path)
	{
		Type actual = Nullable.GetUnderlyingType(type) ?? type;
		if (actual == typeof(string))
		{
			return name;
		}

		if (actual == typeof(bool))
		{
			return true;
		}

		if (actual == typeof(int))
		{
			return name.Length + 1;
		}

		if (actual.IsEnum)
		{
			Array values = Enum.GetValues(actual);
			return values.GetValue(values.Length - 1)!;
		}

		if (actual.IsGenericType && actual.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
		{
			Type element = actual.GetGenericArguments()[0];
			IList list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(element))!;
			_ = list.Add(Build(element, name, path));
			return list;
		}

		return BuildRecord(actual, path);
	}

	private static object BuildRecord(Type type, HashSet<Type> path)
	{
		if (!path.Add(type))
		{
			throw new InvalidOperationException($"{type.Name} contains itself, so no finite sample exists.");
		}

		ConstructorInfo constructor = type.GetConstructors().OrderByDescending(static candidate => candidate.GetParameters().Length).First();
		ParameterInfo[] parameters = constructor.GetParameters();
		object instance = constructor.Invoke([.. parameters.Select(parameter => Build(parameter.ParameterType, parameter.Name!, path))]);
		HashSet<string> constructed = [.. parameters.Select(static parameter => parameter.Name!)];
		foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
		{
			if (property.GetIndexParameters().Length > 0 || property.SetMethod is not { IsPublic: true } || property.Name == "AdditionalData" || constructed.Contains(property.Name, StringComparer.OrdinalIgnoreCase))
			{
				continue;
			}

			property.SetValue(instance, Build(property.PropertyType, property.Name, path));
		}

		switch (instance)
		{
			case BaseInput input:
				input.AdditionalData["AdditionalDataKey"] = "AdditionalDataValue";
				break;
			case BaseResult result:
				result.AdditionalData["AdditionalDataKey"] = "AdditionalDataValue";
				break;
		}

		_ = path.Remove(type);
		return instance;
	}
}
