// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// The effects a consumer states for APIs that carry no declaration, read from the additional files named
/// <c>EffectCatalog*.txt</c>. A line is a documentation comment id of a type, method or property, a semicolon and the
/// kinds, separated by commas; empty lines and lines that start with <c>#</c> are skipped.
/// </summary>
internal sealed class ConsumerCatalog
{
	private const string PREFIX = "EffectCatalog";

	private const string EXTENSION = ".txt";

	private readonly Dictionary<string, DeclaredEffects> _entries = new(StringComparer.Ordinal);

	private readonly Dictionary<string, List<Diagnostic>> _problems = new(StringComparer.Ordinal);

	private ConsumerCatalog()
	{
	}

	/// <summary>
	/// Reads every catalogue among the additional files. A line that cannot be read adds no entry and becomes a problem.
	/// </summary>
	/// <param name="files">The additional files of the compilation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while reading.</param>
	/// <returns>The catalogue; empty when there is no catalogue file.</returns>
	public static ConsumerCatalog Read(ImmutableArray<AdditionalText> files, CancellationToken cancellationToken = default)
	{
		ConsumerCatalog catalog = new();

		foreach (AdditionalText file in files)
		{
			if (IsCatalog(file.Path) && file.GetText(cancellationToken) is { } text)
			{
				catalog.Add(file.Path, text);
			}
		}

		return catalog;
	}

	/// <summary>
	/// Gets the lines of a file that could not be read.
	/// </summary>
	/// <param name="path">The path of the additional file.</param>
	/// <returns>One diagnostic per line, or none.</returns>
	public IReadOnlyList<Diagnostic> ProblemsOf(string path) => _problems.TryGetValue(path, out List<Diagnostic>? problems) ? problems : [];

	/// <summary>
	/// Finds the effects the catalogue states for a member: its own entry and those of the types around it.
	/// </summary>
	/// <param name="member">The method or property.</param>
	/// <returns>The effects, or <see cref="DeclaredEffects.None"/> when the catalogue does not cover the member.</returns>
	public DeclaredEffects Find(ISymbol member)
	{
		if (_entries.Count == 0)
		{
			return DeclaredEffects.None;
		}

		DeclaredEffects effects = DeclaredEffects.None;

		for (ISymbol? symbol = member; symbol is not null and not INamespaceSymbol; symbol = symbol.ContainingType)
		{
			if (symbol.OriginalDefinition.GetDocumentationCommentId() is { } id && _entries.TryGetValue(id, out DeclaredEffects entry))
			{
				effects |= entry;
			}
		}

		return effects;
	}

	private static bool IsCatalog(string path)
	{
		string name = Path.GetFileName(path);

		return name.StartsWith(PREFIX, StringComparison.OrdinalIgnoreCase) && name.EndsWith(EXTENSION, StringComparison.OrdinalIgnoreCase);
	}

	private void Add(string path, SourceText text)
	{
		foreach (TextLine line in text.Lines)
		{
			string content = line.ToString().Trim();

			if (content.Length == 0 || content[0] == '#')
			{
				continue;
			}

			if (Parse(content, out string id, out DeclaredEffects effects) is { } reason)
			{
				if (!_problems.TryGetValue(path, out List<Diagnostic>? problems))
				{
					problems = [];
					_problems.Add(path, problems);
				}

				problems.Add(Diagnostic.Create(
					DiagnosticDescriptors.MalformedCatalogEntry,
					Location.Create(path, line.Span, text.Lines.GetLinePositionSpan(line.Span)),
					Path.GetFileName(path),
					line.LineNumber + 1,
					reason));
				continue;
			}

			_entries.TryGetValue(id, out DeclaredEffects earlier);
			_entries[id] = earlier | effects;
		}
	}

	private static string? Parse(string content, out string id, out DeclaredEffects effects)
	{
		effects = DeclaredEffects.None;
		string[] parts = content.Split(';');
		id = parts[0].Trim();

		if (parts.Length != 2)
		{
			return "expected 'id;Kind' or 'id;Kind,Kind'";
		}

		if (id.Length < 3 || id[1] != ':' || (id[0] != 'T' && id[0] != 'M' && id[0] != 'P'))
		{
			return $"'{id}' is not the documentation comment id of a type, method or property";
		}

		foreach (string part in parts[1].Split(','))
		{
			string name = part.Trim();

			// Enum.TryParse alone would accept a number or a list.
			if (!Enum.GetNames(typeof(DeclaredEffects)).Contains(name, StringComparer.Ordinal))
			{
				return $"'{name}' is not an effect kind";
			}

			effects |= (DeclaredEffects)Enum.Parse(typeof(DeclaredEffects), name);
		}

		return null;
	}
}
