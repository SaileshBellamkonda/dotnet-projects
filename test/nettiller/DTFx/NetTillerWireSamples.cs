// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Reflection;

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Builds the sample value the wire-format golden file of a contract type is recorded from: every member of every record is set to a non-default value, the init-only members and the inherited
/// <c>AdditionalData</c> included, so that renaming, retyping or dropping a member changes the JSON.
/// </summary>
/// <remarks>
/// <para>
/// A text is the name of the member that holds it, so a golden file shows which member each value belongs to. A number or a duration is derived from the member name and is never zero. An enum
/// value is the last one declared, or every flag of a flags enum; the golden file of an enum itself lists every value it declares. A list or a dictionary holds one element.
/// </para>
/// <para>
/// The samples are not necessarily valid requests (a fleet input with a progress record and no targets in it, for instance): the orchestrations validate that, and the golden files only pin the shape
/// of the JSON.
/// </para>
/// </remarks>
internal static class NetTillerWireSamples
{
	/// <summary>
	/// Builds the sample of a contract type.
	/// </summary>
	/// <param name="type">A contract record or enum.</param>
	/// <returns>The record with every member set, or, for an enum, the array of every value the enum declares.</returns>
	public static object Create(Type type)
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

		if (actual == typeof(long))
		{
			return (long)name.Length + 1;
		}

		if (actual == typeof(double))
		{
			return name.Length + 0.5;
		}

		if (actual == typeof(TimeSpan))
		{
			return TimeSpan.FromSeconds(name.Length + 0.5);
		}

		if (actual.IsEnum)
		{
			return BuildEnum(actual);
		}

		if (actual.IsGenericType && actual.GetGenericTypeDefinition() is { } definition && (definition == typeof(IReadOnlyList<>) || definition == typeof(List<>)))
		{
			Type element = actual.GetGenericArguments()[0];
			IList list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(element))!;
			list.Add(Build(element, name, path));
			return list;
		}

		if (actual.IsGenericType && actual.GetGenericTypeDefinition() == typeof(Dictionary<,>))
		{
			IDictionary dictionary = (IDictionary)Activator.CreateInstance(actual)!;
			Type[] arguments = actual.GetGenericArguments();
			dictionary.Add(Build(arguments[0], name + "Key", path), Build(arguments[1], name + "Value", path));
			return dictionary;
		}

		return BuildRecord(actual, path);
	}

	private static object BuildEnum(Type type)
	{
		Array values = Enum.GetValues(type);
		if (!type.IsDefined(typeof(FlagsAttribute), inherit: false))
		{
			return values.GetValue(values.Length - 1)!;
		}

		long combined = 0;
		foreach (object value in values)
		{
			combined |= Convert.ToInt64(value, CultureInfo.InvariantCulture);
		}

		return Enum.ToObject(type, combined);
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
			if (property.GetIndexParameters().Length > 0 || property.SetMethod is not { IsPublic: true } || constructed.Contains(property.Name, StringComparer.OrdinalIgnoreCase))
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

		path.Remove(type);
		return instance;
	}
}
