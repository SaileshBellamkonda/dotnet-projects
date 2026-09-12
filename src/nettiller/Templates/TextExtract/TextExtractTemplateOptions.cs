// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Selects the template sources of <see cref="NetTillerTextExtractBuilderExtensions.UseTextExtractTemplates"/>, the match timeout of the templates, and the limits and the strictness of an extraction.
/// </summary>
/// <remarks>
/// <para>
/// The sources are consulted in a fixed order: the <see cref="TemplateDirectory"/>, then the <see cref="Providers"/> in the order they were added, then the providers that plugins and the host added with
/// <see cref="NetTillerTextExtractBuilderExtensions.AddTemplateProvider(INetTillerBuilder, ITextExtractTemplateProvider)"/> in the order they were added, then the template packs of the host. For a
/// platform and a command the first source that has an entry decides, even when its templates are broken, so an override is never replaced silently by a pack. The engine holds no template of its own: with no
/// source at all the registration is valid and every lookup finds nothing.
/// </para>
/// <para>
/// The registration reads the options once, when <c>UseTextExtractTemplates</c> returns; changing the instance afterwards has no effect.
/// </para>
/// </remarks>
public sealed class TextExtractTemplateOptions
{
	/// <summary>Gets or sets a directory that holds <c>index.textextract-catalog</c> and one <c>&lt;name&gt;.textextract</c> file per template; it is consulted first.</summary>
	/// <value>The directory, or <see langword="null"/>, empty or blank for none. The default is <see langword="null"/>.</value>
	/// <remarks>
	/// A directory that does not exist makes the registration fail with a <see cref="DirectoryNotFoundException"/> when the provider is first created, which is when the parser is first resolved; with <see cref="ValidateOnStart"/> the start of
	/// the host fails for it before that. The provider reads the catalog and the templates it names at the first lookup, or at the start of the host, and keeps them (see <see cref="DirectoryTemplateProvider"/>). A host that wants to reload a
	/// directory creates a <see cref="DirectoryTemplateProvider"/> itself, adds it to <see cref="Providers"/> and calls <see cref="DirectoryTemplateProvider.Reload"/> on it.
	/// </remarks>
	public string? TemplateDirectory { get; set; }

	/// <summary>Gets or sets a value indicating whether the start of the host validates the <see cref="TemplateDirectory"/>.</summary>
	/// <value><see langword="false"/> by default.</value>
	/// <remarks>
	/// <para>
	/// With <see langword="true"/> the start of the host reads the catalog of the directory and every template that it names, with <see cref="MatchTimeout"/>. A missing directory or catalog, a file that cannot be read, or an error of the
	/// catalog, of a named template or of the set of an entry fails the start with an <c>OptionsValidationException</c> whose failure names the files, the diagnostic codes and the positions, and no text of a template. What was read is what the
	/// directory then serves. Without a <see cref="TemplateDirectory"/> the value has no effect, and <see cref="Providers"/> and template packs are not validated.
	/// </para>
	/// <para>
	/// The check is part of the validation of options on start (<c>ValidateOnStart</c>), which a Generic Host runs before it starts its services; a container that is built and used without being started as a host checks nothing.
	/// </para>
	/// </remarks>
	public bool ValidateOnStart { get; set; }

	/// <summary>Gets or sets the regex match timeout of the templates that the directory reads.</summary>
	/// <value>
	/// The timeout, or <see langword="null"/> for the default of the engine. A value must be greater than zero and at most 2,147,483,646 milliseconds; <see cref="Timeout.InfiniteTimeSpan"/> is not
	/// allowed. The default is <see langword="null"/>.
	/// </value>
	/// <remarks>The timeout belongs to the template and is fixed when it is read. A provider in <see cref="Providers"/> keeps the timeout it was built with.</remarks>
	public TimeSpan? MatchTimeout { get; set; }

	/// <summary>Gets or sets the size limits of every extraction of the parser.</summary>
	/// <value>The limits; <see cref="ExtractLimits.Default"/> by default. The value cannot be <see langword="null"/>, and every limit must be greater than zero.</value>
	/// <remarks>
	/// An output that exceeds a limit is a <see cref="ParseStatus.Failed"/> outcome whose error text names the code of the limit (<c>TX1002</c> for the input, <c>TX1003</c> for a line, <c>TX1004</c> for the records)
	/// and quotes no output.
	/// </remarks>
	public ExtractLimits Limits { get; set; } = ExtractLimits.Default;

	/// <summary>Gets or sets a value indicating whether a text that is not valid for the type of its field fails the parse.</summary>
	/// <value>
	/// <see langword="false"/> by default: the text stays in <see cref="ParsedRecord.Values"/> and its typed value is absent. <see langword="true"/> makes the first such text a <see cref="ParseStatus.Failed"/> outcome whose error text names
	/// the code <c>TX1102</c>.
	/// </value>
	public bool StrictTypes { get; set; }

	/// <summary>Gets the providers of the consumer, consulted after the directory and before the template packs.</summary>
	/// <value>A list that starts empty. This is how a consumer adds templates without a directory, for example from memory with a <see cref="LibraryTemplateProvider"/>.</value>
	public IList<ITextExtractTemplateProvider> Providers { get; } = [];
}
