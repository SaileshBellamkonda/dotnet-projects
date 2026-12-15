// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Reflection;

using GoldBull.NetTiller.Core.Drivers;

namespace GoldBull.NetTiller.Drivers;

/// <summary>
/// Reads the built-in patterns out of the built NetTiller assemblies, so that the benchmarks follow the code.
/// </summary>
/// <remarks>
/// Three sources: the <see cref="GeneratedRegexAttribute"/> methods, the pattern members of the objects that static fields hold (descriptors, rules, profiles), and the pattern constants
/// that no object holds. <c>DeviceDriver.DefaultErrorPattern</c> adds the error expressions that a driver composes from its descriptor.
/// </remarks>
internal static class BuiltInPatterns
{
	private const BindingFlags STATICS = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private const BindingFlags INSTANCE = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

	private static readonly string[] _assemblies =
	[
		"GoldBull.NetTiller.Core", "GoldBull.NetTiller.Profiles", "GoldBull.NetTiller.Protocol.Ssh", "GoldBull.NetTiller.Workflow",
		"GoldBull.NetTiller.Drivers.Arista", "GoldBull.NetTiller.Drivers.Cisco", "GoldBull.NetTiller.Drivers.Fortinet", "GoldBull.NetTiller.Drivers.Frr",
		"GoldBull.NetTiller.Drivers.Huawei", "GoldBull.NetTiller.Drivers.Juniper", "GoldBull.NetTiller.Drivers.Linux", "GoldBull.NetTiller.Drivers.MikroTik",
		"GoldBull.NetTiller.Drivers.Nokia", "GoldBull.NetTiller.Drivers.PaloAlto", "GoldBull.NetTiller.Drivers.Vyos",
	];

	/// <summary>Gets every distinct built-in expression.</summary>
	/// <value>One entry per pattern and options, in the order of discovery.</value>
	public static IReadOnlyList<PatternEntry> All { get; } = Collect();

	/// <summary>Gets the expressions that one static object holds, as a session of a platform reads them.</summary>
	/// <param name="assembly">The assembly of the type.</param>
	/// <param name="type">The full name of the type.</param>
	/// <param name="property">The static property that holds the object.</param>
	/// <returns>One entry per pattern and options.</returns>
	public static IReadOnlyList<PatternEntry> Of(Assembly assembly, string type, string property)
	{
		Dictionary<(string, RegexOptions), PatternEntry> found = [];
		object root = assembly.GetType(type, throwOnError: true)!.GetProperty(property, STATICS)!.GetValue(null)!;
		Walk(root, property, property, RegexOptions.None, new HashSet<object>(ReferenceEqualityComparer.Instance), (name, pattern, options) =>
		{
			options = (options | RegexOptions.CultureInvariant) & ~(RegexOptions.NonBacktracking | RegexOptions.Compiled);
			PatternEntry entry = new(name, pattern, options);
			if (All.Any(known => known.Key == entry.Key))
			{
				found[entry.Key] = entry;
			}
		});
		return [.. found.Values];
	}

	/// <summary>Gets the redaction rules of the core: their gate words and their expressions as text.</summary>
	/// <returns>The rules that always apply, in application order.</returns>
	public static IEnumerable<(string[] Gates, string Pattern, RegexOptions Options)> RedactionRules()
	{
		Type rules = Assembly.Load("GoldBull.NetTiller.Core").GetType("GoldBull.NetTiller.Core.Configuration.BuiltInRedactionRules", throwOnError: true)!;
		foreach (object rule in (IEnumerable)rules.GetProperty("All", STATICS)!.GetValue(null)!)
		{
			Regex regex = (Regex)rule.GetType().GetProperty("Regex")!.GetValue(rule)!;
			yield return ([.. (IReadOnlyList<string>)rule.GetType().GetProperty("Gates")!.GetValue(rule)!], regex.ToString(), regex.Options);
		}
	}

