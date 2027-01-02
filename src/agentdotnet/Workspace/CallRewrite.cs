// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// One argument of a rewritten call: an old one by its position, or a new value; with a name where one is needed.
/// </summary>
internal sealed record ArgumentSlot(int? Old, ExpressionSyntax? Value, string? Name);

/// <summary>
/// Works out and writes the arguments of a call for a new parameter list.
/// </summary>
internal static class CallRewrite
{
	/// <summary>
	/// Gets the arguments the call gets, or says why it cannot be rewritten.
	/// </summary>
	/// <param name="call">The call.</param>
	/// <param name="method">The method the call binds to, which is the reduced one for an extension call on a value.</param>
	/// <param name="entries">The wanted parameters.</param>
	/// <param name="ordinals">For each entry the old position of its parameter, or -1 for a new one.</param>
	/// <param name="model">The semantic model of the document of the call.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while binding.</param>
	public static (IReadOnlyList<ArgumentSlot> Slots, string? Refusal) Plan(
		InvocationExpressionSyntax call,
		IMethodSymbol method,
		IReadOnlyList<ParameterEntry> entries,
		IReadOnlyList<int> ordinals,
		SemanticModel model,
		CancellationToken cancellationToken = default)
	{
		int offset = method.ReducedFrom is null ? 0 : 1;
		SeparatedSyntaxList<ArgumentSyntax> arguments = call.ArgumentList.Arguments;
		bool hasParams = method.Parameters is [.., { IsParams: true }];
		int[] bound = new int[arguments.Count];
		for (int index = 0; index < arguments.Count; index++)
		{
			int parameter = arguments[index].NameColon is { } named
				? method.Parameters.FirstOrDefault(candidate => candidate.Name == named.Name.Identifier.ValueText)?.Ordinal ?? -1
				: hasParams ? Math.Min(index, method.Parameters.Length - 1) : index;
			if (parameter < 0 || parameter >= method.Parameters.Length)
			{
				return ([], "an argument belongs to no parameter");
			}

			bound[index] = parameter + offset;
		}

		for (int index = 0; index < arguments.Count; index++)
		{
			if (!ordinals.Contains(bound[index]) && HasEffect(arguments[index].Expression, model, cancellationToken))
			{
				return ([], "a removed argument does something when it is evaluated");
			}
		}

		List<ArgumentSlot> slots = [];
		bool gap = false;
		for (int entry = offset; entry < entries.Count; entry++)
		{
			if (entries[entry].Value is { } value)
			{
				slots.Add(new ArgumentSlot(Old: null, value, gap ? entries[entry].Name : null));
				continue;
			}

			int[] mine = [.. Enumerable.Range(0, arguments.Count).Where(index => bound[index] == ordinals[entry])];
			if (mine.Length == 0)
			{
				gap = true;
				continue;
			}

			if (gap && mine.Length > 1)
			{
				return ([], "the values of a params parameter would follow an omitted argument");
			}

			foreach (int index in mine)
			{
				string? name = arguments[index].NameColon?.Name.Identifier.ValueText
					?? (gap ? method.Parameters[ordinals[entry] - offset].Name : null);
				slots.Add(new ArgumentSlot(index, Value: null, name));
			}
		}

		int[] order = [.. slots.Where(static slot => slot.Old is not null).Select(static slot => slot.Old!.Value)];
		bool moved = order.Zip(order.Skip(1)).Any(static pair => pair.First > pair.Second);
		return moved && order.Any(index => HasEffect(arguments[index].Expression, model, cancellationToken))
			? ([], "the new order would change the order in which arguments with effects are evaluated")
			: (slots, null);
	}

	/// <summary>
	/// Writes the planned arguments into a call, whose arguments may already hold rewritten calls.
	/// </summary>
	public static InvocationExpressionSyntax Apply(InvocationExpressionSyntax call, IReadOnlyList<ArgumentSlot> slots)
	{
		SeparatedSyntaxList<ArgumentSyntax> old = call.ArgumentList.Arguments;
		List<ArgumentSyntax> arguments = [];
		foreach (ArgumentSlot slot in slots)
		{
			ArgumentSyntax argument = slot.Old is { } index ? old[index] : SyntaxFactory.Argument(slot.Value!);
			if (slot.Name is not null && argument.NameColon is null)
			{
				argument = argument.WithoutTrivia().WithNameColon(
					SyntaxFactory.NameColon(Identifier(slot.Name)).WithTrailingTrivia(SyntaxFactory.Space));
			}

			arguments.Add(argument);
		}

		return call.WithArgumentList(call.ArgumentList.WithArguments(Arrange(old, arguments)));
	}

