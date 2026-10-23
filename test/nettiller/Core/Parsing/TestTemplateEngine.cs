// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// A template engine for the tests: a builder that keeps the packs it was given, a source that holds names only, and a parser that answers with its own name.
/// </summary>
internal sealed class TestTemplatesBuilder(IServiceCollection services, string? name, params IReadOnlyList<string> readableFormats) : ITemplatesBuilder
{
	public IServiceCollection Services { get; } = services;

	public string? Name { get; } = name;

	public IReadOnlyCollection<string> ReadableFormats { get; } = readableFormats;

	public List<TemplatePack> Packs { get; } = [];

	public ITemplatesBuilder AddPack(string owner, TemplatePack pack)
	{
		Packs.Add(pack);
		return this;
	}

	public ITemplatesBuilder RemovePack(string owner, string packId)
	{
		_ = Packs.RemoveAll(pack => pack.Id == packId);
		return this;
	}

	public ITemplatesBuilder UpdateTemplate(string owner, string platform, string templateName, string content) => this;

	public ITemplatesBuilder RemoveTemplate(string owner, string platform, string templateName) => this;
}

/// <summary>A source that lists names and opens an empty stream for each.</summary>
internal sealed class TestTemplateSource(params IReadOnlyList<string> names) : ITemplateSource
{
	public IReadOnlyCollection<string> Names { get; } = names;

	public Stream Open(string name) => Names.Contains(name) ? new MemoryStream() : throw new FileNotFoundException("No such resource.");
}

/// <summary>A parser that parses every output into one record whose only value is its own name, and keeps every call it was asked.</summary>
internal sealed class NamedParser(string name) : ICliOutputParser
{
	public List<(string Platform, string Command, string RawOutput, string? Hostname, string? TemplateName)> Calls { get; } = [];

	public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
	{
		Calls.Add((platform, command, rawOutput, hostname, templateName));
		return new ParseOutcome(
			ParseStatus.Parsed,
			[new ParsedRecord(new Dictionary<string, string> { ["engine"] = name }, new Dictionary<string, IReadOnlyList<string>>())]);
	}
}

/// <summary>A service that a parser factory reads from the container, to show which provider it was given.</summary>
internal sealed record ContainerMarker(string Text);

/// <summary>A list that counts how many times it is enumerated.</summary>
internal sealed class EnumerationCountingList<T>(IReadOnlyList<T> items) : IReadOnlyList<T>
{
	public int Enumerations { get; private set; }

	public int Count => items.Count;

	public T this[int index] => items[index];

	public IEnumerator<T> GetEnumerator()
	{
		Enumerations++;
		return items.GetEnumerator();
	}

	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>A list that holds one set of items the first time it is enumerated and another set at every later enumeration.</summary>
internal sealed class ChangingList<T>(IReadOnlyList<T> first, IReadOnlyList<T> later) : IReadOnlyList<T>
{
	private int _enumerations;

	public int Count => first.Count;

	public T this[int index] => first[index];

	public IEnumerator<T> GetEnumerator() => (_enumerations++ == 0 ? first : later).GetEnumerator();

	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