	private static List<PatternEntry> Collect()
	{
		List<PatternEntry> found = [];
		HashSet<(string, RegexOptions)> keys = [];
		HashSet<string> texts = new(StringComparer.Ordinal);
		HashSet<object> visited = new(ReferenceEqualityComparer.Instance);
		List<Type> types = [.. _assemblies.SelectMany(static name => Assembly.Load(name).GetTypes()).Where(static type => !type.ContainsGenericParameters)];

		void Add(string name, string pattern, RegexOptions options)
		{
			options = (options | RegexOptions.CultureInvariant) & ~(RegexOptions.NonBacktracking | RegexOptions.Compiled);
			if (pattern.Length > 0 && keys.Add((pattern, options)))
			{
				texts.Add(pattern);
				found.Add(new PatternEntry(name, pattern, options));
			}
		}

		foreach (Type type in types)
		{
			foreach (MethodInfo method in type.GetMethods(STATICS))
			{
				if (method.GetCustomAttribute<GeneratedRegexAttribute>() is { } attribute)
				{
					Add($"{type.Name}.{method.Name}", attribute.Pattern, attribute.Options);
				}
			}
		}

		foreach (Type type in types)
		{
			// Compiler-made types hold delegate caches and the generated expressions, not patterns.
			if (type.Name.Contains('<', StringComparison.Ordinal))
			{
				continue;
			}

			foreach (FieldInfo field in type.GetFields(STATICS).Where(static field => !field.IsLiteral))
			{
				Walk(TryRead(() => field.GetValue(null)), $"{type.Name}.{field.Name}", field.Name, RegexOptions.None, visited, Add);
			}

			foreach (PropertyInfo property in type.GetProperties(STATICS).Where(static property => property.GetIndexParameters().Length == 0))
			{
				Walk(TryRead(() => property.GetValue(null)), $"{type.Name}.{property.Name}", property.Name, RegexOptions.None, visited, Add);
			}
		}

		foreach (Type type in types.Where(static type => !type.IsAbstract && type.IsSubclassOf(typeof(DeviceDriver)) && type.GetConstructor(INSTANCE, Type.EmptyTypes) is not null))
		{
			DeviceDriver driver = (DeviceDriver)Activator.CreateInstance(type, nonPublic: true)!;
			Add($"{type.Name}.DefaultErrorPattern", driver.DefaultErrorPattern, RegexOptions.Multiline);
		}

		foreach (Type type in types)
		{
			foreach (FieldInfo field in type.GetFields(STATICS).Where(static field => field.IsLiteral && field.FieldType == typeof(string)))
			{
				if (field.Name.EndsWith("PATTERN", StringComparison.Ordinal) && field.GetRawConstantValue() is string value && !texts.Contains(value))
				{
					Add($"{type.Name}.{field.Name}", value, RegexOptions.None);
				}
			}
		}

		return found;
	}

	private static object? TryRead(Func<object?> read)
	{
		try
		{
			return read();
		}
		catch (TargetInvocationException)
		{
			return null;
		}
	}

	private static bool IsPatternMember(string name) =>
		name.EndsWith("Pattern", StringComparison.OrdinalIgnoreCase) || name.EndsWith("Patterns", StringComparison.OrdinalIgnoreCase)
		|| name.EndsWith("Expect", StringComparison.Ordinal) || name is "BasePromptStrip" or "BasePromptLead";

	private static void Walk(object? value, string path, string member, RegexOptions options, HashSet<object> visited, Action<string, string, RegexOptions> add)
	{
		switch (value)
		{
			case null:
				return;
			case Regex regex:
				add(path, regex.ToString(), regex.Options);
				return;
			case string text:
				if (IsPatternMember(member))
				{
					add(path, text, options);
				}

				return;
			case IDictionary map:
				foreach (object? item in map.Values)
				{
					Walk(item, path, member, options, visited, add);
				}

				return;
			case IEnumerable sequence:
				foreach (object? item in sequence)
				{
					Walk(item, path, member, options, visited, add);
				}

				return;
			default:
				break;
		}

		Type type = value.GetType();
		if (type.Assembly.GetName().Name?.StartsWith("GoldBull.", StringComparison.Ordinal) != true || type.IsEnum || !visited.Add(value))
		{
			return;
		}

		PropertyInfo[] properties = [.. type.GetProperties(INSTANCE).Where(static property => property.GetIndexParameters().Length == 0)];
		foreach (PropertyInfo property in properties)
		{
			Walk(TryRead(() => property.GetValue(value)), $"{type.Name}.{property.Name}", property.Name, OptionsOf(value, type, property.Name, properties), visited, add);
		}
	}

	// The options a use site applies to a member: what the engine or the planner fixes, else the options member beside the pattern.
	private static RegexOptions OptionsOf(object owner, Type type, string member, PropertyInfo[] properties)
	{
		if (type.Name.Contains("PortStateProfile", StringComparison.Ordinal))
		{
			return RegexOptions.Multiline;
		}

		if (type.Name.Contains("DialogLogin", StringComparison.Ordinal))
		{
			return RegexOptions.IgnoreCase;
		}

		PropertyInfo? beside = Array.Find(properties, property => property.PropertyType == typeof(RegexOptions)
			&& (property.Name == member + "Options" || property.Name == member.Replace("Pattern", string.Empty, StringComparison.Ordinal) + "Options"))
			?? Array.Find(properties, static property => property.PropertyType == typeof(RegexOptions) && property.Name is "Options" or "PatternOptions");

		RegexOptions options = beside is null ? RegexOptions.None : (RegexOptions)beside.GetValue(owner)!;
		return type.Name == "ErrorPattern" ? options | RegexOptions.Multiline : options;
	}
}
