// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The rule that the step layer and the activity layer of a pack (the satellites) do not go around the facade of the engine layer they build on. The facade covers the work that runs through its runner; this scan closes what the facade
/// cannot, because the device target is a type that anybody can create.
/// </summary>
/// <remarks>
/// <para>
/// Findings, in the satellite projects only (not in the facade projects, which are the code that the satellites must go through): a failure exception that the satellite creates itself (<c>new StepFailureException(</c>,
/// <c>new DurableTaskFailureException(</c>); a device target that it creates (<c>new DeviceTarget(</c>) or copies with a <c>with</c> expression; a <c>NetTillerFailure.Create(</c> call whose message is not exactly one call of
/// <c>SafeMessage</c> on the runner, the method that scrubs a message (a literal, a variable, a concatenation, a message with an added suffix and a bare <c>SafeMessage(</c> call are findings: a satellite that has fixed text passes it
/// through <c>runner.SafeMessage</c> too); and the declaration, in a satellite, of a member named <c>SafeMessage</c> (a method, local function, property, field or event, a delegate-typed one included), because a pass-through of that name
/// would satisfy the message check without scrubbing anything.
/// </para>
/// <para>
/// What the scan reads, and the choice about prose. The plain creations are found by patterns over <see cref="CSharpSourceFile.Code"/>, the text of the file in which every comment, documentation comment and string literal is blanked, so a
/// construct that is only named in a comment, a documentation comment or a string (plain, verbatim, raw, or the text of an interpolated string) is not a finding, while the code inside an interpolation hole is code and is scanned; the
/// patterns also fire in a region that a preprocessor directive disables, so a violation cannot hide behind <c>#if</c>. The checks that need to know a type (a target-typed <c>new(...)</c>, a <c>with</c>, the message of a failure) read the
/// syntax tree, which has no nodes in a disabled region: they do not see disabled text.
/// </para>
/// <para>
/// Types are resolved by simple name, without type information. A name is typed by the declarations of the file (locals, parameters, fields, properties, methods, loop, pattern and out variables; a recursive pattern with a type
/// types its variable, while a <c>var</c> pattern, a deconstruction and a recursive pattern without a type give unknown variables), by the initializer of a <c>var</c>
/// local (a call or a member whose name holds a device target, an awaited call, a cast, a creation, a copy), and, for a name that the file does not declare, by the names of the members, anywhere in the product, whose declared type is
/// <c>DeviceTarget</c> (<see cref="CollectTargetNames"/>). A <c>with</c> whose operand is typed as another type passes; one typed as a device target is a finding; one whose type the syntax does not tell (an element access, a conditional
/// expression, a <c>var</c> local or lambda parameter whose type cannot be found) is a finding too, saying that the operand type cannot be determined, because the rule cannot tell that it does not copy a device target.
/// </para>
/// <para>
/// A target-typed creation is typed by the position that it stands in: a declaration, an initializer, an assignment to a name (a declared name, or a member that holds a device target elsewhere in the product), a <c>return</c> or
/// expression body, through a parenthesis, either arm of a conditional or of a switch expression and the right side of <c>??</c>, and as an element of a collection expression, an array initializer or a collection initializer whose
/// declared type names the element; an assignment to a name whose every declaration is of unknown type has no type to read. In any other position (an argument, a lambda, an element of a dictionary) the type cannot be read: a creation there that has arguments (a device target cannot be created without its host) is a
/// finding of its own, asking the author to write the type; a creation without arguments is left alone.
/// </para>
/// </remarks>
internal static partial class SatelliteBypassRules
{
	/// <summary>
	/// The name that findings of this rule start with.
	/// </summary>
	public const string RULE = "satellite-bypass";

	private const string DEVICE_TARGET = "DeviceTarget";

	private const string STEP_FAILURE = "StepFailureException";

	private const string TASK_FAILURE = "DurableTaskFailureException";

	private const string FAILURE_TYPE = "NetTillerFailure";

	private const string SAFE_MESSAGE = "SafeMessage";

	// The entries that stand for a type in the declared types of a file when no type name is written: a variable that its initializer shows to be of another type than DeviceTarget, and a variable whose type is not known.
	private const string OTHER_TYPE = "-";

	private const string UNKNOWN_TYPE = "?";

	private static readonly FrozenSet<string> _protectedTypes = FrozenSet.Create(StringComparer.Ordinal, DEVICE_TARGET, STEP_FAILURE, TASK_FAILURE);

	private static readonly FrozenSet<string> _taskTypes = FrozenSet.Create(StringComparer.Ordinal, "Task", "ValueTask");

	private enum Operand
	{
		Other,
		Target,
		Unknown,
	}

