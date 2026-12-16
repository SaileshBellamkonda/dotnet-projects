// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.TextExtract.Contracts;

public sealed partial class PublicSurfaceTests
{
	private static bool IsRecordClass(Type type)
	{
		return type.IsClass && type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) is not null;
	}

	private static bool IsReadOnlyStruct(Type type)
	{
		return type.IsValueType && type.CustomAttributes.Any(static attribute => attribute.AttributeType.FullName == "System.Runtime.CompilerServices.IsReadOnlyAttribute");
	}

	private static void AssertSealedClass(Type type)
	{
		Assert.True(type.IsPublic && type.IsClass && type.IsSealed && !type.IsAbstract, type.Name + " is not a public sealed class.");
		Assert.Equal("GoldBull.TextExtract", type.Namespace);
	}

	private static void AssertSealedRecord(Type type)
	{
		AssertSealedClass(type);
		Assert.True(IsRecordClass(type), type.Name + " is not a record.");
	}

	private static PropertyInfo Property(Type type, string name)
	{
		PropertyInfo? property = type.GetProperty(name, PUBLIC_MEMBERS);
		if (property is null)
		{
			Assert.Fail("Missing property " + type.Name + "." + name + ".");
		}

		return property;
	}

	private static void AssertProperty(Type type, string name, Type propertyType, bool nullable = false)
	{
		PropertyInfo property = Property(type, name);
		Assert.True(property.PropertyType == propertyType, type.Name + "." + name + " has the type " + property.PropertyType.Name + ", not " + propertyType.Name + ".");
		Assert.True(property.GetMethod is { IsPublic: true }, type.Name + "." + name + " has no public getter.");
		bool annotated = NULLABILITY.Create(property).ReadState == NullabilityState.Nullable;
		if (!propertyType.IsValueType)
		{
			Assert.True(annotated == nullable, type.Name + "." + name + (nullable ? " should be annotated as nullable." : " should not be annotated as nullable."));
		}
	}

	private static void AssertReadOnlyProperty(Type type, string name, Type propertyType, bool nullable = false)
	{
		AssertProperty(type, name, propertyType, nullable);
		MethodInfo? setter = Property(type, name).SetMethod;
		Assert.True(setter is null || !setter.IsPublic, type.Name + "." + name + " has a public setter.");
	}

	private static void AssertInitProperty(Type type, string name, Type propertyType, bool nullable = false)
	{
		AssertProperty(type, name, propertyType, nullable);
		MethodInfo? setter = Property(type, name).SetMethod;
		Assert.True(
			setter is { IsPublic: true } && setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)),
			type.Name + "." + name + " is not init-only.");
	}

	private static void AssertPositional(Type type, params IReadOnlyList<(string Name, Type Type)> members)
	{
		ConstructorInfo? constructor = type.GetConstructor([.. members.Select(static member => member.Type)]);
		if (constructor is null)
		{
			Assert.Fail("Missing constructor of " + type.Name + ".");
		}

		Assert.Equal(
			members.Select(static member => member.Name).ToArray(),
			constructor.GetParameters().Select(static parameter => parameter.Name).ToArray());
	}

	private static MethodInfo Method(Type type, string name, params IReadOnlyList<Type> parameters)
	{
		MethodInfo? method = type.GetMethod(name, PUBLIC_MEMBERS, binder: null, types: [.. parameters], modifiers: null);
		if (method is null)
		{
			Assert.Fail("Missing method " + type.Name + "." + name + "(" + string.Join(", ", parameters.Select(static parameter => parameter.Name)) + ").");
		}

		return method;
	}

	private static void AssertMethod(Type type, string name, Type returnType, bool nullableReturn, params IReadOnlyList<Type> parameters)
	{
		MethodInfo method = Method(type, name, parameters);
		Assert.True(method.ReturnType == returnType, type.Name + "." + name + " returns " + method.ReturnType.Name + ", not " + returnType.Name + ".");
		if (!returnType.IsValueType && returnType != typeof(void))
		{
			bool annotated = NULLABILITY.Create(method.ReturnParameter).ReadState == NullabilityState.Nullable;
			Assert.True(annotated == nullableReturn, type.Name + "." + name + (nullableReturn ? " should return a nullable." : " should not return a nullable."));
		}
	}

	private static void AssertParameter(MethodBase method, string name, bool nullable, bool optional)
	{
		ParameterInfo? parameter = method.GetParameters().FirstOrDefault(candidate => candidate.Name == name);
		if (parameter is null)
		{
			Assert.Fail("Missing parameter " + method.DeclaringType?.Name + "." + method.Name + "(" + name + ").");
		}

		Assert.True(parameter.HasDefaultValue == optional, method.DeclaringType?.Name + "." + method.Name + "(" + name + ") " + (optional ? "should be optional." : "should not be optional."));
		if (!parameter.ParameterType.IsValueType)
		{
			bool annotated = NULLABILITY.Create(parameter).WriteState == NullabilityState.Nullable;
			Assert.True(annotated == nullable, method.DeclaringType?.Name + "." + method.Name + "(" + name + ")" + (nullable ? " should be annotated as nullable." : " should not be annotated as nullable."));
		}
	}

	private static void AssertExtractMethods(Type type)
	{
		Type[] common = [typeof(ExtractOptions), typeof(CancellationToken)];
		AssertMethod(type, "Extract", typeof(ExtractResult), false, [typeof(string), .. common]);
		AssertMethod(type, "Extract", typeof(ExtractResult), false, [typeof(ReadOnlySpan<char>), .. common]);
		AssertMethod(type, "Extract", typeof(ExtractResult), false, [typeof(TextReader), .. common]);
		AssertMethod(type, "ExtractAsync", typeof(Task<ExtractResult>), false, [typeof(TextReader), .. common]);
		foreach (MethodInfo method in (MethodInfo[])
		[
			Method(type, "Extract", typeof(string), typeof(ExtractOptions), typeof(CancellationToken)),
			Method(type, "Extract", typeof(ReadOnlySpan<char>), typeof(ExtractOptions), typeof(CancellationToken)),
			Method(type, "Extract", typeof(TextReader), typeof(ExtractOptions), typeof(CancellationToken)),
			Method(type, "ExtractAsync", typeof(TextReader), typeof(ExtractOptions), typeof(CancellationToken)),
		])
		{
			AssertParameter(method, "options", true, true);
			AssertParameter(method, "cancellationToken", false, true);
			Assert.Equal(typeof(CancellationToken), method.GetParameters()[^1].ParameterType);
		}
	}
}
