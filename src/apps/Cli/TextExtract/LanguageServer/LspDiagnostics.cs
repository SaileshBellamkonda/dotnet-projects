// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.LanguageServer;

/// <summary>
/// The findings of one document of the editor, from its text alone.
/// </summary>
/// <remarks>
/// <para>
/// A document whose path has the extension of a catalog, in any case, is read as a catalog and gives the diagnostics of reading it.
/// The path of a URI is without its query and fragment. Every other document is read as a template with the default options of the engine and gives the diagnostics of reading and, when
/// reading found no error, the findings of the linter, which are those of the <c>lint</c> command. Findings are ordered by line,
/// then column, then code.
/// </para>
/// <para>
/// The engine counts lines and columns from 1 and columns in UTF-16 code units; the protocol counts from 0. A finding covers its
/// line from its column to the end; a finding without a line is on the first line and one without a column starts its line.
/// </para>
/// </remarks>
internal static class LspDiagnostics
{
	private const string SOURCE = "textextract";
	private const int ERROR = 1;
	private const int WARNING = 2;
	private const int INFORMATION = 3;

	private static readonly string _catalogExtension = Path.GetExtension(BundleNames.CATALOG_FILE);

	/// <summary>
	/// Reads and, for a template, lints a document.
	/// </summary>
	/// <param name="uri">The URI of the document; only the extension of its path is looked at, no file is read.</param>
	/// <param name="text">The whole text of the document.</param>
	/// <param name="cancellationToken">The token that cancels the work; it is observed while a template is linted.</param>
	/// <returns>The findings; empty when there is none.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	internal static IReadOnlyList<LspDiagnostic> Collect(string uri, string text, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(uri);
		ArgumentNullException.ThrowIfNull(text);

		IReadOnlyList<Diagnostic> findings = IsCatalog(uri)
			? TemplateCatalog.Parse(text).Diagnostics
			: ReadAndLint(text, cancellationToken);

		int[] lineLengths = LineLengths(text);
		return
		[
			.. findings
				.OrderBy(static finding => finding.Line)
				.ThenBy(static finding => finding.Column)
				.ThenBy(static finding => finding.Code, StringComparer.Ordinal)
				.Select(finding => Convert(finding, lineLengths)),
		];
	}

	/// <summary>
	/// Turns a diagnostic of the engine into one of the protocol.
	/// </summary>
	/// <param name="diagnostic">The diagnostic of the engine.</param>
	/// <param name="lineLengths">The length of each line of the document; at least one.</param>
	/// <returns>The diagnostic of the protocol; a place outside the document is moved to its nearest place.</returns>
	internal static LspDiagnostic Convert(Diagnostic diagnostic, IReadOnlyList<int> lineLengths)
	{
		ArgumentNullException.ThrowIfNull(lineLengths);

		int line = Math.Clamp(diagnostic.Line - 1, 0, lineLengths.Count - 1);
		int character = Math.Clamp(diagnostic.Column - 1, 0, lineLengths[line]);
		int severity = diagnostic.Severity switch
		{
			DiagnosticSeverity.Error => ERROR,
			DiagnosticSeverity.Warning => WARNING,
			_ => INFORMATION,
		};

		LspRange range = new(new LspPosition(line, character), new LspPosition(line, lineLengths[line]));
		return new LspDiagnostic(range, severity, diagnostic.Code, SOURCE, diagnostic.Message);
	}

	private static bool IsCatalog(string uri)
	{
		string path;
		if (Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed))
		{
			path = parsed.AbsolutePath;
		}
		else
		{
			int end = uri.AsSpan().IndexOfAny('?', '#');
			path = end < 0 ? uri : uri[..end];
		}

		return Path.GetExtension(path).Equals(_catalogExtension, StringComparison.OrdinalIgnoreCase);
	}

	private static List<Diagnostic> ReadAndLint(string text, CancellationToken cancellationToken)
	{
		TemplateParseResult parsed = TextExtractTemplate.Parse(text);
		List<Diagnostic> findings = [.. parsed.Diagnostics];
		if (parsed.Succeeded)
		{
			findings.AddRange(TemplateLinter.Lint(parsed.Template, cancellationToken));
		}

		return findings;
	}

	// The lines are those of the readers of the engine and of the protocol: a line feed, a carriage return or the two together end one.
	private static int[] LineLengths(string text)
	{
		List<int> lengths = [];
		int start = 0;
		int end = text.AsSpan().IndexOfAny('\r', '\n');
		while (end >= 0)
		{
			lengths.Add(end - start);
			start = end + (text.AsSpan(end).StartsWith("\r\n", StringComparison.Ordinal) ? 2 : 1);
			int next = text.AsSpan(start).IndexOfAny('\r', '\n');
			end = next < 0 ? -1 : start + next;
		}

		lengths.Add(text.Length - start);
		return [.. lengths];
	}
}
