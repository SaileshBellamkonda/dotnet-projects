// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Running;

namespace GoldBull.TextExtract;

/// <summary>
/// Several templates run over the same text, their records joined on key fields.
/// </summary>
/// <remarks>
/// <para>
/// A set of one template is that template. A set of two or more templates extracts with the first template, whose
/// records are the base rows, and adds to each row the columns of the later templates from the record with the same key
/// tuple, or the empty text when there is none. Every template must declare the same <c>key</c> fields, compared ignoring
/// case; the key field order of the first template defines the key tuple. A later non-key field that repeats the name of
/// an earlier column is ignored and reported as a warning when the set is created.
/// </para>
/// <para>
/// If a template fails, the set fails with that template's diagnostic and the templates after it do not run. The
/// diagnostics of a set carry the template name in <see cref="Diagnostic.Source"/> when the set was created with names.
/// A set of two or more templates cannot read a <see cref="TextReader"/> twice, so it reads the lines of the reader into
/// memory first.
/// </para>
/// <para>
/// The set is immutable and safe for concurrent use; each extraction owns its state.
/// </para>
/// </remarks>
/// <seealso cref="TemplateSetResult"/>
/// <seealso cref="TextExtractTemplate"/>
public sealed class TemplateSet : IExtractor
{
	private readonly TextExtractTemplate[] _templateArray;
	private readonly ReadOnlyCollection<TextExtractTemplate> _templates;
	private readonly string?[] _sources;

	private TemplateSet(string name, TextExtractTemplate[] templates, string?[] sources, SetLayout layout)
	{
		Name = name;
		_templateArray = templates;
		_templates = Array.AsReadOnly(templates);
		_sources = sources;
		Layout = layout;
	}

	/// <summary>
	/// Gets the name of the set.
	/// </summary>
	/// <value>The label given to <see cref="Create"/>.</value>
	public string Name { get; }

	/// <summary>
	/// Gets the templates of the set.
	/// </summary>
	/// <value>A read-only list in the order they were given; the first template provides the base rows.</value>
	public IReadOnlyList<TextExtractTemplate> Templates => _templates;

	/// <summary>
	/// Gets the names of the joined columns.
	/// </summary>
	/// <value>
	/// A read-only list: the fields of the first template, then, for each later template in order, its fields whose names
	/// are not yet present (ignoring case).
	/// </value>
	public IReadOnlyList<string> FieldNames => Layout.Columns.Names;

	/// <summary>
	/// Gets the description of each joined column.
	/// </summary>
	/// <value>
	/// A read-only list in the order of <see cref="FieldNames"/>. A column is described by the first template that has its
	/// name, compared ignoring case, which is the template whose field fills it; <see cref="ColumnDefinition.TemplateIndex"/>
	/// is the zero-based position of that template.
	/// </value>
	/// <remarks>
	/// <para>
	/// <see cref="ColumnDefinition.IsRequired"/> is the option of the providing template and applies to its records only. A
	/// row of the set without a partner in a later template holds the empty text in the columns of that template, even in a
	/// column that is a list or has a type.
	/// </para>
	/// </remarks>
	public IReadOnlyList<ColumnDefinition> Columns => Layout.Definitions;

	/// <summary>
	/// Builds every screen of every template of the set now, so that no extraction has to build one.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe before each rule of each template.</param>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled; the screens built before stay.</exception>
	/// <remarks>
	/// <para>
	/// The set does for each of its templates what <see cref="TextExtractTemplate.Prepare(CancellationToken)"/> does: it changes no result, a later
	/// call builds nothing more (and still throws for a cancelled token), and it is safe from several threads, also while the set extracts.
	/// </para>
	/// </remarks>
	public void Prepare(CancellationToken cancellationToken = default)
	{
		foreach (TextExtractTemplate template in TemplateArray)
		{
			template.Prepare(cancellationToken);
		}
	}

	/// <summary>
	/// Gets the templates as an array for the run; the array is never exposed or changed.
	/// </summary>
	internal TextExtractTemplate[] TemplateArray => _templateArray;

	/// <summary>
	/// Gets the columns of the set and the plan for joining the records.
	/// </summary>
	internal SetLayout Layout { get; }

