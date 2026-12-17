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
