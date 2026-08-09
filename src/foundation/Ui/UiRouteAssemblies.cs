// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Reflection.Emit;
using System.Text;

using Microsoft.AspNetCore.Components;

namespace GoldBull.Ui;

/// <summary>
/// Builds, when an application starts, an assembly of routable classes for pages whose addresses are only known then.
/// </summary>
/// <remarks>
/// <para>
/// A Blazor route is a <c>[Route]</c> attribute, which takes a compile-time constant, and the router offers no hook to move
/// it. A module whose pages follow a configured path therefore declares no route on the pages: it describes them with
/// <see cref="UiPageRoute"/> and hands the assembly built here to <see cref="UiModule"/>, which the router then searches
/// like any other.
/// </para>
/// <para>
/// For every page the assembly holds a public sealed class <c>&lt;PageName&gt;Route</c> that derives from the page, repeats
/// one <c>[Route]</c> per template (the attribute is not inherited) and calls the parameterless constructor of the page.
/// <c>[Authorize]</c> and the other attributes of the page are not copied: the framework reads them with inheritance.
/// </para>
/// <para>
/// The name of the assembly is the prefix and 16 hexadecimal characters of a hash of the pages and their templates, so the
/// same description always gives the same assembly, once per process, and two descriptions that differ in any template
/// never share a name. The assembly is written in memory and loaded; it needs a runtime that can emit code, which a
/// WebAssembly browser is expected to be but a trimmed or ahead-of-time compiled one may not be.
/// </para>
/// </remarks>
public static class UiRouteAssemblies
{
	private const char FIELD_SEPARATOR = '\0';
	private const char PAGE_SEPARATOR = '\u0001';

	private static readonly ConstructorInfo _routeConstructor = typeof(RouteAttribute).GetConstructor([typeof(string)])
		?? throw new InvalidOperationException("RouteAttribute has no constructor that takes a template.");

	private static readonly ConcurrentDictionary<string, Lazy<Assembly>> _assemblies = new(StringComparer.Ordinal);

	/// <summary>
	/// Builds the assembly of routable classes for some pages, or returns the one already built for the same pages and templates.
	/// </summary>
	/// <param name="assemblyNamePrefix">The start of the assembly name and the namespace of the classes; the hash is appended to the name.</param>
	/// <param name="pages">The pages and their templates. Their order does not matter.</param>
	/// <returns>The assembly; the same instance for the same prefix, pages and templates.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="pages"/> is <see langword="null"/> or holds a <see langword="null"/> entry.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="assemblyNamePrefix"/> is empty, <paramref name="pages"/> is empty, a page is named twice, a page is abstract,
	/// sealed, generic, not public, not a component or without a public parameterless constructor, or a page has no template or one
	/// that does not start with <c>/</c>.
	/// </exception>
	[RequiresDynamicCode("Emits an assembly at run time.")]
	[RequiresUnreferencedCode("The generated classes derive from pages that the trimmer cannot see being used.")]
	public static Assembly Build(string assemblyNamePrefix, IEnumerable<UiPageRoute> pages)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(assemblyNamePrefix);
		ArgumentNullException.ThrowIfNull(pages);

		UiPageRoute[] ordered = [.. pages];

		if (ordered.Length == 0)
		{
			throw new ArgumentException("At least one page is needed.", nameof(pages));
		}

		foreach (UiPageRoute page in ordered)
		{
			ArgumentNullException.ThrowIfNull(page, nameof(pages));
			Validate(page);
		}

		Array.Sort(ordered, static (left, right) => string.CompareOrdinal(left.Page.FullName, right.Page.FullName));
		RejectDuplicates(ordered);

		string name = $"{assemblyNamePrefix}.{Hash(ordered):x16}";

		return _assemblies.GetOrAdd(
			name,
			static (key, state) => new Lazy<Assembly>(() => Emit(key, state.Prefix, state.Pages), LazyThreadSafetyMode.ExecutionAndPublication),
			(Prefix: assemblyNamePrefix, Pages: ordered)).Value;
	}

	private static void Validate(UiPageRoute route)
	{
		Type page = route.Page;

		if (!typeof(Microsoft.AspNetCore.Components.IComponent).IsAssignableFrom(page))
		{
			throw new ArgumentException($"{page} is not a component.", nameof(route));
		}

		if (page.IsAbstract || page.IsSealed || page.IsGenericType || !page.IsVisible || !page.IsClass)
		{
			throw new ArgumentException($"{page} must be a public class that is neither abstract, sealed nor generic.", nameof(route));
		}

		if (page.GetConstructor(Type.EmptyTypes) is null)
		{
			throw new ArgumentException($"{page} has no public parameterless constructor.", nameof(route));
		}

		if (route.Templates.Count == 0)
		{
			throw new ArgumentException($"{page} has no route template.", nameof(route));
		}

		foreach (string template in route.Templates)
		{
			if (template is null || !template.StartsWith('/'))
			{
				throw new ArgumentException($"The route template '{template}' of {page} must start with '/'.", nameof(route));
			}
		}
	}

	private static void RejectDuplicates(UiPageRoute[] ordered)
	{
		HashSet<string> names = new(StringComparer.Ordinal);

		foreach (UiPageRoute route in ordered)
		{
			if (!names.Add(route.Page.Name))
			{
				throw new ArgumentException($"Two pages are named {route.Page.Name}; the generated classes would clash.", nameof(ordered));
			}
		}
	}

	/// <summary>
	/// Hashes the pages and templates with FNV-1a over UTF-8: it needs no cryptography, so nothing about the runtime can stop it.
	/// </summary>
	private static ulong Hash(UiPageRoute[] ordered)
	{
		StringBuilder text = new();

		foreach (UiPageRoute route in ordered)
		{
			text.Append(route.Page.AssemblyQualifiedName).Append(FIELD_SEPARATOR);

			foreach (string template in route.Templates.Order(StringComparer.Ordinal))
			{
				text.Append(template).Append(FIELD_SEPARATOR);
			}

			text.Append(PAGE_SEPARATOR);
		}

		ulong hash = 14695981039346656037UL;

		foreach (byte value in Encoding.UTF8.GetBytes(text.ToString()))
		{
			hash = unchecked((hash ^ value) * 1099511628211UL);
		}

		return hash;
	}

	[RequiresDynamicCode("Emits an assembly at run time.")]
	[RequiresUnreferencedCode("The generated classes derive from pages that the trimmer cannot see being used.")]
	private static Assembly Emit(string name, string prefix, UiPageRoute[] pages)
	{
		// A run-only AssemblyBuilder cannot be searched for its types, which a router does; a persisted one is saved and loaded.
		PersistedAssemblyBuilder assembly = new(new AssemblyName { Name = name }, typeof(object).Assembly);
		ModuleBuilder module = assembly.DefineDynamicModule(name);

		foreach (UiPageRoute route in pages)
		{
			Type page = route.Page;
			TypeBuilder type = module.DefineType($"{prefix}.{page.Name}Route", TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class, page);
			ConstructorBuilder constructor = type.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, Type.EmptyTypes);
			ILGenerator il = constructor.GetILGenerator();
			il.Emit(OpCodes.Ldarg_0);
			il.Emit(OpCodes.Call, page.GetConstructor(Type.EmptyTypes)!);
			il.Emit(OpCodes.Ret);

			foreach (string template in route.Templates)
			{
				type.SetCustomAttribute(new CustomAttributeBuilder(_routeConstructor, [template]));
			}

			type.CreateType();
		}

		using MemoryStream stream = new();
		assembly.Save(stream);

		return Assembly.Load(stream.ToArray());
	}
}
