// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// One default group of the core, as the rule reads it.
/// </summary>
/// <param name="Name">The name of the group, resolved from the constant that the declaration gives.</param>
/// <param name="File">The repository-relative path of the file that creates the group.</param>
/// <param name="Line">The line of the creation.</param>
/// <param name="Records">Whether the apply step of the group reaches a call that records in the feature catalog.</param>
internal sealed record DefaultGroupInfo(string Name, string File, int Line, bool Records);

/// <summary>
/// A default group that is allowed to record nothing.
/// </summary>
/// <param name="Group">The name of the group.</param>
/// <param name="Reason">Why the group is not an item of a seam and so has nothing to list.</param>
internal sealed record DefaultGroupAllowance(string Group, string Reason);

/// <summary>
/// The rule that each default group of the core records itself in the feature catalog: what <c>AddNetTiller</c> adds on its own is listed there, so a host can see it and remove it.
/// </summary>
/// <remarks>
/// <para>
/// The groups are the entries of the list <c>DefaultGroups.Core</c>, each a creation of the group record or a reference to a property of another type that creates one. A group records itself when its apply step reaches a call that
/// records: a call on <c>FeatureOperations</c> or <c>DriverOperations</c>, or a call named <c>RecordFeature</c>. The step is a lambda, or a method group, and the rule follows the calls it makes by name: a call whose name is a verb
/// (<c>Use</c>, <c>Add</c>, <c>Remove</c>, <c>Update</c>, <c>Configure</c> or <c>Select</c> followed by a capital letter) leads to the methods of that name in the sources, and a method group is followed whatever its name. A call named
/// exactly <c>Add</c> or <c>Remove</c> is not followed, because it is as likely to be a collection method as a verb. The reading is by simple name and so approximate: a method of the same name that records may stand in for one that
/// does not.
/// </para>
/// <para>
/// An element of the list that the rule cannot read (a call, a reference that no source declares, a creation without a name or an apply step, a spread) is a finding of its own, and not a skipped entry.
/// </para>
/// <para>
/// A group that registers a service of the library and records nothing (the runner of a credential domain is the one today) is allowed by name, with a reason. Every allowance must still be needed: an allowance for a group that
/// records itself now, or that no longer exists, is itself a finding. The rule is a source reading, so the runtime check that the catalog lists the groups stays with the tests of the core.
/// </para>
/// </remarks>
internal static class DefaultGroupRules
{
	/// <summary>
	/// The name that findings of this rule start with.
	/// </summary>
	public const string RULE = "default-group";

	/// <summary>
	/// The folder that the rule scans.
	/// </summary>
	public const string SCAN_ROOT = "src/nettiller/Core";

	private const string GROUPS_TYPE = "DefaultGroups";

	private const string GROUPS_PROPERTY = "Core";

	private const string RECORD_FEATURE = "RecordFeature";

	private static readonly FrozenSet<string> _recordingTypes = FrozenSet.Create(StringComparer.Ordinal, "FeatureOperations", "DriverOperations");

	private static readonly Regex _verbName = new("^(?:Use|Add|Remove|Update|Configure|Select)[A-Z]", RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromSeconds(2));

	/// <summary>
	/// Gets the default groups that are allowed to record nothing, by name, each with its reason.
	/// </summary>
	public static ImmutableArray<DefaultGroupAllowance> Unrecorded { get; } =
	[
		new("fleet-runner", "The runner of a credential domain is a service of the library that goes through the client of the domain; it is not an item of a seam, so there is nothing to list."),
	];

	/// <summary>
	/// Reads the default groups of the core.
	/// </summary>
	/// <param name="files">The parsed sources of the core.</param>
	/// <returns>The groups that the rule can read, in the order of the list, each with its name, its place and whether it records; empty when the list is not found.</returns>
	public static IReadOnlyList<DefaultGroupInfo> FindGroups(IEnumerable<CSharpSourceFile> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		return Read([.. files.OrderBy(static file => file.RelativePath, StringComparer.Ordinal)]).Groups;
	}

	/// <summary>
	/// Checks that each default group records itself.
	/// </summary>
	/// <param name="files">The parsed sources of the core.</param>
	/// <param name="allowances">The groups that may record nothing, from <see cref="Unrecorded"/>.</param>
	/// <returns>
	/// One finding per group that records nothing and is not allowed, one per group the rule cannot read, one per allowance that is not needed any more, and a single finding when the list of groups is not found or is empty.
	/// </returns>
	public static IReadOnlyList<SourceViolation> Check(IEnumerable<CSharpSourceFile> files, IReadOnlyCollection<DefaultGroupAllowance> allowances)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(allowances);

