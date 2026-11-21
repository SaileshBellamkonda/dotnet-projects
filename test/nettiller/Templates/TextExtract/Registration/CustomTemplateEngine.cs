// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// A second template engine for the tests, written the way a package outside NetTiller writes one: a verb on the builder that registers a <see cref="TemplateEngineRegistration"/> with the one route that Core offers, and a parser
/// that answers every call with a record that names the engine.
/// </summary>
internal static class CustomTemplateEngine
{
	/// <summary>The owner that the custom engine registers under.</summary>
	internal const string OWNER = "Contoso.Engine";

	/// <summary>The key of the record that a parser of the custom engine returns.</summary>
	internal const string ENGINE_FIELD = "engine";

	/// <summary>Registers a custom engine that reads <paramref name="format"/> and serves <paramref name="platforms"/>, with no packs.</summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <param name="format">The content format that the engine reads; it is also the text that its parser answers with.</param>
	/// <param name="platforms">The platforms that the engine serves.</param>
	/// <returns>The same builder.</returns>
	internal static INetTillerBuilder UseCustomEngineTemplates(this INetTillerBuilder builder, string format, params IReadOnlyList<string> platforms)
	{
		ArgumentNullException.ThrowIfNull(builder);

		TemplateEngineRegistration registration = new(format, platforms, OWNER, _ => new NamedParser(format));
		registration.AddTo(new FakeTemplatesBuilder(builder.Services, builder.Name, format), []);
		return builder;
	}

	/// <summary>Reads the answer of a custom engine from an outcome.</summary>
	/// <param name="outcome">An outcome of a parser of the custom engine.</param>
	/// <returns>The format that the engine reads.</returns>
	internal static string AnswerOf(ParseOutcome outcome)
	{
		ArgumentNullException.ThrowIfNull(outcome);

		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		return Assert.Single(outcome.Records).Values[ENGINE_FIELD];
	}
}

/// <summary>A builder that holds the packs it is given and does nothing else; the custom engine passes it to <see cref="TemplateEngineRegistration.AddTo"/>.</summary>
internal sealed class FakeTemplatesBuilder(IServiceCollection services, string? name, params IReadOnlyList<string> readableFormats) : ITemplatesBuilder
{
	public IServiceCollection Services { get; } = services;

	public string? Name { get; } = name;

	public IReadOnlyCollection<string> ReadableFormats { get; } = readableFormats;

	public ITemplatesBuilder AddPack(string owner, TemplatePack pack) => this;

	public ITemplatesBuilder RemovePack(string owner, string packId) => this;

	public ITemplatesBuilder UpdateTemplate(string owner, string platform, string templateName, string content) => this;

	public ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName) => this;
}

/// <summary>A parser that parses every output into one record whose only value is the name of its engine.</summary>
internal sealed class NamedParser(string name) : ICliOutputParser
{
	/// <inheritdoc/>
	public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
		new(
			ParseStatus.Parsed,
			[new ParsedRecord(new Dictionary<string, string> { [CustomTemplateEngine.ENGINE_FIELD] = name }, new Dictionary<string, IReadOnlyList<string>>())]);
}

/// <summary>A template source that holds no template.</summary>
internal sealed class EmptyTemplateSource : ITemplateSource
{
	/// <inheritdoc/>
	public IReadOnlyCollection<string> Names { get; } = [];

	/// <inheritdoc/>
	public Stream Open(string name) => throw new FileNotFoundException("No such resource.");
}

/// <summary>The packs that the tests give to the builder.</summary>
internal static class EnginePacks
{
	/// <summary>The id of the content format of TextExtract, written as the literal that a package outside this assembly writes.</summary>
	internal const string TEXTEXTRACT_FORMAT = "textextract";

	/// <summary>Builds a pack with one variant in the format of TextExtract.</summary>
	/// <param name="id">The id of the pack.</param>
	/// <param name="platforms">The platforms of the pack.</param>
	/// <returns>The pack.</returns>
	internal static TemplatePack Readable(string id, params IReadOnlyList<string> platforms) => In(TEXTEXTRACT_FORMAT, id, platforms);

	/// <summary>Builds a pack with one variant in the given format.</summary>
	/// <param name="format">The format of the variant.</param>
	/// <param name="id">The id of the pack.</param>
	/// <param name="platforms">The platforms of the pack.</param>
	/// <returns>The pack.</returns>
	internal static TemplatePack In(string format, string id, params IReadOnlyList<string> platforms) => new(id, platforms, [new TemplateVariant(format, 1, new EmptyTemplateSource())]);
}