	/// <summary>
	/// Creates a template set and validates its templates.
	/// </summary>
	/// <param name="name">A label for the set; it must not be blank.</param>
	/// <param name="templates">The templates, in the order they run; the first provides the base rows.</param>
	/// <param name="templateNames">
	/// The name of each template, used as <see cref="Diagnostic.Source"/>, with the same length as
	/// <paramref name="templates"/>; <see langword="null"/> creates an unnamed set, in which the diagnostics have no source
	/// and a message calls the templates <c>#1</c>, <c>#2</c>, ... by their position.
	/// </param>
	/// <returns>
	/// A result that holds the set when no error diagnostic was found, and in every case the diagnostics of the
	/// validation.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="name"/> or <paramref name="templates"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="name"/> is empty or blank, a template is <see langword="null"/>, an element of
	/// <paramref name="templateNames"/> is <see langword="null"/>, empty or blank, or <paramref name="templateNames"/> has a
	/// length different from that of <paramref name="templates"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// An empty list of templates is not an exception: it is the diagnostic TX2001. A set of one template needs no key and
	/// reports none of TX2002 to TX2004. Both lists are copied, so later changes by the caller do not affect the set.
	/// </para>
	/// </remarks>
	public static TemplateSetResult Create(
		string name,
		IReadOnlyList<TextExtractTemplate> templates,
		IReadOnlyList<string>? templateNames = null)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		TextExtractTemplate[] templateArray = new TextExtractTemplate[templates.Count];
		for (int i = 0; i < templateArray.Length; i++)
		{
			TextExtractTemplate? template = templates[i];
			if (template is null)
			{
				throw new ArgumentException("A template of the set is null.", nameof(templates));
			}

			templateArray[i] = template;
		}

		string?[] sources = new string?[templateArray.Length];
		if (templateNames is not null)
		{
			if (templateNames.Count != templateArray.Length)
			{
				throw new ArgumentException("The template names must have the same length as the templates.", nameof(templateNames));
			}

			for (int i = 0; i < sources.Length; i++)
			{
				string? templateName = templateNames[i];
				if (string.IsNullOrWhiteSpace(templateName))
				{
					throw new ArgumentException("A template name is null, empty or blank.", nameof(templateNames));
				}

				sources[i] = templateName;
			}
		}

		if (templateArray.Length == 0)
		{
			return new TemplateSetResult(null, Array.AsReadOnly([DiagnosticFactory.EmptySet()]));
		}

		List<Diagnostic> diagnostics = [];
		SetLayout? layout = SetBuilder.Build(templateArray, sources, diagnostics);
		IReadOnlyList<Diagnostic> result = Array.AsReadOnly(diagnostics.ToArray());
		if (layout is null)
		{
			return new TemplateSetResult(null, result);
		}