		(IReadOnlyList<DefaultGroupInfo> groups, List<SourceViolation> unreadable) = Read([.. files.OrderBy(static file => file.RelativePath, StringComparer.Ordinal)]);

		if (groups.Count == 0 && unreadable.Count == 0)
		{
			return [new SourceViolation(SCAN_ROOT, 0, RULE, $"The list of default groups was not found or holds no group: the rule reads {GROUPS_TYPE}.{GROUPS_PROPERTY} of the core.")];
		}

		HashSet<string> allowed = new(allowances.Select(static allowance => allowance.Group), StringComparer.Ordinal);
		List<SourceViolation> violations = [.. unreadable];

		foreach (DefaultGroupInfo group in groups.Where(group => !group.Records && !allowed.Contains(group.Name)))
		{
			violations.Add(new SourceViolation(group.File, group.Line, RULE, $"The default group '{group.Name}' records nothing in the catalog: its apply step reaches no call of FeatureOperations, DriverOperations or RecordFeature, so a host cannot see it in the catalog. Make it record, or allow it by name with the reason."));
		}

		foreach (DefaultGroupAllowance allowance in allowances)
		{
			DefaultGroupInfo? group = groups.FirstOrDefault(candidate => candidate.Name == allowance.Group);

			if (group is null)
			{
				violations.Add(new SourceViolation(SCAN_ROOT, 0, RULE, $"The allowance for '{allowance.Group}' is not needed any more: no default group has that name; delete the entry."));
			}
			else if (group.Records)
			{
				violations.Add(new SourceViolation(group.File, group.Line, RULE, $"The allowance for '{allowance.Group}' is not needed any more: the group records itself; delete the entry."));
			}
		}

