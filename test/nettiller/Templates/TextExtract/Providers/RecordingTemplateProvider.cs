// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// A provider double that forwards to another provider and records every call and answer, so that a test can tell whether and in which order a provider was asked.
/// </summary>
/// <param name="label">The label that the provider writes into the shared log when it is asked.</param>
/// <param name="inner">The provider that answers.</param>
/// <param name="log">A log shared by several recording providers, which receives the label for every call; <see langword="null"/> for none.</param>
internal sealed class RecordingTemplateProvider(string label, ITextExtractTemplateProvider inner, ConcurrentQueue<string>? log = null) : ITextExtractTemplateProvider
{
	private readonly ConcurrentQueue<(string Platform, string Command)> _finds = new();
	private readonly ConcurrentQueue<string> _names = new();
	private readonly ConcurrentQueue<TemplateParseResult> _results = new();

	/// <summary>Gets the number of calls to <see cref="Find"/>.</summary>
	internal int FindCount => _finds.Count;

	/// <summary>Gets the number of calls to <see cref="GetTemplate"/>.</summary>
	internal int GetTemplateCount => _names.Count;

	/// <summary>Gets the platform and command of the calls to <see cref="Find"/>, in order.</summary>
	internal IReadOnlyList<(string Platform, string Command)> Finds => [.. _finds];

	/// <summary>Gets the names of the calls to <see cref="GetTemplate"/>, in order.</summary>
	internal IReadOnlyList<string> Names => [.. _names];

	/// <summary>Gets the results that <see cref="GetTemplate"/> returned, in order.</summary>
	internal IReadOnlyList<TemplateParseResult> Results => [.. _results];

	/// <inheritdoc/>
	public LibraryLookup? Find(string platform, string command)
	{
		_finds.Enqueue((platform, command));
		log?.Enqueue(label);
		return inner.Find(platform, command);
	}

	/// <inheritdoc/>
	public TemplateParseResult GetTemplate(string name)
	{
		_names.Enqueue(name);
		log?.Enqueue(label);
		TemplateParseResult result = inner.GetTemplate(name);
		_results.Enqueue(result);
		return result;
	}
}
