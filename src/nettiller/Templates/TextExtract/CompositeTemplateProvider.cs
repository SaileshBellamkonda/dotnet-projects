// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// An <see cref="ITextExtractTemplateProvider"/> that asks several providers in order.
/// </summary>
/// <remarks>
/// <para>
/// For <see cref="Find"/>, the first provider that returns a lookup decides, even when that lookup failed: a broken override is visible and is never replaced silently by a later provider (a
/// template pack, for example). Only a provider that has no entry for the pair (<see langword="null"/>) lets the next one be asked.
/// </para>
/// <para>
/// For <see cref="GetTemplate"/>, the first provider that knows the name decides, whether its template parsed or not. A provider does not know a name when its result is the failed result with the single
/// diagnostic <see cref="DiagnosticCodes.TX2014"/>. When no provider knows the name, the result of the last provider is returned.
/// </para>
/// </remarks>
public sealed class CompositeTemplateProvider : ITextExtractTemplateProvider
{
	private readonly ITextExtractTemplateProvider[] _providers;

	/// <summary>Initializes a new instance of the <see cref="CompositeTemplateProvider"/> class.</summary>
	/// <param name="providers">The providers, in the order they are asked; the list is copied.</param>
	/// <exception cref="ArgumentNullException"><paramref name="providers"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="providers"/> is empty or holds a <see langword="null"/> entry.</exception>
	public CompositeTemplateProvider(IEnumerable<ITextExtractTemplateProvider> providers)
	{
		ArgumentNullException.ThrowIfNull(providers);

		List<ITextExtractTemplateProvider> copy = [];
		foreach (ITextExtractTemplateProvider? provider in providers)
		{
			if (provider is null)
			{
				throw new ArgumentException("A provider of the composite is null.", nameof(providers));
			}

			copy.Add(provider);
		}

		if (copy.Count == 0)
		{
			throw new ArgumentException("A composite needs at least one provider.", nameof(providers));
		}

		_providers = [.. copy];
	}

	/// <inheritdoc/>
	public LibraryLookup? Find(string platform, string command)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);

		foreach (ITextExtractTemplateProvider provider in _providers)
		{
			LibraryLookup? lookup = provider.Find(platform, command);
			if (lookup is not null)
			{
				return lookup;
			}
		}

		return null;
	}

	/// <inheritdoc/>
	public TemplateParseResult GetTemplate(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		TemplateParseResult result = _providers[0].GetTemplate(name);
		for (int i = 1; i < _providers.Length && TemplateResultRules.IsNotKnown(result); i++)
		{
			result = _providers[i].GetTemplate(name);
		}

		return result;
	}
}