	/// <summary>
	/// Gets the constructs that the text scan finds: the plain creation of each of the three protected types.
	/// </summary>
	public static ImmutableArray<BannedPattern> Patterns { get; } =
	[
		new("new-step-failure", NewStepFailure(), "a satellite raises its failures through the runner (CreateFailure) or through NetTillerFailure.Create with a message from SafeMessage, so that the failure carries a code and a scrubbed message"),
		new("new-durable-task-failure", NewDurableTaskFailure(), "a satellite raises its failures through the runner (CreateFailure) or through NetTillerFailure.Create with a message from SafeMessage, so that the failure carries a code and a scrubbed message"),
		new("new-device-target", NewDeviceTarget(), "a target comes from the runner (ResolveTarget), which applies the policy of the host to a connection override; a target that the satellite builds goes around it"),
	];

	/// <summary>
	/// Finds the project files of the satellites: the step layer and the activity layer of a pack, below <c>src/nettiller</c> or <c>samples</c>.
	/// </summary>
	/// <param name="trackedPaths">The repository-relative paths of the tracked files, using forward slashes.</param>
	/// <returns>The project file paths in ordinal order; the facade projects, the contracts and cores of the packs, the test projects and the projects of other products are not among them.</returns>
	public static IReadOnlyList<string> FindSatelliteProjects(IEnumerable<string> trackedPaths)
	{
		ArgumentNullException.ThrowIfNull(trackedPaths);

		return
		[
			.. trackedPaths
				.Select(static path => path.Replace('\\', '/'))
				.Where(static path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
					&& (path.StartsWith("src/nettiller/", StringComparison.Ordinal) || path.StartsWith("samples/", StringComparison.Ordinal))
					&& EngineSeamRules.IsSatelliteLayer(Path.GetFileNameWithoutExtension(path)))
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];
	}

	/// <summary>
	/// Collects the names of the members that hold a device target: the properties, fields, methods and positional record parameters whose declared type is <c>DeviceTarget</c>, also nullable, and the methods that return it inside a task.
	/// </summary>
	/// <param name="files">The parsed sources of the product.</param>
	/// <returns>The member names, whatever type declares them.</returns>
	public static FrozenSet<string> CollectTargetNames(IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		HashSet<string> names = new(StringComparer.Ordinal);

		foreach (CSharpSourceFile file in files)
		{
			foreach (SyntaxNode node in file.Tree.GetRoot().DescendantNodes())
			{
				switch (node)
				{
					case PropertyDeclarationSyntax property when SimpleNameOf(property.Type) == DEVICE_TARGET:
						names.Add(property.Identifier.ValueText);
						break;
					case FieldDeclarationSyntax field when SimpleNameOf(field.Declaration.Type) == DEVICE_TARGET:
						names.UnionWith(field.Declaration.Variables.Select(static variable => variable.Identifier.ValueText));
						break;
					case MethodDeclarationSyntax method when SimpleNameOf(method.ReturnType) == DEVICE_TARGET || TaskResultOf(method.ReturnType) == DEVICE_TARGET:
						names.Add(method.Identifier.ValueText);
						break;
					case ParameterSyntax { Parent: ParameterListSyntax { Parent: RecordDeclarationSyntax } } parameter when parameter.Type is not null && SimpleNameOf(parameter.Type) == DEVICE_TARGET:
						names.Add(parameter.Identifier.ValueText);
						break;
				}
			}
		}

		return names.ToFrozenSet(StringComparer.Ordinal);
	}