		return new TemplateSetResult(new TemplateSet(name, templateArray, sources, layout), result);
	}

	/// <summary>
	/// Extracts records from a text with every template of the set and joins them.
	/// </summary>
	/// <param name="text">The text to analyze; it is split into lines at LF, CR LF and lone CR.</param>
	/// <param name="options">The extraction options; <see langword="null"/> means <see cref="ExtractOptions.Default"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while the lines are processed.</param>
	/// <returns>The joined records, the diagnostics of the templates and the summed statistics.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <paramref name="options"/> is zero or negative.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	/// <remarks>
	/// <para>
	/// The templates run in order over the same text. A failed template fails the set and the templates after it do not
	/// run; the result then has no records and its diagnostics are those of every template that ran, ending with the
	/// error. Cancellation is observed before the first line and after every 64th line by each template.
	/// </para>
	/// </remarks>
	public ExtractResult Extract(string text, ExtractOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(text);

		ExtractOptions effective = ResolveOptions(options);
		return SetRun.Execute(this, text, effective, cancellationToken);
	}

	/// <summary>
	/// Extracts records from a span of characters with every template of the set and joins them.
	/// </summary>
	/// <param name="text">The text to analyze; it is copied into a string once for all templates.</param>
	/// <param name="options">The extraction options; <see langword="null"/> means <see cref="ExtractOptions.Default"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while the lines are processed.</param>
	/// <returns>The joined records, the diagnostics of the templates and the summed statistics.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <paramref name="options"/> is zero or negative.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	/// <remarks>
	/// <para>
	/// The result is the one that <see cref="Extract(string, ExtractOptions?, CancellationToken)"/> gives for the same
	/// text. A span longer than the input limit is not copied.
	/// </para>
	/// </remarks>
	public ExtractResult Extract(ReadOnlySpan<char> text, ExtractOptions? options = null, CancellationToken cancellationToken = default)
	{
		ExtractOptions effective = ResolveOptions(options);
		return SetRun.Execute(this, text, effective, cancellationToken);
	}

	/// <summary>
	/// Extracts records from a reader with every template of the set and joins them.
	/// </summary>
	/// <param name="reader">The reader to read; it is read to its end or until reading stops and is not disposed.</param>
	/// <param name="options">The extraction options; <see langword="null"/> means <see cref="ExtractOptions.Default"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while the reader is read and the lines are processed.</param>
	/// <returns>The joined records, the diagnostics of the templates and the summed statistics.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="reader"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <paramref name="options"/> is zero or negative.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	/// <remarks>
	/// <para>
	/// A set of one template streams the reader and behaves exactly like that template. A set of two or more templates
	/// reads the lines of the reader first, counting each line as its length plus one against the input limit; the first
	/// line that exceeds it fails the set with TX1002 at that line, with no source and zero statistics, and the rest of the
	/// reader is not read. A line over the line limit ends the reading as well: the templates run over the lines before it,
	/// and the first one that reaches it fails with TX1003. The reader is read as
	/// <see cref="TextExtractTemplate.Extract(TextReader, ExtractOptions?, CancellationToken)"/> reads it: through
	/// <see cref="TextReader.Read(char[], int, int)"/>, or through <see cref="TextReader.ReadLine"/> when it gives its text only
	/// line by line, and it may be consumed up to 4,096 characters past the line that ends reading. The memory needed is
	/// proportional to the size of the input. Cancellation is observed before the first line and after every 64th line read.
	/// </para>
	/// </remarks>
	public ExtractResult Extract(TextReader reader, ExtractOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(reader);

		ExtractOptions effective = ResolveOptions(options);
		return SetRun.Execute(this, reader, effective, cancellationToken);
	}

	/// <summary>
	/// Extracts records from a reader with every template of the set and joins them, reading the reader asynchronously.
	/// </summary>
	/// <param name="reader">The reader to read; it is read to its end or until reading stops and is not disposed.</param>
	/// <param name="options">The extraction options; <see langword="null"/> means <see cref="ExtractOptions.Default"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while the reader is read and the lines are processed.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the joined records, the diagnostics of the templates and the summed statistics.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="reader"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <paramref name="options"/> is zero or negative.
	/// </exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter; the
	/// token is also handed to <see cref="TextReader.ReadAsync(Memory{char}, CancellationToken)"/>, through which the
	/// reader is read. A cancelled call completes as canceled, with an <see cref="OperationCanceledException"/>, and never
	/// yields a partial result. The arguments are checked before any work, so an invalid argument throws from the call
	/// itself and not from the task. The matching work is synchronous. The reading rules are those of
	/// <see cref="Extract(TextReader, ExtractOptions?, CancellationToken)"/>; a reader that is read line by line is read
	/// through <see cref="TextReader.ReadLineAsync(CancellationToken)"/>, which is handed the token as well.
	/// </para>
	/// </remarks>
	public Task<ExtractResult> ExtractAsync(TextReader reader, ExtractOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(reader);

		ExtractOptions effective = ResolveOptions(options);
		return SetRun.ExecuteAsync(this, reader, effective, cancellationToken);
	}

	/// <summary>
	/// Gets the name that is stored as the source of the diagnostics of a template.
	/// </summary>
	/// <param name="index">The zero-based position of the template.</param>
	/// <returns>The name given to <see cref="Create"/>, or <see langword="null"/> in an unnamed set.</returns>
	internal string? SourceOf(int index) => _sources[index];

	private static ExtractOptions ResolveOptions(ExtractOptions? options)
	{
		ExtractOptions effective = options ?? ExtractOptions.Default;
		effective.Validate();
		return effective;
	}
}
