// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Puts <see cref="SecretValueAttribute"/> and <see cref="ConnectionNameAttribute"/> into a schema, as
/// <c>writeOnly</c> and <c>x-connection</c>, and tells whether a schema can show every one of them.
/// </summary>
internal static class SchemaMarks
{
	/// <summary>Marks the schema of a property from the property and from the constructor parameter that fills it.</summary>
	/// <param name="context">What the exporter is writing.</param>
	/// <param name="schema">The schema it wrote.</param>
	/// <returns>The schema, with the marks.</returns>
	public static JsonNode Transform(JsonSchemaExporterContext context, JsonNode schema)
	{
		if (context.PropertyInfo is not { } property)
		{
			return schema;
		}

		schema = Mark(Mark(schema, property.AttributeProvider), property.AssociatedParameter?.AttributeProvider);
		if (property.AttributeProvider is MemberInfo { DeclaringType: { } declaring } member)
		{
			// A struct is filled through its properties, so the exporter does not tie them to the parameters that carry
			// the attributes of a positional record.
			foreach (ParameterInfo parameter in declaring.GetConstructors().SelectMany(static constructor => constructor.GetParameters()))
			{
				if (string.Equals(parameter.Name, member.Name, StringComparison.OrdinalIgnoreCase))
				{
					schema = Mark(schema, parameter);
				}
			}
		}

		return schema;
	}

	/// <summary>Adds the marks a property or a parameter carries to its schema.</summary>
	/// <param name="schema">The schema of the value.</param>
	/// <param name="member">The property or parameter, if there is one to read.</param>
	/// <returns>The schema, replaced by an object when it was <see langword="true"/> and there is a mark to add.</returns>
	public static JsonNode Mark(JsonNode schema, ICustomAttributeProvider? member)
	{
		bool secret = Find<SecretValueAttribute>(member) is not null;
		ConnectionNameAttribute? connection = Find<ConnectionNameAttribute>(member);
		if (!secret && connection is null)
		{
			return schema;
		}

		// A value that may be anything is written as true, which has no room for a mark.
		JsonObject marked = schema as JsonObject ?? [];
		if (secret)
		{
			marked["writeOnly"] = true;
		}

		if (connection is not null)
		{
			marked["x-connection"] = connection.ConnectionType;
		}

		return marked;
	}

	/// <summary>Tells whether the schema of a type shows every mark below it.</summary>
	/// <param name="type">The type the schema describes.</param>
	/// <param name="options">The options the schema was derived with.</param>
	/// <returns>
	/// <see langword="false"/> when a marked member stands inside a value a converter writes its own way, of which the
	/// schema says nothing.
	/// </returns>
	public static bool AllShow(Type type, JsonSerializerOptions options) => AllShow(type, options, []);

	private static bool AllShow(Type type, JsonSerializerOptions options, HashSet<Type> seen)
	{
		type = Nullable.GetUnderlyingType(type) ?? type;

		// A type met again is being looked at, or was found to show everything.
		if (!seen.Add(type))
		{
			return true;
		}

		JsonTypeInfo info = options.GetTypeInfo(type);
		if (info.PolymorphismOptions is { } polymorphism && !polymorphism.DerivedTypes.All(derived => AllShow(derived.DerivedType, options, seen)))
		{
			return false;
		}

		return info.Kind switch
		{
			JsonTypeInfoKind.Object => info.Properties.All(property => property.CustomConverter is null
				? AllShow(property.PropertyType, options, seen)
				: !HoldsMarks(property.PropertyType, [])),
			JsonTypeInfoKind.Enumerable or JsonTypeInfoKind.Dictionary => info.ElementType is not { } element || AllShow(element, options, seen),

			// A simple value, or one a converter writes: the schema says nothing about what is inside.
			_ => !HoldsMarks(type, []),
		};
	}

	/// <summary>Tells whether a type, or anything it is made of, has a marked member.</summary>
	private static bool HoldsMarks(Type type, HashSet<Type> seen)
	{
		if (!seen.Add(type))
		{
			return false;
		}

		if (type.HasElementType)
		{
			return HoldsMarks(type.GetElementType()!, seen);
		}

		if (type.IsGenericType && type.GetGenericArguments().Any(argument => HoldsMarks(argument, seen)))
		{
			return true;
		}

		// No type of the framework carries the marks.
		if (type.Namespace is { } name && (name == "System" || name.StartsWith("System.", StringComparison.Ordinal)))
		{
			return false;
		}

		PropertyInfo[] properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
		return properties.Any(IsMarked)
			|| type.GetConstructors().SelectMany(constructor => constructor.GetParameters()).Any(IsMarked)
			|| properties.Any(property => HoldsMarks(property.PropertyType, seen))
			|| type.GetFields(BindingFlags.Public | BindingFlags.Instance).Any(field => HoldsMarks(field.FieldType, seen));
	}

	/// <summary>Tells whether a property or a parameter carries a mark.</summary>
	/// <param name="member">The property or parameter.</param>
	/// <returns><see langword="true"/> when it is marked as secret or as a connection name.</returns>
	public static bool IsMarked(ICustomAttributeProvider member)
		=> Find<SecretValueAttribute>(member) is not null || Find<ConnectionNameAttribute>(member) is not null;

	// Through the reflection extensions, which also see the attribute of a property that is overridden.
	private static TAttribute? Find<TAttribute>(ICustomAttributeProvider? member)
		where TAttribute : Attribute
		=> member switch
		{
			MemberInfo declared => declared.GetCustomAttribute<TAttribute>(),
			ParameterInfo parameter => parameter.GetCustomAttribute<TAttribute>(),
			_ => null,
		};
}