	/// <summary>
	/// Finds the places in a satellite file that go around the facade.
	/// </summary>
	/// <param name="file">The parsed file of a satellite project.</param>
	/// <param name="targetNames">The names of the members that hold a device target, from <see cref="CollectTargetNames"/>.</param>
	/// <returns>One finding per bypass, in line order; empty when the file goes through the facade.</returns>
	public static IReadOnlyList<SourceViolation> Scan(CSharpSourceFile file, FrozenSet<string> targetNames)
	{
		ArgumentNullException.ThrowIfNull(file);
		ArgumentNullException.ThrowIfNull(targetNames);

		List<SourceViolation> violations = [.. SourcePatternRules.Scan(file, Patterns, RULE)];
		SyntaxNode root = file.Tree.GetRoot();
		Dictionary<string, HashSet<string>> declared = DeclaredTypes(root, targetNames);

		foreach (SyntaxNode node in root.DescendantNodes())
		{
			switch (node)
			{
				case ImplicitObjectCreationExpressionSyntax creation:
					(bool resolved, string? type) = TargetTypeOf(creation, declared, targetNames);

					if (resolved && type is not null && _protectedTypes.Contains(type))
					{
						violations.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(creation), $"{RULE} implicit-new", $"'new(...)' creates a {type}, which a satellite does not create itself: go through the runner (ResolveTarget for a target, CreateFailure for a failure)."));
					}
					else if (!resolved && creation.ArgumentList.Arguments.Count > 0)
					{
						violations.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(creation), $"{RULE} implicit-new-unreadable", "'new(...)' with arguments stands in a position whose type the syntax does not tell, so the rule cannot see what it creates (a DeviceTarget or a failure exception would go around the runner): write the type, 'new T(...)', or take the value from the runner."));
					}

					break;

				case WithExpressionSyntax copy:
					switch (Classify(copy.Expression, declared, targetNames))
					{
						case Operand.Target:
							violations.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(copy), $"{RULE} with-target", "A 'with' expression copies a DeviceTarget, which goes around the policy that the runner applies to a connection override: ask the runner for the target (ResolveTarget)."));
							break;
						case Operand.Unknown:
							violations.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(copy), $"{RULE} with-unknown", "The operand type cannot be determined for this 'with' expression, so the rule cannot tell that it does not copy a DeviceTarget (which goes around the policy that the runner applies to a connection override): copy a value whose type is declared, or ask the runner for the target (ResolveTarget)."));
							break;
					}

					break;

				case InvocationExpressionSyntax call when IsFailureCreate(call) && !HasSafeMessage(call):
					violations.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(call), $"{RULE} failure-message", "'NetTillerFailure.Create' takes a message that does not come from SafeMessage: pass exactly one call of the runner's SafeMessage (runner.SafeMessage(...)) as the message, so that the text is scrubbed of secrets."));
					break;

				case MethodDeclarationSyntax { Identifier.ValueText: SAFE_MESSAGE }
					or LocalFunctionStatementSyntax { Identifier.ValueText: SAFE_MESSAGE }
					or PropertyDeclarationSyntax { Identifier.ValueText: SAFE_MESSAGE }
					or EventDeclarationSyntax { Identifier.ValueText: SAFE_MESSAGE }
					or VariableDeclaratorSyntax { Identifier.ValueText: SAFE_MESSAGE, Parent.Parent: FieldDeclarationSyntax or EventFieldDeclarationSyntax }:
					violations.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(node), $"{RULE} safe-message-declaration", "A satellite declares a member named SafeMessage (a method, local function, property, field or event, a delegate-typed one included): the scrubbing of a message belongs to the runner, and a member of the satellite under that name would satisfy the message check without scrubbing anything. Call runner.SafeMessage."));
					break;
			}
		}

		return [.. violations.OrderBy(static violation => violation.Line).ThenBy(static violation => violation.Rule, StringComparer.Ordinal)];
	}

	private static bool IsFailureCreate(InvocationExpressionSyntax call) =>
		call.Expression is MemberAccessExpressionSyntax access
		&& access.Name.Identifier.ValueText == "Create"
		&& LastNameOf(access.Expression) == FAILURE_TYPE;

	// The message of the call is the argument named message, or else the second argument when it is positional; it is safe when it is exactly one call of SafeMessage on a receiver (runner.SafeMessage(...), inside parentheses at most). A bare
	// SafeMessage(...) call is not safe: it could be a method of the satellite that scrubs nothing.
	private static bool HasSafeMessage(InvocationExpressionSyntax call)
	{
		SeparatedSyntaxList<ArgumentSyntax> arguments = call.ArgumentList.Arguments;
		ArgumentSyntax? message = arguments.FirstOrDefault(static argument => argument.NameColon?.Name.Identifier.ValueText == "message")
			?? (arguments.Count > 1 && arguments[1].NameColon is null ? arguments[1] : null);

		return message is not null
			&& Unwrap(message.Expression) is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax receiver }
			&& receiver.Name.Identifier.ValueText == SAFE_MESSAGE;
	}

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

	/// <summary>
	/// Matches the creation of a <c>StepFailureException</c>, with or without a namespace in front of the name.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bnew\s+(?:global\s*::\s*)?(?:[A-Za-z_]\w*\s*\.\s*)*StepFailureException\b\s*[({]", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex NewStepFailure();

	/// <summary>
	/// Matches the creation of a <c>DurableTaskFailureException</c>, with or without a namespace in front of the name.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bnew\s+(?:global\s*::\s*)?(?:[A-Za-z_]\w*\s*\.\s*)*DurableTaskFailureException\b\s*[({]", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex NewDurableTaskFailure();

	/// <summary>
	/// Matches the creation of a <c>DeviceTarget</c>, with or without a namespace in front of the name.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\bnew\s+(?:global\s*::\s*)?(?:[A-Za-z_]\w*\s*\.\s*)*DeviceTarget\b\s*[({]", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex NewDeviceTarget();
}
