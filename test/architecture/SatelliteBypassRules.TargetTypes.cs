// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

internal static partial class SatelliteBypassRules
{
	// The type that a target-typed creation creates, by simple name, as far as the syntax says, and whether the syntax says it at all: the declared type of the variable, field or property that it initializes, of the declared name that
	// it is assigned to (or, for a name that the file does not declare, the device target of a member that holds one elsewhere), the return type of the member whose value it is, or the element type of the collection that it fills.
	private static (bool Resolved, string? Type) TargetTypeOf(ImplicitObjectCreationExpressionSyntax creation, Dictionary<string, HashSet<string>> declared, FrozenSet<string> targetNames)
	{
		SyntaxNode position = ContextOf(creation);

		switch (position.Parent)
		{
			case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } }:
				return (true, SimpleNameOf(declaration.Type));
			case EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property }:
				return (true, SimpleNameOf(property.Type));
			case AssignmentExpressionSyntax assignment when assignment.Right == position && NameOf(assignment.Left) is { } name:
				return AssignedTypeOf(name, declared, targetNames);
			case ReturnStatementSyntax or ArrowExpressionClauseSyntax:
				return ReturnTypeOf(position);
			case ExpressionElementSyntax { Parent: CollectionExpressionSyntax collection }:
				return ElementTypeOf(DeclaredTypeOf(collection));
			case InitializerExpressionSyntax initializer when initializer.IsKind(SyntaxKind.ArrayInitializerExpression) || initializer.IsKind(SyntaxKind.CollectionInitializerExpression):
				return ElementTypeOf(InitializedTypeOf(initializer));
			default:
				return (false, null);
		}
	}

	// The type of the name that a creation is assigned to: the device target or the first concrete type that the file declares for it, the device target of a member of that name elsewhere in the product when the file declares none, and not resolved
	// when every declaration of the name is of unknown type (a var typed from something the syntax does not type, a loop, pattern or lambda variable): there is no type to judge the creation by.
	private static (bool Resolved, string? Type) AssignedTypeOf(string name, Dictionary<string, HashSet<string>> declared, FrozenSet<string> targetNames)
	{
		if (!declared.TryGetValue(name, out HashSet<string>? types))
		{
			return (true, targetNames.Contains(name) ? DEVICE_TARGET : null);
		}

		string? known = types.FirstOrDefault(_protectedTypes.Contains) ?? types.FirstOrDefault(static type => type is not (OTHER_TYPE or UNKNOWN_TYPE));

		return known is null && types.All(static type => type == UNKNOWN_TYPE) ? (false, null) : (true, known);
	}

	// The node that the type of the context applies to: the creation itself, or the parenthesis, conditional, coalesce or switch expression that it is an arm of.
	private static SyntaxNode ContextOf(SyntaxNode node)
	{
		while (true)
		{
			SyntaxNode? next = node.Parent switch
			{
				ParenthesizedExpressionSyntax parenthesized => parenthesized,
				ConditionalExpressionSyntax conditional when conditional.Condition != node => conditional,
				BinaryExpressionSyntax coalesce when coalesce.IsKind(SyntaxKind.CoalesceExpression) && coalesce.Right == node => coalesce,
				SwitchExpressionArmSyntax { Parent: SwitchExpressionSyntax expression } arm when arm.Expression == node => expression,
				_ => null,
			};

			if (next is null)
			{
				return node;
			}

			node = next;
		}
	}

	// The declared type that an expression is converted to when it is the initializer of a variable or a property; null in any other position.
	private static TypeSyntax? DeclaredTypeOf(SyntaxNode expression) => expression.Parent switch
	{
		EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } } => declaration.Type,
		EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Type,
		_ => null,
	};

	// The type of the collection that an initializer fills: the type written after new, or the declared type of the declaration that the initializer or its target-typed creation stands in.
	private static TypeSyntax? InitializedTypeOf(InitializerExpressionSyntax initializer) => initializer.Parent switch
	{
		ArrayCreationExpressionSyntax array => array.Type,
		ObjectCreationExpressionSyntax creation => creation.Type,
		ImplicitObjectCreationExpressionSyntax implicitCreation => DeclaredTypeOf(ContextOf(implicitCreation)),
		EqualsValueClauseSyntax => DeclaredTypeOf(initializer),
		_ => null,
	};

	// The element type of a collection type: the element of an array, the only type argument of a generic type; a collection with another shape has an element that is not one of the protected types.
	private static (bool Resolved, string? Type) ElementTypeOf(TypeSyntax? collection) => collection switch
	{
		null => (false, null),
		ArrayTypeSyntax array => (true, SimpleNameOf(array.ElementType)),
		NullableTypeSyntax nullable => ElementTypeOf(nullable.ElementType),
		QualifiedNameSyntax qualified => ElementTypeOf(qualified.Right),
		GenericNameSyntax { TypeArgumentList.Arguments: [var argument] } => (true, SimpleNameOf(argument)),
		_ => (true, null),
	};

	// The type of the value that the member around a node hands back, and whether the syntax says it: the return type of the method, local function or property, seen through a task when the method is asynchronous; a lambda, a
	// constructor or an accessor of another kind has no declared type and ends the search.
	private static (bool Resolved, string? Type) ReturnTypeOf(SyntaxNode node)
	{
		foreach (SyntaxNode ancestor in node.Ancestors())
		{
			switch (ancestor)
			{
				case MethodDeclarationSyntax method:
					return (true, method.Modifiers.Any(SyntaxKind.AsyncKeyword) ? TaskResultOf(method.ReturnType) ?? SimpleNameOf(method.ReturnType) : SimpleNameOf(method.ReturnType));
				case LocalFunctionStatementSyntax local:
					return (true, local.Modifiers.Any(SyntaxKind.AsyncKeyword) ? TaskResultOf(local.ReturnType) ?? SimpleNameOf(local.ReturnType) : SimpleNameOf(local.ReturnType));
				case PropertyDeclarationSyntax property:
					return (true, SimpleNameOf(property.Type));
				case AnonymousFunctionExpressionSyntax or BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax:
					return (false, null);
			}
		}

		return (false, null);
	}

	// The name of a task-like type's result: DeviceTarget for Task<DeviceTarget> and ValueTask<DeviceTarget>, otherwise null.
	private static string? TaskResultOf(TypeSyntax type) =>
		type is GenericNameSyntax { TypeArgumentList.Arguments: [var argument] } generic && _taskTypes.Contains(generic.Identifier.ValueText)
			? SimpleNameOf(argument)
			: null;

	// What the operand of a with expression is: a device target, another type, or not known. The operand is read through parentheses, a null-forgiving operator and await; a cast, a creation and a copy tell their own type, a name is
	// typed by the declarations of the file (a variable is typed from its initializer when it is a var) and, when the file declares no such name, by the member names that hold a device target anywhere in the product.
	private static Operand Classify(ExpressionSyntax expression, Dictionary<string, HashSet<string>> declared, FrozenSet<string> targetNames)
	{
		ExpressionSyntax operand = Unwrap(expression);

		switch (operand)
		{
			case CastExpressionSyntax cast:
				return SimpleNameOf(cast.Type) == DEVICE_TARGET ? Operand.Target : Operand.Other;
			case ObjectCreationExpressionSyntax creation:
				return SimpleNameOf(creation.Type) == DEVICE_TARGET ? Operand.Target : Operand.Other;
			case WithExpressionSyntax copy:
				return Classify(copy.Expression, declared, targetNames);
			case ThisExpressionSyntax:
				return Operand.Other;
		}

		if (NameOf(operand) is not { } name)
		{
			return Operand.Unknown;
		}

		if (!declared.TryGetValue(name, out HashSet<string>? types))
		{
			return targetNames.Contains(name) ? Operand.Target : Operand.Other;
		}

		// A name that the file declares with a device target type is one; with only unknown types it is unknown; any concrete type of the same name (the scopes of a file are not told apart) makes it another type.
		return types.Contains(DEVICE_TARGET) ? Operand.Target : types.Any(static type => type != UNKNOWN_TYPE) ? Operand.Other : Operand.Unknown;
	}

	// The declared types of the names of a file, by simple name: variables, fields, parameters, properties, foreach variables, pattern and out variables, and the return types of methods (the type of a call, seen through a task for an awaited call).
	// A var, a loop, pattern or out variable of type var and a lambda parameter has no declared type: it is typed from its initializer when it has one, and is otherwise of unknown type.
	private static Dictionary<string, HashSet<string>> DeclaredTypes(SyntaxNode root, FrozenSet<string> targetNames)
	{
		Dictionary<string, HashSet<string>> declared = new(StringComparer.Ordinal);

		void AddEntry(string name, string entry)
		{
			if (!declared.TryGetValue(name, out HashSet<string>? types))
			{
				types = new HashSet<string>(StringComparer.Ordinal);
				declared[name] = types;
			}

			types.Add(entry);
		}

		void Add(string name, TypeSyntax? type, ExpressionSyntax? initializer = null)
		{
			string? typeName = type is null ? null : SimpleNameOf(type);

			if (type is null || typeName == "var")
			{
				AddEntry(
					name,
					initializer is null
						? UNKNOWN_TYPE
						: Classify(initializer, declared, targetNames) switch
						{
							Operand.Target => DEVICE_TARGET,
							Operand.Unknown => UNKNOWN_TYPE,
							_ => OTHER_TYPE,
						});
			}
			else
			{
				AddEntry(name, typeName ?? OTHER_TYPE);
			}
		}

		// The variables of a deconstruction or of a var pattern, however deep, get the type of whatever is taken apart: not known.
		void AddUnknown(VariableDesignationSyntax designation)
		{
			foreach (SingleVariableDesignationSyntax single in designation.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>())
			{
				AddEntry(single.Identifier.ValueText, UNKNOWN_TYPE);
			}
		}

		foreach (SyntaxNode node in root.DescendantNodes())
		{
			switch (node)
			{
				case VariableDeclarationSyntax declaration:
					foreach (VariableDeclaratorSyntax variable in declaration.Variables)
					{
						Add(variable.Identifier.ValueText, declaration.Type, variable.Initializer?.Value);
					}

					break;
				case ParameterSyntax parameter:
					Add(parameter.Identifier.ValueText, parameter.Type);
					break;
				case PropertyDeclarationSyntax property:
					Add(property.Identifier.ValueText, property.Type);
					break;
				case MethodDeclarationSyntax method:
					if (TaskResultOf(method.ReturnType) is { } result)
					{
						AddEntry(method.Identifier.ValueText, result);
					}
					else
					{
						Add(method.Identifier.ValueText, method.ReturnType);
					}

					break;
				case ForEachStatementSyntax loop:
					Add(loop.Identifier.ValueText, loop.Type);
					break;
				case DeclarationPatternSyntax { Designation: SingleVariableDesignationSyntax designation } pattern:
					Add(designation.Identifier.ValueText, pattern.Type);
					break;
				case RecursivePatternSyntax { Designation: SingleVariableDesignationSyntax designation } pattern:
					Add(designation.Identifier.ValueText, pattern.Type);
					break;
				case VarPatternSyntax pattern:
					AddUnknown(pattern.Designation);
					break;
				case DeclarationExpressionSyntax { Designation: SingleVariableDesignationSyntax designation } expression:
					Add(designation.Identifier.ValueText, expression.Type);
					break;
				case DeclarationExpressionSyntax { Designation: ParenthesizedVariableDesignationSyntax designation }:
					AddUnknown(designation);
					break;
			}
		}

		return declared;
	}

	// The expression behind parentheses, a null-forgiving operator and await.
	private static ExpressionSyntax Unwrap(ExpressionSyntax expression)
	{
		while (true)
		{
			switch (expression)
			{
				case ParenthesizedExpressionSyntax parenthesized:
					expression = parenthesized.Expression;
					break;
				case PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression):
					expression = postfix.Operand;
					break;
				case AwaitExpressionSyntax awaited:
					expression = awaited.Expression;
					break;
				default:
					return expression;
			}
		}
	}

	// The name that an expression is known by: an identifier, the last name of a member access, the name of the method of a call, and, for a conditional access, the name behind the question mark.
	private static string? NameOf(ExpressionSyntax? expression) => expression switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
		ConditionalAccessExpressionSyntax conditional => NameOf(conditional.WhenNotNull),
		InvocationExpressionSyntax call => NameOf(call.Expression),
		ParenthesizedExpressionSyntax parenthesized => NameOf(parenthesized.Expression),
		_ => null,
	};

	private static string? LastNameOf(ExpressionSyntax expression) => expression switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
		_ => null,
	};

	// The simple name of a type as written: the last part of a qualified name, the name without its type arguments, the type under a nullable annotation.
	private static string? SimpleNameOf(TypeSyntax type) => type switch
	{
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
		GenericNameSyntax generic => generic.Identifier.ValueText,
		QualifiedNameSyntax qualified => SimpleNameOf(qualified.Right),
		AliasQualifiedNameSyntax alias => SimpleNameOf(alias.Name),
		NullableTypeSyntax nullable => SimpleNameOf(nullable.ElementType),
		_ => null,
	};
}
