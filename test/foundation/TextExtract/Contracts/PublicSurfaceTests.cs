// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.TextExtract.Contracts;

/// <summary>
/// Checks the public API of the engine against the signatures of section 8 of the TextExtract specification by reflection: the public types of the root namespace are
/// exactly the types of the specification, of the kind it gives them (sealed class, record, struct, interface, enum, static class), and
/// carry the members, with the types, the nullability and the defaults it gives them. Tests may use reflection; the library may not.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PublicSurfaceTests
{
	private const BindingFlags PUBLIC_MEMBERS = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

	private static readonly Assembly ASSEMBLY = typeof(TextExtractTemplate).Assembly;

	private static readonly NullabilityInfoContext NULLABILITY = new();

	private static readonly Type[] ENGINE_TYPES =
	[
		typeof(DiagnosticSeverity),
		typeof(Diagnostic),
		typeof(DiagnosticCodes),
		typeof(FieldType),
		typeof(FieldValue),
		typeof(ExtractRecord),
		typeof(ExtractStatistics),
		typeof(ExtractResult),
		typeof(TemplateLimits),
		typeof(TemplateOptions),
		typeof(ExtractLimits),
		typeof(ExtractOptions),
		typeof(CatalogOptions),
		typeof(FieldDefinition),
		typeof(ColumnDefinition),
		typeof(AtEndBehavior),
		typeof(IExtractor),
		typeof(TemplateParseResult),
		typeof(TemplateException),
		typeof(TextExtractTemplate),
		typeof(TemplateSetResult),
		typeof(TemplateSet),
		typeof(CatalogEntry),
		typeof(CatalogParseResult),
		typeof(TemplateCatalog),
		typeof(LibraryLookup),
		typeof(TemplateLibrary),
		typeof(TemplateLinter),
		typeof(ExtractTraceOptions),
		typeof(ExtractTrace),
		typeof(ExtractTraceLine),
		typeof(ExtractTraceRule),
		typeof(ExtractTraceCapture),
		typeof(ExtractDriftOptions),
		typeof(ExtractDrift),
		typeof(UnmatchedLine),
		typeof(DroppedJoinRecord),
	];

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

	/// <summary>The public types of the root namespace are exactly those of section 8, and the assembly exports no other namespace.</summary>
	[Fact]
	public void PublicTypes_AreExactlyThoseOfTheSpecification()
	{
		// Act
		Type[] exported = ASSEMBLY.GetExportedTypes();
		string[] engine = [.. exported.Where(static type => type.Namespace == "GoldBull.TextExtract").Select(static type => type.Name).Order(StringComparer.Ordinal)];
		string[] strangers = [.. exported.Where(static type => type.Namespace != "GoldBull.TextExtract").Select(static type => type.FullName ?? type.Name)];

		// Assert
		Assert.Equal([.. ENGINE_TYPES.Select(static type => type.Name).Order(StringComparer.Ordinal)], engine);
		Assert.Empty(strangers);
	}

	/// <summary>Every type of the specification is public and in the root namespace.</summary>
	[Fact]
	public void EngineTypes_ArePublicInTheRootNamespace()
	{
		// Act & Assert
		Assert.All(ENGINE_TYPES, static type =>
		{
			Assert.True(type.IsPublic, type.Name + " is not public.");
			Assert.Equal("GoldBull.TextExtract", type.Namespace);
		});
	}

	/// <summary>Diagnostics are structs and enums as section 8.2 says.</summary>
	[Fact]
	public void Diagnostics_HaveTheShapeOfSection82()
	{
		// Act & Assert
		Assert.True(typeof(DiagnosticSeverity).IsEnum);
		Assert.Equal([0, 1, 2], (int[])[(int)DiagnosticSeverity.Info, (int)DiagnosticSeverity.Warning, (int)DiagnosticSeverity.Error]);
		Assert.True(IsReadOnlyStruct(typeof(Diagnostic)), "Diagnostic is not a readonly struct.");
		Assert.True(typeof(IEquatable<Diagnostic>).IsAssignableFrom(typeof(Diagnostic)));
		AssertProperty(typeof(Diagnostic), "Code", typeof(string));
		AssertProperty(typeof(Diagnostic), "Severity", typeof(DiagnosticSeverity));
		AssertProperty(typeof(Diagnostic), "Message", typeof(string));
		AssertProperty(typeof(Diagnostic), "Line", typeof(int));
		AssertProperty(typeof(Diagnostic), "Column", typeof(int));
		AssertProperty(typeof(Diagnostic), "Source", typeof(string), nullable: true);
		ConstructorInfo constructor = typeof(Diagnostic).GetConstructor([typeof(string), typeof(DiagnosticSeverity), typeof(string), typeof(int), typeof(int), typeof(string)])!;
		Assert.NotNull(constructor);
		Assert.True(constructor.GetParameters()[5].HasDefaultValue);
		AssertMethod(typeof(Diagnostic), "ToString", typeof(string), false);
		Assert.True(typeof(DiagnosticCodes).IsAbstract && typeof(DiagnosticCodes).IsSealed, "DiagnosticCodes is not a static class.");
		AssertMethod(typeof(DiagnosticCodes), "GetName", typeof(string), true, typeof(string));
	}

	/// <summary>The field value is a readonly struct with the members of section 8.3.</summary>
	[Fact]
	public void FieldValue_HasTheShapeOfSection83()
	{
		// Act & Assert
		Assert.True(IsReadOnlyStruct(typeof(FieldValue)), "FieldValue is not a readonly struct.");
		Assert.True(typeof(IEquatable<FieldValue>).IsAssignableFrom(typeof(FieldValue)));
		AssertMethod(typeof(FieldValue), "FromText", typeof(FieldValue), false, typeof(string));
		AssertMethod(typeof(FieldValue), "FromItems", typeof(FieldValue), false, typeof(IReadOnlyList<string>));
		AssertProperty(typeof(FieldValue), "IsList", typeof(bool));
		AssertProperty(typeof(FieldValue), "Text", typeof(string));
		AssertProperty(typeof(FieldValue), "Items", typeof(IReadOnlyList<string>));
		AssertMethod(typeof(FieldValue), "TryGetDecimal", typeof(bool), false, typeof(decimal).MakeByRefType());
		AssertMethod(typeof(FieldValue), "TryGetPrefix", typeof(bool), false, typeof(IPAddress).MakeByRefType(), typeof(int).MakeByRefType());
		Assert.Equal(["Text", "Int", "UInt", "Bool", "IPv4", "IPv6", "Mac", "Duration", "Bytes", "Decimal", "Cidr4", "Cidr6"], Enum.GetNames<FieldType>());
		AssertMethod(typeof(FieldValue), "Equals", typeof(bool), false, typeof(FieldValue));
		AssertMethod(typeof(FieldValue), "op_Equality", typeof(bool), false, typeof(FieldValue), typeof(FieldValue));
		AssertMethod(typeof(FieldValue), "op_Inequality", typeof(bool), false, typeof(FieldValue), typeof(FieldValue));
	}

	/// <summary>The record, the statistics and the result have the members of section 8.3.</summary>
	[Fact]
	public void RecordStatisticsAndResult_HaveTheShapeOfSection83()
	{
		// Act & Assert
		AssertSealedClass(typeof(ExtractRecord));
		Assert.False(IsRecordClass(typeof(ExtractRecord)), "ExtractRecord must be a class, not a record.");
		Assert.True(typeof(IEquatable<ExtractRecord>).IsAssignableFrom(typeof(ExtractRecord)));
		AssertReadOnlyProperty(typeof(ExtractRecord), "FieldNames", typeof(IReadOnlyList<string>));
		AssertReadOnlyProperty(typeof(ExtractRecord), "Count", typeof(int));
		Assert.NotNull(typeof(ExtractRecord).GetProperty("Item", typeof(FieldValue), [typeof(int)]));
		Assert.NotNull(typeof(ExtractRecord).GetProperty("Item", typeof(FieldValue), [typeof(string)]));
		AssertMethod(typeof(ExtractRecord), "TryGetValue", typeof(bool), false, typeof(string), typeof(FieldValue).MakeByRefType());
		AssertMethod(typeof(ExtractRecord), "Equals", typeof(bool), false, typeof(ExtractRecord));

		Assert.True(IsReadOnlyStruct(typeof(ExtractStatistics)), "ExtractStatistics is not a readonly struct.");
		ConstructorInfo constructor = typeof(ExtractStatistics).GetConstructor([typeof(long), typeof(long), typeof(long), typeof(long), typeof(long)])!;
		Assert.NotNull(constructor);
		Assert.Equal(
			["LinesRead", "LinesUnmatched", "RuleMatches", "RecordsEmitted", "RecordsSuppressed"],
			constructor.GetParameters().Select(static parameter => parameter.Name).ToArray());

		AssertSealedClass(typeof(ExtractResult));
		AssertReadOnlyProperty(typeof(ExtractResult), "Succeeded", typeof(bool));
		AssertReadOnlyProperty(typeof(ExtractResult), "FieldNames", typeof(IReadOnlyList<string>));
		AssertReadOnlyProperty(typeof(ExtractResult), "Records", typeof(IReadOnlyList<ExtractRecord>));
		AssertReadOnlyProperty(typeof(ExtractResult), "Diagnostics", typeof(IReadOnlyList<Diagnostic>));
		AssertReadOnlyProperty(typeof(ExtractResult), "Statistics", typeof(ExtractStatistics));
	}

	/// <summary>The trace has the members of its contract: a sealed class on the result, and the line, the rule and the capture as records with the given members.</summary>
	[Fact]
	public void Trace_HasTheShapeOfItsContract()
	{
		// Act & Assert
		AssertReadOnlyProperty(typeof(ExtractResult), "Trace", typeof(ExtractTrace), nullable: true);

		AssertSealedClass(typeof(ExtractTrace));
		Assert.False(IsRecordClass(typeof(ExtractTrace)), "ExtractTrace must be a class, not a record.");
		Assert.Empty(typeof(ExtractTrace).GetConstructors());
		AssertReadOnlyProperty(typeof(ExtractTrace), "Lines", typeof(IReadOnlyList<ExtractTraceLine>));
		AssertReadOnlyProperty(typeof(ExtractTrace), "IsTruncated", typeof(bool));

		AssertSealedRecord(typeof(ExtractTraceLine));
		AssertPositional(typeof(ExtractTraceLine), ("LineNumber", typeof(int)), ("State", typeof(string)), ("Rules", typeof(IReadOnlyList<ExtractTraceRule>)), ("Source", typeof(string)));
		AssertProperty(typeof(ExtractTraceLine), "Source", typeof(string), nullable: true);
		AssertProperty(typeof(ExtractTraceLine), "State", typeof(string));

		AssertSealedRecord(typeof(ExtractTraceRule));
		AssertPositional(
			typeof(ExtractTraceRule),
			("RuleLine", typeof(int)),
			("Captures", typeof(IReadOnlyList<ExtractTraceCapture>)),
			("RecordAction", typeof(string)),
			("FlowAction", typeof(string)),
			("NextState", typeof(string)));

		Assert.True(IsReadOnlyStruct(typeof(ExtractTraceCapture)), "ExtractTraceCapture is not a readonly struct.");
		AssertPositional(typeof(ExtractTraceCapture), ("Field", typeof(string)), ("Text", typeof(string)));
		AssertProperty(typeof(ExtractTraceCapture), "Text", typeof(string), nullable: true);
		AssertProperty(typeof(ExtractTraceCapture), "Field", typeof(string));
	}

	/// <summary>The drift signals have the members of their contract: a sealed class on the result, two value types for the entries, and the failing rule line.</summary>
	[Fact]
	public void Drift_HasTheShapeOfItsContract()
	{
		// Act & Assert
		AssertReadOnlyProperty(typeof(ExtractResult), "Drift", typeof(ExtractDrift), nullable: true);
		AssertReadOnlyProperty(typeof(ExtractResult), "FailureRuleLine", typeof(int));
		AssertReadOnlyProperty(typeof(ExtractResult), "MatchedNonBlankLine", typeof(bool));

		AssertSealedClass(typeof(ExtractDrift));
		Assert.False(IsRecordClass(typeof(ExtractDrift)), "ExtractDrift must be a class, not a record.");
		Assert.Empty(typeof(ExtractDrift).GetConstructors());
		AssertReadOnlyProperty(typeof(ExtractDrift), "UnmatchedLines", typeof(IReadOnlyList<UnmatchedLine>));
		AssertReadOnlyProperty(typeof(ExtractDrift), "DroppedJoinRecords", typeof(IReadOnlyList<DroppedJoinRecord>));
		AssertReadOnlyProperty(typeof(ExtractDrift), "DroppedJoinRecordCount", typeof(long));
		AssertReadOnlyProperty(typeof(ExtractDrift), "IsTruncated", typeof(bool));

		Assert.True(IsReadOnlyStruct(typeof(UnmatchedLine)), "UnmatchedLine is not a readonly struct.");
		AssertPositional(typeof(UnmatchedLine), ("Source", typeof(string)), ("LineNumber", typeof(int)));
		AssertProperty(typeof(UnmatchedLine), "Source", typeof(string), nullable: true);

		Assert.True(IsReadOnlyStruct(typeof(DroppedJoinRecord)), "DroppedJoinRecord is not a readonly struct.");
		AssertPositional(typeof(DroppedJoinRecord), ("Source", typeof(string)), ("RecordNumber", typeof(int)));
		AssertProperty(typeof(DroppedJoinRecord), "Source", typeof(string), nullable: true);
	}

	/// <summary>The options and limits are sealed records with a <c>Default</c> and init-only properties (section 8.4).</summary>
	[Fact]
	public void OptionsAndLimits_HaveTheShapeOfSection84()
	{
		// Act & Assert
		foreach (Type type in (Type[])[typeof(TemplateLimits), typeof(TemplateOptions), typeof(ExtractLimits), typeof(ExtractOptions), typeof(CatalogOptions), typeof(ExtractTraceOptions), typeof(ExtractDriftOptions)])
		{
			AssertSealedRecord(type);
			AssertReadOnlyProperty(type, "Default", type);
			Assert.NotNull(type.GetConstructor(Type.EmptyTypes));
		}

		foreach (string name in (string[])["MaxTemplateChars", "MaxFields", "MaxStates", "MaxRules", "MaxRulesPerState", "MaxPatternChars", "MaxExpandedPatternChars", "MaxNameChars"])
		{
			AssertInitProperty(typeof(TemplateLimits), name, typeof(int));
		}

		AssertInitProperty(typeof(TemplateOptions), "Limits", typeof(TemplateLimits));
		AssertInitProperty(typeof(TemplateOptions), "MatchTimeout", typeof(TimeSpan));
		AssertInitProperty(typeof(ExtractLimits), "MaxInputChars", typeof(int));
		AssertInitProperty(typeof(ExtractLimits), "MaxLineChars", typeof(int));
		AssertInitProperty(typeof(ExtractLimits), "MaxRecords", typeof(int));
		AssertInitProperty(typeof(ExtractOptions), "Limits", typeof(ExtractLimits));
		AssertInitProperty(typeof(ExtractOptions), "Trace", typeof(ExtractTraceOptions), nullable: true);
		AssertInitProperty(typeof(ExtractTraceOptions), "MaxLines", typeof(int));
		AssertInitProperty(typeof(ExtractOptions), "Drift", typeof(ExtractDriftOptions), nullable: true);
		AssertInitProperty(typeof(ExtractDriftOptions), "MaxEntries", typeof(int));
		AssertInitProperty(typeof(CatalogOptions), "MaxCatalogChars", typeof(int));
		AssertInitProperty(typeof(CatalogOptions), "MaxEntries", typeof(int));
		AssertInitProperty(typeof(CatalogOptions), "MaxPatternChars", typeof(int));
		AssertInitProperty(typeof(CatalogOptions), "MatchTimeout", typeof(TimeSpan));
	}

	/// <summary>The definition of a field, the interface and the template have the members of section 8.5.</summary>
	[Fact]
	public void Templates_HaveTheShapeOfSection85()
	{
		// Act & Assert
		AssertSealedClass(typeof(FieldDefinition));
		AssertReadOnlyProperty(typeof(FieldDefinition), "Name", typeof(string));
		AssertReadOnlyProperty(typeof(FieldDefinition), "Pattern", typeof(string));
		foreach (string flag in (string[])["IsCarry", "IsBackfill", "IsCollect", "IsRequired", "IsKey"])
		{
			AssertReadOnlyProperty(typeof(FieldDefinition), flag, typeof(bool));
		}

		AssertReadOnlyProperty(typeof(FieldDefinition), "Placeholder", typeof(string), nullable: true);
		AssertReadOnlyProperty(typeof(FieldDefinition), "Default", typeof(string), nullable: true);
		Assert.True(typeof(AtEndBehavior).IsEnum);
		Assert.Equal(["Emit", "Discard"], Enum.GetNames<AtEndBehavior>());
		Assert.True(typeof(IExtractor).IsInterface);
		AssertProperty(typeof(IExtractor), "FieldNames", typeof(IReadOnlyList<string>));
		AssertExtractMethods(typeof(IExtractor));

		AssertSealedClass(typeof(TemplateParseResult));
		AssertReadOnlyProperty(typeof(TemplateParseResult), "Succeeded", typeof(bool));
		AssertReadOnlyProperty(typeof(TemplateParseResult), "Template", typeof(TextExtractTemplate), nullable: true);
		AssertReadOnlyProperty(typeof(TemplateParseResult), "Diagnostics", typeof(IReadOnlyList<Diagnostic>));

		AssertSealedClass(typeof(TemplateException));
		Assert.True(typeof(Exception).IsAssignableFrom(typeof(TemplateException)));
		Assert.NotNull(typeof(TemplateException).GetConstructor(Type.EmptyTypes));
		Assert.NotNull(typeof(TemplateException).GetConstructor([typeof(string)]));
		Assert.NotNull(typeof(TemplateException).GetConstructor([typeof(string), typeof(Exception)]));
		Assert.NotNull(typeof(TemplateException).GetConstructor([typeof(IReadOnlyList<Diagnostic>)]));
		AssertReadOnlyProperty(typeof(TemplateException), "Diagnostics", typeof(IReadOnlyList<Diagnostic>));

		AssertSealedClass(typeof(TextExtractTemplate));
		Assert.False(IsRecordClass(typeof(TextExtractTemplate)), "TextExtractTemplate must be a class, not a record.");
		Assert.True(typeof(IExtractor).IsAssignableFrom(typeof(TextExtractTemplate)));
		AssertMethod(typeof(TextExtractTemplate), "Parse", typeof(TemplateParseResult), false, typeof(string), typeof(TemplateOptions));
		AssertMethod(typeof(TextExtractTemplate), "ParseOrThrow", typeof(TextExtractTemplate), false, typeof(string), typeof(TemplateOptions));
		AssertParameter(Method(typeof(TextExtractTemplate), "Parse", typeof(string), typeof(TemplateOptions)), "options", true, true);
		AssertParameter(Method(typeof(TextExtractTemplate), "ParseOrThrow", typeof(string), typeof(TemplateOptions)), "options", true, true);
		AssertReadOnlyProperty(typeof(TextExtractTemplate), "Fields", typeof(IReadOnlyList<FieldDefinition>));
		AssertReadOnlyProperty(typeof(TextExtractTemplate), "FieldNames", typeof(IReadOnlyList<string>));
		AssertReadOnlyProperty(typeof(TextExtractTemplate), "KeyFieldNames", typeof(IReadOnlyList<string>));
		AssertReadOnlyProperty(typeof(TextExtractTemplate), "StateNames", typeof(IReadOnlyList<string>));
		AssertReadOnlyProperty(typeof(TextExtractTemplate), "AtEnd", typeof(AtEndBehavior));
		AssertReadOnlyProperty(typeof(TextExtractTemplate), "RuleCount", typeof(int));
		AssertReadOnlyProperty(typeof(TextExtractTemplate), "BacktrackingRuleCount", typeof(int));
		AssertExtractMethods(typeof(TextExtractTemplate));
	}

	/// <summary>The template set and its result have the members of section 8.6.</summary>
	[Fact]
	public void TemplateSet_HasTheShapeOfSection86()
	{
		// Act & Assert
		AssertSealedClass(typeof(TemplateSetResult));
		AssertReadOnlyProperty(typeof(TemplateSetResult), "Succeeded", typeof(bool));
		AssertReadOnlyProperty(typeof(TemplateSetResult), "Set", typeof(TemplateSet), nullable: true);
		AssertReadOnlyProperty(typeof(TemplateSetResult), "Diagnostics", typeof(IReadOnlyList<Diagnostic>));

		AssertSealedClass(typeof(TemplateSet));
		Assert.False(IsRecordClass(typeof(TemplateSet)), "TemplateSet must be a class, not a record.");
		Assert.True(typeof(IExtractor).IsAssignableFrom(typeof(TemplateSet)));
		AssertMethod(typeof(TemplateSet), "Create", typeof(TemplateSetResult), false, typeof(string), typeof(IReadOnlyList<TextExtractTemplate>), typeof(IReadOnlyList<string>));
		MethodInfo create = Method(typeof(TemplateSet), "Create", typeof(string), typeof(IReadOnlyList<TextExtractTemplate>), typeof(IReadOnlyList<string>));
		AssertParameter(create, "name", false, false);
		AssertParameter(create, "templates", false, false);
		AssertParameter(create, "templateNames", true, true);
		AssertReadOnlyProperty(typeof(TemplateSet), "Name", typeof(string));
		AssertReadOnlyProperty(typeof(TemplateSet), "Templates", typeof(IReadOnlyList<TextExtractTemplate>));
		AssertReadOnlyProperty(typeof(TemplateSet), "FieldNames", typeof(IReadOnlyList<string>));
		AssertExtractMethods(typeof(TemplateSet));
	}

	/// <summary>
	/// A column is described by a sealed record with the given members; the template and the set give a read-only list of them, and
	/// the interface does not, so that an implementer of it owes no column.
	/// </summary>
	[Fact]
	public void Columns_HaveTheShapeOfTheirContract()
	{
		// Act & Assert
		AssertSealedRecord(typeof(ColumnDefinition));
		AssertPositional(
			typeof(ColumnDefinition),
			("Name", typeof(string)),
			("Type", typeof(FieldType)),
			("IsList", typeof(bool)),
			("IsKey", typeof(bool)),
			("IsRequired", typeof(bool)),
			("TemplateIndex", typeof(int)));
		AssertProperty(typeof(ColumnDefinition), "Name", typeof(string));
		AssertReadOnlyProperty(typeof(TextExtractTemplate), "Columns", typeof(IReadOnlyList<ColumnDefinition>));
		AssertReadOnlyProperty(typeof(TemplateSet), "Columns", typeof(IReadOnlyList<ColumnDefinition>));
		Assert.Null(typeof(IExtractor).GetProperty("Columns"));
	}

	/// <summary>A template and a set can be prepared; the interface asks no implementer for it.</summary>
	[Fact]
	public void Prepare_HasTheShapeOfItsContract()
	{
		// Act & Assert
		AssertMethod(typeof(TextExtractTemplate), "Prepare", typeof(void), false, typeof(CancellationToken));
		AssertMethod(typeof(TemplateSet), "Prepare", typeof(void), false, typeof(CancellationToken));
		AssertParameter(Method(typeof(TextExtractTemplate), "Prepare", typeof(CancellationToken)), "cancellationToken", false, true);
		AssertParameter(Method(typeof(TemplateSet), "Prepare", typeof(CancellationToken)), "cancellationToken", false, true);
		Assert.Null(typeof(IExtractor).GetMethod("Prepare"));
	}

	/// <summary>The catalog, its entries and the library have the members of section 8.7.</summary>
	[Fact]
	public void CatalogAndLibrary_HaveTheShapeOfSection87()
	{
		// Act & Assert
		AssertSealedClass(typeof(CatalogEntry));
		AssertReadOnlyProperty(typeof(CatalogEntry), "Position", typeof(int));
		AssertReadOnlyProperty(typeof(CatalogEntry), "Line", typeof(int));
		AssertReadOnlyProperty(typeof(CatalogEntry), "PlatformPattern", typeof(string));
		AssertReadOnlyProperty(typeof(CatalogEntry), "CommandPattern", typeof(string));
		AssertReadOnlyProperty(typeof(CatalogEntry), "TemplateNames", typeof(IReadOnlyList<string>));
		AssertMethod(typeof(CatalogEntry), "IsMatch", typeof(bool), false, typeof(string), typeof(string));

		AssertSealedClass(typeof(CatalogParseResult));
		AssertReadOnlyProperty(typeof(CatalogParseResult), "Succeeded", typeof(bool));
		AssertReadOnlyProperty(typeof(CatalogParseResult), "Catalog", typeof(TemplateCatalog), nullable: true);
		AssertReadOnlyProperty(typeof(CatalogParseResult), "Diagnostics", typeof(IReadOnlyList<Diagnostic>));

		AssertSealedClass(typeof(TemplateCatalog));
		Assert.False(IsRecordClass(typeof(TemplateCatalog)), "TemplateCatalog must be a class, not a record.");
		AssertMethod(typeof(TemplateCatalog), "Parse", typeof(CatalogParseResult), false, typeof(string), typeof(CatalogOptions));
		AssertParameter(Method(typeof(TemplateCatalog), "Parse", typeof(string), typeof(CatalogOptions)), "options", true, true);
		AssertReadOnlyProperty(typeof(TemplateCatalog), "Entries", typeof(IReadOnlyList<CatalogEntry>));
		AssertMethod(typeof(TemplateCatalog), "Find", typeof(CatalogEntry), true, typeof(string), typeof(string));

		AssertSealedClass(typeof(LibraryLookup));
		AssertReadOnlyProperty(typeof(LibraryLookup), "Succeeded", typeof(bool));
		AssertReadOnlyProperty(typeof(LibraryLookup), "Entry", typeof(CatalogEntry));
		AssertReadOnlyProperty(typeof(LibraryLookup), "Set", typeof(TemplateSet), nullable: true);
		AssertReadOnlyProperty(typeof(LibraryLookup), "Diagnostics", typeof(IReadOnlyList<Diagnostic>));

		AssertSealedClass(typeof(TemplateLibrary));
		Assert.False(IsRecordClass(typeof(TemplateLibrary)), "TemplateLibrary must be a class, not a record.");
		ConstructorInfo constructor = typeof(TemplateLibrary).GetConstructor([typeof(TemplateCatalog), typeof(Func<string, string?>), typeof(TemplateOptions)])!;
		Assert.NotNull(constructor);
		AssertParameter(constructor, "catalog", false, false);
		AssertParameter(constructor, "templateSource", false, false);
		AssertParameter(constructor, "options", true, true);
		AssertReadOnlyProperty(typeof(TemplateLibrary), "Catalog", typeof(TemplateCatalog));
		AssertMethod(typeof(TemplateLibrary), "Find", typeof(LibraryLookup), true, typeof(string), typeof(string));
		AssertMethod(typeof(TemplateLibrary), "GetTemplate", typeof(TemplateParseResult), false, typeof(string));
	}

	/// <summary>The result types annotate <c>Succeeded</c> with <c>MemberNotNullWhen(true, ...)</c> for their nullable member (section 8.1).</summary>
	/// <param name="resultType">The name of the result type.</param>
	/// <param name="member">The nullable member.</param>
	[Theory]
	[InlineData(nameof(TemplateParseResult), "Template")]
	[InlineData(nameof(TemplateSetResult), "Set")]
	[InlineData(nameof(CatalogParseResult), "Catalog")]
	public void ResultTypes_SucceededIsAnnotatedWithTheNullableMember(string resultType, string member)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(resultType);
		Type type = ENGINE_TYPES.Single(candidate => candidate.Name == resultType);

		// Act
		MemberNotNullWhenAttribute? attribute = Property(type, "Succeeded").GetCustomAttributes<MemberNotNullWhenAttribute>().FirstOrDefault();

		// Assert
		Assert.NotNull(attribute);
		Assert.True(attribute.ReturnValue);
		Assert.Contains(member, attribute.Members);
	}

	/// <summary>The classes that the specification says are never records are classes with reference equality.</summary>
	/// <param name="typeName">The name of the type.</param>
	[Theory]
	[InlineData(nameof(TextExtractTemplate))]
	[InlineData(nameof(TemplateSet))]
	[InlineData(nameof(TemplateCatalog))]
	[InlineData(nameof(TemplateLibrary))]
	[InlineData(nameof(ExtractRecord))]
	public void Classes_AreNotRecords(string typeName)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(typeName);
		Type type = ENGINE_TYPES.Single(candidate => candidate.Name == typeName);

		// Assert
		Assert.False(IsRecordClass(type), typeName + " is a record.");
		Assert.Null(type.GetProperty("EqualityContract", BindingFlags.NonPublic | BindingFlags.Instance));
	}
}