		return violations;
	}

	private static (IReadOnlyList<DefaultGroupInfo> Groups, List<SourceViolation> Unreadable) Read(CSharpSourceFile[] files)
	{
		List<DefaultGroupInfo> groups = [];
		List<SourceViolation> unreadable = [];
		Dictionary<string, List<MethodDeclarationSyntax>> methods = files
			.SelectMany(static file => file.Tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
			.GroupBy(static method => method.Identifier.ValueText, StringComparer.Ordinal)
			.ToDictionary(static group => group.Key, static group => group.ToList(), StringComparer.Ordinal);

		foreach (CSharpSourceFile file in files)
		{
			foreach (PropertyDeclarationSyntax list in file.Tree.GetRoot().DescendantNodes().OfType<PropertyDeclarationSyntax>()
				.Where(static property => property.Identifier.ValueText == GROUPS_PROPERTY && property.Parent is TypeDeclarationSyntax { Identifier.ValueText: GROUPS_TYPE }))
			{
				foreach (SpreadElementSyntax spread in SpreadsOf(list.Initializer?.Value))
				{
					unreadable.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(spread), RULE, "An element of the list of default groups cannot be read: a spread (..) hides the groups that it adds, so list each group by its creation or by a reference to a property that holds it."));
				}

				foreach (ExpressionSyntax entry in ElementsOf(list.Initializer?.Value))
				{
					ReadEntry(files, file, entry, methods, groups, unreadable);
				}
			}
		}

		return (groups, unreadable);
	}

	private static void ReadEntry(CSharpSourceFile[] files, CSharpSourceFile file, ExpressionSyntax entry, Dictionary<string, List<MethodDeclarationSyntax>> methods, List<DefaultGroupInfo> groups, List<SourceViolation> unreadable)
	{
		CSharpSourceFile creationFile = file;
		BaseObjectCreationExpressionSyntax? creation = entry as BaseObjectCreationExpressionSyntax;

		if (creation is null && entry is IdentifierNameSyntax or MemberAccessExpressionSyntax)
		{
			string name = entry is IdentifierNameSyntax identifier ? identifier.Identifier.ValueText : ((MemberAccessExpressionSyntax)entry).Name.Identifier.ValueText;

			foreach (CSharpSourceFile candidate in files)
			{
				ExpressionSyntax? value = candidate.Tree.GetRoot().DescendantNodes()
					.Select(node => node switch
					{
						PropertyDeclarationSyntax property when property.Identifier.ValueText == name => property.Initializer?.Value,
						VariableDeclaratorSyntax variable when variable.Identifier.ValueText == name => variable.Initializer?.Value,
						_ => null,
					})
					.FirstOrDefault(static value => value is BaseObjectCreationExpressionSyntax);

				if (value is BaseObjectCreationExpressionSyntax found)
				{
					creation = found;
					creationFile = candidate;
					break;
				}
			}
		}

		ExpressionSyntax? applyStep = creation is null ? null : ArgumentOf(creation, "Apply", 2);
		ExpressionSyntax? nameStep = creation is null ? null : ArgumentOf(creation, "Name", 0);

		if (creation is null || applyStep is null || nameStep is null)
		{
			unreadable.Add(new SourceViolation(file.RelativePath, CSharpSourceFile.LineOf(entry), RULE, "An entry of the list of default groups cannot be read: the rule needs a creation of the group, or a reference to a property that holds one, with a name and an apply step."));
			return;
		}

		groups.Add(new DefaultGroupInfo(NameOf(nameStep, creation, files), creationFile.RelativePath, CSharpSourceFile.LineOf(creation), Records(applyStep, methods)));
	}

	private static IEnumerable<SpreadElementSyntax> SpreadsOf(ExpressionSyntax? list) => list is CollectionExpressionSyntax collection ? collection.Elements.OfType<SpreadElementSyntax>() : [];

	private static IEnumerable<ExpressionSyntax> ElementsOf(ExpressionSyntax? list) => list switch
	{
		CollectionExpressionSyntax collection => collection.Elements.OfType<ExpressionElementSyntax>().Select(static element => element.Expression),
		ImplicitArrayCreationExpressionSyntax implicitArray => implicitArray.Initializer.Expressions,
		ArrayCreationExpressionSyntax array => array.Initializer?.Expressions ?? default,
		BaseObjectCreationExpressionSyntax creation => creation.Initializer?.Expressions ?? default,
		_ => [],
	};

	// The argument of a creation by its parameter name, or else at a position.
	private static ExpressionSyntax? ArgumentOf(BaseObjectCreationExpressionSyntax creation, string parameter, int position)
	{
		SeparatedSyntaxList<ArgumentSyntax> arguments = creation.ArgumentList?.Arguments ?? default;

		return (arguments.FirstOrDefault(argument => argument.NameColon?.Name.Identifier.ValueText == parameter)
			?? (position < arguments.Count && arguments[position].NameColon is null ? arguments[position] : null))?.Expression;
	}

	// The name of a group: the literal, or the value of the constant that the argument names (looked for in the type that holds the creation first, then anywhere), or else the text of the argument.
	private static string NameOf(ExpressionSyntax name, SyntaxNode creation, CSharpSourceFile[] files)
	{
		if (name is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
		{
			return literal.Token.ValueText;
		}

		string constant = name switch
		{
			IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
			MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
			_ => name.ToString(),
		};
		string? holder = creation.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText;
		List<(string? Type, string? Value)> constants =
		[
			.. files
				.SelectMany(static file => file.Tree.GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>())
				.Where(static field => field.Modifiers.Any(SyntaxKind.ConstKeyword))
				.SelectMany(field => field.Declaration.Variables
					.Where(variable => variable.Identifier.ValueText == constant && variable.Initializer?.Value is LiteralExpressionSyntax)
					.Select(variable => (field.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText, ((LiteralExpressionSyntax)variable.Initializer!.Value).Token.ValueText))),
		];

		return (constants.FirstOrDefault(candidate => candidate.Type == holder).Value ?? constants.FirstOrDefault().Value) ?? constant;
	}

	// Whether an apply step reaches a call that records: its own calls first, then the methods that its verb-named calls (and, for a method group, the group itself) lead to.
	private static bool Records(ExpressionSyntax apply, Dictionary<string, List<MethodDeclarationSyntax>> methods)
	{
		Queue<SyntaxNode> pending = new();
		HashSet<string> followed = new(StringComparer.Ordinal);

		if (apply is IdentifierNameSyntax or MemberAccessExpressionSyntax)
		{
			Follow(apply is IdentifierNameSyntax identifier ? identifier.Identifier.ValueText : ((MemberAccessExpressionSyntax)apply).Name.Identifier.ValueText);
		}
		else
		{
			pending.Enqueue(apply);
		}

		while (pending.Count > 0)
		{
			foreach (InvocationExpressionSyntax call in pending.Dequeue().DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
			{
				if (IsRecordingCall(call))
				{
					return true;
				}

				string? name = call.Expression switch
				{
					IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
					MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
					_ => null,
				};

				if (name is not null && _verbName.IsMatch(name))
				{
					Follow(name);
				}
			}
		}

		return false;

		void Follow(string name)
		{
			if (followed.Add(name) && methods.TryGetValue(name, out List<MethodDeclarationSyntax>? declarations))
			{
				foreach (MethodDeclarationSyntax declaration in declarations)
				{
					pending.Enqueue(declaration);
				}
			}
		}
	}

	private static bool IsRecordingCall(InvocationExpressionSyntax call) => call.Expression switch
	{
		MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == RECORD_FEATURE
			|| (access.Expression is IdentifierNameSyntax holder && _recordingTypes.Contains(holder.Identifier.ValueText)),
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText == RECORD_FEATURE,
		_ => false,
	};
}