	/// <summary>
	/// Builds a list that keeps the spacing and comments of each position of the old one.
	/// </summary>
	public static SeparatedSyntaxList<T> Arrange<T>(SeparatedSyntaxList<T> old, IReadOnlyList<T> items)
		where T : SyntaxNode
	{
		List<T> nodes = [];
		List<SyntaxToken> separators = [];
		for (int index = 0; index < items.Count; index++)
		{
			T node = items[index];
			if (index < old.Count)
			{
				node = node.WithLeadingTrivia(old[index].GetLeadingTrivia()).WithTrailingTrivia(old[index].GetTrailingTrivia());
			}
			else if (old.Count > 0)
			{
				node = node.WithLeadingTrivia(old[old.Count - 1].GetLeadingTrivia());
			}

			nodes.Add(node);
			if (index < items.Count - 1)
			{
				separators.Add(
					index < old.SeparatorCount ? old.GetSeparator(index)
					: old.SeparatorCount > 0 ? old.GetSeparator(old.SeparatorCount - 1)
					: SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(SyntaxFactory.Space));
			}
		}

		return SyntaxFactory.SeparatedList(nodes, separators);
	}

	private static IdentifierNameSyntax Identifier(string name) =>
		SyntaxFactory.IdentifierName(SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name);

	// Only what is known to evaluate to the same and to do nothing else has no effect; whatever is not listed may run code
	// or throw, such as a property, an indexer, a cast of a reference or a user-defined operator.
	private static bool HasEffect(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken)
	{
		if (model.GetConversion(expression, cancellationToken).IsUserDefined)
		{
			return true;
		}

		return expression switch
		{
			// A lambda is not run where it is passed.
			LiteralExpressionSyntax or AnonymousFunctionExpressionSyntax or TypeOfExpressionSyntax or DefaultExpressionSyntax
				or ThisExpressionSyntax or BaseExpressionSyntax or PredefinedTypeSyntax => false,
			InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } => !IsConstant(expression),
			SimpleNameSyntax => !IsStorage(expression),
			MemberAccessExpressionSyntax access => !IsStorage(access) || HasEffect(access.Expression, model, cancellationToken),
			ParenthesizedExpressionSyntax inner => Evaluates(inner.Expression),
			CastExpressionSyntax cast => !IsSafeCast(cast) || Evaluates(cast.Expression),
			PrefixUnaryExpressionSyntax unary => !IsBuiltIn(unary)
				|| unary.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression
				|| Evaluates(unary.Operand),
			BinaryExpressionSyntax binary => !(IsBuiltIn(binary) || binary.IsKind(SyntaxKind.CoalesceExpression))
				|| Evaluates(binary.Left)
				|| Evaluates(binary.Right),
			ConditionalExpressionSyntax choice => Evaluates(choice.Condition) || Evaluates(choice.WhenTrue) || Evaluates(choice.WhenFalse),
			TupleExpressionSyntax tuple => tuple.Arguments.Any(argument => Evaluates(argument.Expression)),
			CollectionExpressionSyntax collection => collection.Elements.Count > 0,
			_ => !IsConstant(expression),
		};

		bool Evaluates(ExpressionSyntax part) => HasEffect(part, model, cancellationToken);

		bool IsConstant(ExpressionSyntax part) => model.GetConstantValue(part, cancellationToken).HasValue;

		bool IsStorage(ExpressionSyntax part) => model.GetSymbolInfo(part, cancellationToken).Symbol
			is ILocalSymbol or IParameterSymbol or IFieldSymbol or IMethodSymbol or INamespaceOrTypeSymbol;

		bool IsBuiltIn(ExpressionSyntax part) =>
			model.GetSymbolInfo(part, cancellationToken).Symbol is null or IMethodSymbol { MethodKind: MethodKind.BuiltinOperator };

		// An explicit reference conversion and an unboxing can throw.
		bool IsSafeCast(CastExpressionSyntax cast)
		{
			if (model.GetTypeInfo(cast.Type, cancellationToken).Type is not { } type)
			{
				return false;
			}

			Conversion conversion = model.ClassifyConversion(cast.Expression, type, isExplicitInSource: true);
			return !conversion.IsUserDefined && (conversion.IsIdentity || conversion.IsImplicit || conversion.IsNumeric);
		}
	}
}
