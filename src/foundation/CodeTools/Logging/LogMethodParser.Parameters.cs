// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.CodeTools.Logging;

internal sealed partial class LogMethodParser
{
	private bool ReadParameters(IMethodSymbol method, MethodDeclarationSyntax syntax, out List<LogParameterSpec> parameters, out bool isExtension)
	{
		parameters = [];
		isExtension = false;
		bool ok = true;
		bool loggerFound = false;
		bool exceptionFound = false;
		bool cultureFound = false;
		bool providerFound = false;
		bool levelFound = false;

		for (int i = 0; i < method.Parameters.Length; i++)
		{
			IParameterSymbol symbol = method.Parameters[i];
			ParameterSyntax? parameterSyntax = syntax.ParameterList.Parameters[i];
			Location location = symbol.Locations.FirstOrDefault() ?? Location.None;
			SyntaxTokenList modifiers = parameterSyntax.Modifiers;

			if (i == 0 && modifiers.Any(modifier => modifier.IsKind(SyntaxKind.ThisKeyword)))
			{
				isExtension = true;
			}

			bool isIn = modifiers.Any(modifier => modifier.IsKind(SyntaxKind.InKeyword));
			bool isRefReadonly = modifiers.Any(modifier => modifier.IsKind(SyntaxKind.RefKeyword)) && modifiers.Any(modifier => modifier.IsKind(SyntaxKind.ReadOnlyKeyword));
			bool isRef = symbol.RefKind == RefKind.Ref && !isRefReadonly;
			bool unsupported = symbol.RefKind == RefKind.Out
				|| modifiers.Any(modifier => modifier.IsKind(SyntaxKind.ParamsKeyword))
				|| symbol.ScopedKind != ScopedKind.None
				|| symbol.Type.IsRefLikeType
				|| CannotBeBoxed(symbol.Type);

			if (unsupported)
			{
				Report(DiagnosticDescriptors.UnsupportedParameter, location, method.Name, symbol.Name);
				ok = false;
				continue;
			}

			if (symbol.Name.StartsWith("_", StringComparison.Ordinal))
			{
				Report(DiagnosticDescriptors.InvalidParameterName, location, method.Name, symbol.Name);
				ok = false;
				continue;
			}

			ParameterKind kind = ParameterKind.Template;

			if (!loggerFound && _symbols.IsLogger(symbol.Type))
			{
				kind = ParameterKind.Logger;
				loggerFound = true;
			}
			else if (!providerFound && _symbols.IsRedactorProvider(symbol.Type))
			{
				kind = ParameterKind.RedactorProvider;
				providerFound = true;
			}
			else if (!exceptionFound && _symbols.IsException(symbol.Type))
			{
				kind = ParameterKind.Exception;
				exceptionFound = true;
			}
			else if (!levelFound && SymbolEqualityComparer.Default.Equals(symbol.Type, _symbols.LogLevel))
			{
				kind = ParameterKind.LogLevel;
				levelFound = true;
			}
			else if (!cultureFound && SymbolEqualityComparer.Default.Equals(symbol.Type, _symbols.CultureInfo))
			{
				kind = ParameterKind.Culture;
				cultureFound = true;
			}

			ClassificationSpec? classification = ReadClassification(method, symbol, kind, location, ref ok);
			string qualifier = isRefReadonly ? "ref readonly " : isRef ? "ref " : isIn ? "in " : string.Empty;

			parameters.Add(new LogParameterSpec(
				symbol.Name,
				SyntaxFacts.GetKeywordKind(symbol.Name) != SyntaxKind.None ? "@" + symbol.Name : symbol.Name,
				symbol.Type.ToDisplayString(_typeFormat),
				qualifier,
				kind,
				_symbols.IsEnumerable(symbol.Type),
				GetNullKind(symbol.Type),
				classification,
				LacksUsefulToString(symbol.Type),
				LocationInfo.From(location)));
		}

		return ok;
	}

	private ClassificationSpec? ReadClassification(IMethodSymbol method, IParameterSymbol parameter, ParameterKind kind, Location location, ref bool ok)
	{
		if (_symbols.DataClassificationAttribute is null)
		{
			return null;
		}

		List<AttributeData> classifications = [.. parameter.GetAttributes().Where(data => data.AttributeClass is not null && _symbols.IsClassificationAttribute(data.AttributeClass))];

		if (classifications.Count == 0)
		{
			return null;
		}

		if (classifications.Count > 1)
		{
			Report(DiagnosticDescriptors.UnsupportedClassificationAttribute, location, method.Name, parameter.Name, "more than one classification attribute is applied");
			ok = false;
			return null;
		}

		if (kind != ParameterKind.Template || _symbols.IsEnumerable(parameter.Type))
		{
			string description = kind != ParameterKind.Template ? DescribeKind(kind) : "collection";
			Report(DiagnosticDescriptors.UnsupportedClassifiedParameter, location, method.Name, parameter.Name, description);
			ok = false;
			return null;
		}

		AttributeData data = classifications[0];

		if (data.NamedArguments.Length > 0)
		{
			Report(DiagnosticDescriptors.UnsupportedClassificationAttribute, location, method.Name, parameter.Name, "named arguments are not supported");
			ok = false;
			return null;
		}

		List<string> arguments = [];

		foreach (TypedConstant argument in data.ConstructorArguments)
		{
			string? literal = RenderConstant(argument);

			if (literal is null)
			{
				Report(DiagnosticDescriptors.UnsupportedClassificationAttribute, location, method.Name, parameter.Name, "a constructor argument is not a simple constant");
				ok = false;
				return null;
			}

			arguments.Add(literal);
		}

		return new ClassificationSpec(data.AttributeClass!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), string.Join(", ", arguments));
	}

	private static string? RenderConstant(TypedConstant constant)
	{
		if (constant.Kind == TypedConstantKind.Primitive)
		{
			return constant.Value switch
			{
				null => "null",
				string text => SymbolDisplay.FormatLiteral(text, quote: true),
				bool flag => flag ? "true" : "false",
				char character => SymbolDisplay.FormatLiteral(character, quote: true),

				// A fractional constant must keep its type: 2.5 does not convert to float, and the default text of a double may drop digits.
				float single => float.IsNaN(single) || float.IsInfinity(single) ? null : single.ToString("G9", CultureInfo.InvariantCulture) + "F",
				double number => double.IsNaN(number) || double.IsInfinity(number) ? null : number.ToString("G17", CultureInfo.InvariantCulture),
				IFormattable number => Convert.ToString(number, CultureInfo.InvariantCulture),
				_ => null,
			};
		}

		if (constant.Kind == TypedConstantKind.Enum && constant.Type is not null)
		{
			string type = constant.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

			return $"({type}){Convert.ToString(constant.Value, CultureInfo.InvariantCulture)}";
		}

		return null;
	}
}
