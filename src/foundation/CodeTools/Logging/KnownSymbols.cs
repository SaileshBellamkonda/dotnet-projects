// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using Microsoft.CodeAnalysis.Operations;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// The framework types the generator recognizes in a compilation.
/// </summary>
internal sealed class KnownSymbols
{
	private static readonly ConditionalWeakTable<Compilation, SymbolLookup> _lookups = new();

	private readonly Compilation _compilation;

	private KnownSymbols(
		Compilation compilation,
		INamedTypeSymbol logger,
		INamedTypeSymbol logLevel,
		INamedTypeSymbol exception,
		INamedTypeSymbol cultureInfo,
		INamedTypeSymbol enumerable,
		INamedTypeSymbol? redactorProvider,
		INamedTypeSymbol? dataClassificationAttribute,
		bool hasInterpolatedStringHandler)
	{
		_compilation = compilation;
		Logger = logger;
		LogLevel = logLevel;
		Exception = exception;
		CultureInfo = cultureInfo;
		Enumerable = enumerable;
		RedactorProvider = redactorProvider;
		DataClassificationAttribute = dataClassificationAttribute;
		HasInterpolatedStringHandler = hasInterpolatedStringHandler;
	}

	public INamedTypeSymbol Logger { get; }

	public INamedTypeSymbol LogLevel { get; }

	public INamedTypeSymbol Exception { get; }

	public INamedTypeSymbol CultureInfo { get; }

	public INamedTypeSymbol Enumerable { get; }

	public INamedTypeSymbol? RedactorProvider { get; }

	public INamedTypeSymbol? DataClassificationAttribute { get; }

	public bool HasInterpolatedStringHandler { get; }

	/// <summary>
	/// Looks the types up in a compilation, once: every logging method of a compilation shares the result, and it lives exactly as long as
	/// the compilation does.
	/// </summary>
	/// <param name="compilation">The compilation.</param>
	/// <returns>The symbols, or the name of the type that is missing or ambiguous, and the language version of the compilation.</returns>
	public static SymbolLookup Lookup(Compilation compilation)
		=> _lookups.GetValue(compilation, static candidate => Resolve(candidate));

	private static SymbolLookup Resolve(Compilation compilation)
	{
		LanguageVersion languageVersion = compilation is CSharpCompilation csharp ? csharp.LanguageVersion.MapSpecifiedToEffectiveVersion() : LanguageVersion.Default;

		INamedTypeSymbol? logger = GetBestType(compilation, "Microsoft.Extensions.Logging.ILogger");
		INamedTypeSymbol? logLevel = GetBestType(compilation, "Microsoft.Extensions.Logging.LogLevel");
		INamedTypeSymbol? exception = GetBestType(compilation, "System.Exception");
		INamedTypeSymbol? cultureInfo = GetBestType(compilation, "System.Globalization.CultureInfo");
		INamedTypeSymbol enumerable = compilation.GetSpecialType(SpecialType.System_Collections_IEnumerable);

		string? missing = logger is null ? "Microsoft.Extensions.Logging.ILogger"
			: logLevel is null ? "Microsoft.Extensions.Logging.LogLevel"
			: exception is null ? "System.Exception"
			: cultureInfo is null ? "System.Globalization.CultureInfo"
			: enumerable.TypeKind == TypeKind.Error ? "System.Collections.IEnumerable"
			: null;

		if (missing is not null)
		{
			return new SymbolLookup(null, missing, languageVersion);
		}

		KnownSymbols symbols = new(
			compilation,
			logger!,
			logLevel!,
			exception!,
			cultureInfo!,
			enumerable,
			GetBestType(compilation, "Microsoft.Extensions.Compliance.Redaction.IRedactorProvider"),
			GetBestType(compilation, "Microsoft.Extensions.Compliance.Classification.DataClassificationAttribute"),
			GetBestType(compilation, "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler") is not null);

		return new SymbolLookup(symbols, null, languageVersion);
	}

	/// <summary>
	/// Finds a type by its metadata name, also when two referenced assemblies declare it: the one declared in the compilation itself wins,
	/// and otherwise the only one the compilation can access. <see cref="Compilation.GetTypeByMetadataName(string)"/> alone answers
	/// <see langword="null"/> in those cases, which would read as "the type is not there".
	/// </summary>
	private static INamedTypeSymbol? GetBestType(Compilation compilation, string metadataName)
	{
		INamedTypeSymbol? unique = compilation.GetTypeByMetadataName(metadataName);

		if (unique is not null)
		{
			return unique;
		}

		INamedTypeSymbol? own = compilation.Assembly.GetTypeByMetadataName(metadataName);

		if (own is not null)
		{
			return own;
		}

		INamedTypeSymbol? found = null;

		foreach (IAssemblySymbol assembly in compilation.SourceModule.ReferencedAssemblySymbols)
		{
			INamedTypeSymbol? candidate = assembly.GetTypeByMetadataName(metadataName);

			if (candidate is null || !compilation.IsSymbolAccessibleWithin(candidate, compilation.Assembly))
			{
				continue;
			}

			if (found is not null)
			{
				return null;
			}

			found = candidate;
		}

		return found;
	}

	public bool IsLogger(ITypeSymbol type) => ConvertsByReference(type, Logger);

	public bool IsRedactorProvider(ITypeSymbol type) => RedactorProvider is not null && ConvertsByReference(type, RedactorProvider);

	public bool IsException(ITypeSymbol type)
	{
		for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
		{
			if (SymbolEqualityComparer.Default.Equals(current, Exception))
			{
				return true;
			}
		}

		return false;
	}

	public bool IsEnumerable(ITypeSymbol type)
	{
		if (type.SpecialType == SpecialType.System_String)
		{
			return false;
		}

		return SymbolEqualityComparer.Default.Equals(type, Enumerable) || type.AllInterfaces.Any(contract => SymbolEqualityComparer.Default.Equals(contract, Enumerable));
	}

	public bool IsClassificationAttribute(INamedTypeSymbol attributeClass)
	{
		if (DataClassificationAttribute is null)
		{
			return false;
		}

		for (INamedTypeSymbol? current = attributeClass; current is not null; current = current.BaseType)
		{
			if (SymbolEqualityComparer.Default.Equals(current, DataClassificationAttribute))
			{
				return true;
			}
		}

		return false;
	}

	private bool ConvertsByReference(ITypeSymbol source, INamedTypeSymbol target)
	{
		CommonConversion conversion = _compilation.ClassifyCommonConversion(source, target);

		return conversion.IsIdentity || (conversion.IsImplicit && conversion.IsReference);
	}
}

/// <summary>
/// What looking the framework types up in a compilation found.
/// </summary>
/// <param name="Symbols">The symbols, or <see langword="null"/> when a required type is missing.</param>
/// <param name="MissingType">The metadata name of the first required type that is missing or declared more than once; <see langword="null"/> when <paramref name="Symbols"/> is set.</param>
/// <param name="LanguageVersion">The C# language version the compilation is parsed with.</param>
internal sealed record SymbolLookup(KnownSymbols? Symbols, string? MissingType, LanguageVersion LanguageVersion);
