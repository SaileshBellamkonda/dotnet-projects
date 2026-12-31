// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions;
using GoldBull.Lode.Expressions.Runtime;
using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;
using GoldBull.Lode.Serialization.Converters;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Turns the trees of a schema document and of its imports into a type model, and checks every type.
/// </summary>
/// <param name="limits">The limits of loading.</param>
/// <param name="imported">The imported documents, by their <c>import</c> entry.</param>
/// <param name="diagnostics">Receives every fault.</param>
internal sealed class SchemaDocumentParser(
	LodeLimits limits,
	IReadOnlyDictionary<ImportNode, (LodeNode Root, SourceDocument Document)> imported,
	DiagnosticBag diagnostics)
{
	private readonly Dictionary<ImportNode, SchemaScope> _imports = new(ReferenceEqualityComparer.Instance);
	private readonly Dictionary<string, Regex?> _patterns = new(StringComparer.Ordinal);
	private readonly List<Declaration> _declarations = [];
	private long _tags;

	/// <summary>Gets the model.</summary>
	/// <value>Complete once <see cref="Build"/> has run without a fault.</value>
	public TypeModel Model { get; } = new();

	/// <summary>Gets the fields that have a default, in the order of the declarations.</summary>
	/// <value>The defaults are still to be completed.</value>
	public List<FieldSyntax> Defaulted { get; } = [];

	/// <summary>Reads the declarations of a document and checks their types.</summary>
	/// <param name="root">The tree of the schema document.</param>
	/// <param name="document">The document.</param>
	/// <returns>The type names at the root.</returns>
	public SchemaScope Build(LodeNode root, SourceDocument document)
	{
		SchemaScope names = Collect(root, document);
		for (int index = 0; index < _declarations.Count; index++)
		{
			Check(_declarations[index]);
		}

		if (!diagnostics.HasErrors)
		{
			Order();
		}

		return names;
	}

	// Walks the maps with a list, and declares the types of each.
	private SchemaScope Collect(LodeNode root, SourceDocument document)
	{
		SchemaScope top = new(null);
		Scope outer = new(null, document);
		outer.Root = new Cell(root, outer, 1, "$");
		Queue<(LodeNode Node, SchemaScope Names, Scope Values, int Level)> pending = new();
		pending.Enqueue((root, top, outer, 1));
		bool first = true;
		while (pending.TryDequeue(out (LodeNode Node, SchemaScope Names, Scope Values, int Level) next))
		{
			(LodeNode node, SchemaScope names, Scope values, int level) = next;
			if (node is LodeList list)
			{
				foreach (LodeNode item in list.Items)
				{
					pending.Enqueue((item, names, values, level + 1));
				}
			}
			else if (node is LodeTagged { Payload: { } payload })
			{
				pending.Enqueue((payload, names, values, level + 1));
			}
			else if (node is LodeMap or LodeScope)
			{
				IReadOnlyList<(int Keys, LodeDeferred Entry)> entries = node is LodeScope scope ? scope.Declarations : [];
				LodeMap map = node as LodeMap ?? ((LodeScope)node).Map;
				SchemaScope mine = first || entries.Count == 0 ? names : new SchemaScope(names);
				Scope seen = new MapState(node, values, level).Scope;
				foreach ((_, LodeDeferred entry) in entries)
				{
					Declare(entry, mine, seen, document);
				}

				foreach ((_, LodeNode value) in map.Entries)
				{
					pending.Enqueue((value, mine, seen, level + 1));
				}
			}

			first = false;
		}

		return top;
	}

	private void Declare(LodeDeferred entry, SchemaScope names, Scope values, SourceDocument document)
	{
		if (entry is TypeNode type)
		{
			Declaration declaration = new(type, names, values, document);
			if (names.Types.TryAdd(type.Name, declaration))
			{
				_declarations.Add(declaration);
			}
			else
			{
				diagnostics.Add(document.Report(DiagnosticCodes.GBLD0414, type.NameAt, type.Name));
			}
		}
		else if (entry is ImportNode import && imported.TryGetValue(import, out (LodeNode Root, SourceDocument Document) other))
		{
			// The types at the root of an import become visible; what it imports does not.
			if (!_imports.TryGetValue(import, out SchemaScope? theirs))
			{
				theirs = Collect(other.Root, other.Document);
				_imports.Add(import, theirs);
			}

			foreach (Declaration declaration in theirs.Types.Values)
			{
				if (ReferenceEquals(declaration.Document, other.Document) && !names.Types.TryAdd(declaration.Node.Name, declaration))
				{
					diagnostics.Add(document.Report(DiagnosticCodes.GBLD0414, import.At, declaration.Node.Name));
				}
			}
		}
	}

	// Looks at every term of a declaration; the parser bounds how deeply they nest.
	private void Check(Declaration declaration)
	{
		Stack<TypeSyntax> pending = new();
		pending.Push(declaration.Node.Type);
		while (pending.TryPop(out TypeSyntax? type))
		{
			foreach (TypeTerm term in type.Alternatives.SelectMany(static alternative => alternative))
			{
				Check(declaration, term);
				if (term.Item is { } item)
				{
					pending.Push(item);
				}

				if (term.Key is { } key)
				{
					pending.Push(key);
				}

				foreach (FieldSyntax field in term.Fields)
				{
					pending.Push(field.Type);
					if (field.Default is not null)
					{
						Model.Fields.Add(field, declaration);
						Defaulted.Add(field);
					}
				}
			}
		}
	}

	private void Check(Declaration declaration, TypeTerm term)
	{
		// The parser sets the values that the kind of a term calls for, which is what each ! here relies on.
		switch (term.Kind)
		{
			case TermKind.Named when !BuiltInTypes.Contains(term.Text):
				if (declaration.Names.Find(term.Text) is { } found)
				{
					Model.Named.Add(term, found);
				}
				else
				{
					Report(declaration, DiagnosticCodes.GBLD0510, term.At, term.Text);
				}

				break;
			case TermKind.Range:
				CheckRange(declaration, term);
				break;
			case TermKind.Bound when term.Text != "!=" && !IsOrdered(term.Low!):
				Report(declaration, DiagnosticCodes.GBLD0518, term.At, "the bound has no order");
				break;
			case TermKind.Length:
				CheckLength(declaration, term.Size!);
				break;
			case TermKind.Tag when StandardTags.IsStandard(term.Text):
				Report(declaration, DiagnosticCodes.GBLD0518, term.At, "a standard tag gives no tagged value");
				break;
			case TermKind.Pattern:
				Compile(declaration, term);
				break;
			case TermKind.Record:
				Model.Records.Add(term, term.Fields.ToDictionary(static field => field.Name, StringComparer.Ordinal));
				break;
			default:
				break;
		}
	}

	private static bool IsOrdered(LodeNode value)
		=> Evaluator.Compare(value, value) is not null;

	private void CheckRange(Declaration declaration, TypeTerm term)
	{
		// Only a range comes here, and a range has both bounds.
		if (Evaluator.Compare(term.Low!, term.High!) is not { } order)
		{
			Report(declaration, DiagnosticCodes.GBLD0518, term.At, "the bounds cannot be ordered");
		}
		else if (order > 0)
		{
			Report(declaration, DiagnosticCodes.GBLD0517, term.At, MessageText.Range(term));
		}
	}

	private void CheckLength(Declaration declaration, TypeTerm size)
	{
		if (size.Low is not LodeInteger || size is { Kind: TermKind.Range, High: not LodeInteger })
		{
			Report(declaration, DiagnosticCodes.GBLD0518, size.At, "a length is an integer");
		}
		else if (size.Kind == TermKind.Range)
		{
			CheckRange(declaration, size);
		}
	}

	// Every pattern of a schema is compiled here, so the number of patterns counts them all.
	private void Compile(Declaration declaration, TypeTerm term)
	{
		string pattern = term.Text;
		long size = PatternSize.Measure(pattern, ignoreWhitespace: false, limits.MaxPatternSize);
		if (Encoding.UTF8.GetByteCount(pattern) > limits.MaxPatternBytes)
		{
			Report(declaration, DiagnosticCodes.GBLD0022, term.At, DiagnosticFactory.Text(limits.MaxPatternBytes));
		}
		else if (size > limits.MaxPatternSize)
		{
			Report(declaration, DiagnosticCodes.GBLD0026, term.At, DiagnosticFactory.Text(limits.MaxPatternSize));
		}
		else if (Built(declaration, term, pattern) is { } expression)
		{
			Model.Patterns.Add(term, (expression, size));
		}
	}

	// Null after a fault. A pattern that stands in several places is built once.
	private Regex? Built(Declaration declaration, TypeTerm term, string pattern)
	{
		if (_patterns.TryGetValue(pattern, out Regex? built))
		{
			return built;
		}

		if (_patterns.Count >= limits.MaxPatterns)
		{
			Report(declaration, DiagnosticCodes.GBLD0027, term.At, DiagnosticFactory.Text(limits.MaxPatterns));
			return null;
		}

		try
		{
#pragma warning disable MA0009 // Matching without backtracking is linear, and the steps bound the input and the size.
			built = new Regex(pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
#pragma warning restore MA0009
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
		{
			Report(declaration, DiagnosticCodes.GBLD0412, term.At, DiagnosticFactory.Clean(pattern, 80));
		}

		_patterns.Add(pattern, built);
		return built;
	}

	// Finds cycles that pass no data, and works out in dependency order what each type can be.
	private void Order()
	{
		Dictionary<Declaration, bool> done = new(ReferenceEqualityComparer.Instance);
		Stack<(Declaration Declaration, IEnumerator<TypeTerm> Terms)> open = new();
		foreach (Declaration start in _declarations)
		{
			if (done.ContainsKey(start))
			{
				continue;
			}

			done.Add(start, false);
			open.Push((start, Direct(start)));
			while (open.TryPeek(out (Declaration Declaration, IEnumerator<TypeTerm> Terms) current))
			{
				if (!current.Terms.MoveNext())
				{
					open.Pop().Terms.Dispose();
					if (!Summarize(current.Declaration))
					{
						return;
					}

					done[current.Declaration] = true;
					continue;
				}

				TypeTerm term = current.Terms.Current;
				if (!Model.Named.TryGetValue(term, out Declaration? next))
				{
					continue;
				}

				if (!done.TryGetValue(next, out bool finished))
				{
					done.Add(next, false);
					open.Push((next, Direct(next)));
				}
				else if (!finished)
				{
					Report(current.Declaration, DiagnosticCodes.GBLD0516, term.At, next.Node.Name);
				}
			}
		}

		if (diagnostics.HasErrors)
		{
			return;
		}

		foreach (Declaration declaration in _declarations)
		{
			CheckKeys(declaration);
		}
	}

	// A map key type that no string satisfies would refuse every map that is not empty.
	private void CheckKeys(Declaration declaration)
	{
		Stack<TypeSyntax> pending = new();
		pending.Push(declaration.Node.Type);
		while (pending.TryPop(out TypeSyntax? type))
		{
			foreach (TypeTerm term in Terms(type))
			{
				if (term is { Kind: TermKind.Map, Key: { } key } && !key.Alternatives.Any(AcceptsStrings))
				{
					Report(declaration, DiagnosticCodes.GBLD0518, key.Alternatives[0][0].At, "no string is such a key");
				}

				foreach (TypeSyntax inner in Inner(term))
				{
					pending.Push(inner);
				}
			}
		}
	}

	private static IEnumerable<TypeSyntax> Inner(TypeTerm term)
	{
		if (term.Item is { } item)
		{
			yield return item;
		}

		if (term.Key is { } key)
		{
			yield return key;
		}

		foreach (FieldSyntax field in term.Fields)
		{
			yield return field.Type;
		}
	}

	private static IEnumerable<TypeTerm> Terms(TypeSyntax type)
		=> type.Alternatives.SelectMany(static alternative => alternative);

	private static IEnumerator<TypeTerm> Direct(Declaration declaration)
		=> Terms(declaration.Node.Type).GetEnumerator();

	// False when the types name more tags, counted through the names, than a document may have values.
	private bool Summarize(Declaration declaration)
	{
		foreach (TypeTerm term in Terms(declaration.Node.Type))
		{
			if (term.Kind == TermKind.Tag)
			{
				declaration.Tags.Add(term.Text);
				_tags++;
			}
			else if (Model.Named.TryGetValue(term, out Declaration? named))
			{
				declaration.Tags.UnionWith(named.Tags);
				_tags += named.Tags.Count;
			}

			if (_tags > limits.MaxNodes)
			{
				Report(declaration, DiagnosticCodes.GBLD0012, term.At, DiagnosticFactory.Text(limits.MaxNodes));
				return false;
			}
		}

		declaration.AcceptsStrings = declaration.Node.Type.Alternatives.Any(AcceptsStrings);
		declaration.TakesMaps = declaration.Node.Type.Alternatives.Any(alternative => Takes(alternative, static d => d.TakesMaps, TermKind.Map, TermKind.Record));
		declaration.TakesLists = declaration.Node.Type.Alternatives.Any(alternative => Takes(alternative, static d => d.TakesLists, TermKind.List));
		return true;
	}

	private bool Takes(IReadOnlyList<TypeTerm> alternative, Func<Declaration, bool> named, params ReadOnlySpan<TermKind> shapes)
	{
		foreach (TypeTerm term in alternative)
		{
			bool takes = term.Kind switch
			{
				TermKind.Length => true,
				TermKind.Bound => term.Text == "!=",
				TermKind.Named => Model.Named.TryGetValue(term, out Declaration? next) ? named(next) : term.Text == "any",
				_ => shapes.Contains(term.Kind),
			};
			if (!takes)
			{
				return false;
			}
		}

		return true;
	}

	private bool AcceptsStrings(IReadOnlyList<TypeTerm> alternative)
		=> alternative.All(term => term.Kind switch
		{
			TermKind.Literal or TermKind.Range => term.Low is LodeString,
			TermKind.Bound => term.Text == "!=" || term.Low is LodeString,
			TermKind.Pattern or TermKind.Length => true,
			TermKind.Named => term.Text is "any" or "string" || (Model.Named.TryGetValue(term, out Declaration? named) && named.AcceptsStrings),
			_ => false,
		});

	private void Report(Declaration declaration, string code, TextPosition at, string value)
		=> diagnostics.Add(declaration.Document.Report(code, at, value));
}
