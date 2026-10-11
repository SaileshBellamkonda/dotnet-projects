// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Shared;

/// <summary>
/// A template source for a <see cref="TemplateLibrary"/> that answers from a table of template texts, answers <see langword="null"/>
/// for every other name, records the names it was asked for in order, can be made to throw the first time it is asked for a name and
/// reports every call to a hook (called outside of the lock of the recorder, so that the hook may call back into the library).
/// </summary>
internal sealed class RecordingSource
{
	private readonly Dictionary<string, string> _texts = new(StringComparer.Ordinal);
	private readonly HashSet<string> _throwOnFirstCall = new(StringComparer.Ordinal);
	private readonly List<string> _calls = [];
	private readonly Lock _lock = new();

	/// <summary>Gets or sets a hook called after a call was recorded and before it is answered, with the name and the number of calls for that name so far (1 for the first).</summary>
	internal Action<string, int>? OnCall { get; set; }

	/// <summary>Gets the names the source was asked for, in order, the calls that threw included.</summary>
	internal IReadOnlyList<string> Calls
	{
		get
		{
			lock (_lock)
			{
				return [.. _calls];
			}
		}
	}

	/// <summary>Adds the text that the source returns for a name.</summary>
	/// <param name="name">The template name.</param>
	/// <param name="text">The template text as written in a raw string literal.</param>
	/// <returns>This source.</returns>
	internal RecordingSource Add(string name, string text)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(text);
		_texts[name] = Fence(text);
		return this;
	}

	/// <summary>Makes the source throw an <see cref="InvalidOperationException"/> the first time it is asked for a name.</summary>
	/// <param name="name">The template name.</param>
	/// <returns>This source.</returns>
	internal RecordingSource ThrowOnFirstCall(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		_throwOnFirstCall.Add(name);
		return this;
	}

	/// <summary>Counts the calls for a name.</summary>
	/// <param name="name">The template name.</param>
	/// <returns>The number of calls.</returns>
	internal int CountOf(string name)
	{
		lock (_lock)
		{
			return _calls.Count(call => string.Equals(call, name, StringComparison.Ordinal));
		}
	}

	/// <summary>Answers a name: the text added for it, or <see langword="null"/>.</summary>
	/// <param name="name">The template name.</param>
	/// <returns>The text, or <see langword="null"/>.</returns>
	internal string? Read(string name)
	{
		int ordinal;
		lock (_lock)
		{
			_calls.Add(name);
			ordinal = _calls.Count(call => string.Equals(call, name, StringComparison.Ordinal));
		}

		OnCall?.Invoke(name, ordinal);
		if (ordinal == 1 && _throwOnFirstCall.Contains(name))
		{
			throw new InvalidOperationException("The template source failed for '" + name + "'.");
		}

		return _texts.TryGetValue(name, out string? text) ? text : null;
	}

	/// <summary>Creates a library over a catalog text that reads its templates from this source.</summary>
	/// <param name="catalog">The catalog text as written in a raw string literal; it must be valid.</param>
	/// <param name="options">The template options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The library.</returns>
	internal TemplateLibrary CreateLibrary(string catalog, TemplateOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(catalog);
		CatalogParseResult parsed = TemplateCatalog.Parse(Fence(catalog));
		Assert.True(parsed.Succeeded, "Unexpected diagnostics: " + DiagnosticFormat.Describe(parsed.Diagnostics));
		Assert.NotNull(parsed.Catalog);
		return new TemplateLibrary(parsed.Catalog, Read, options);
	}
}
