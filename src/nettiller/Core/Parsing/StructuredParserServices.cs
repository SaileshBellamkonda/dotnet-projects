// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// Builds the chain of a credential domain from the services that the domain registered.
/// </summary>
/// <remarks>
/// <para>
/// The chain of a keyed domain holds the structured parsers registered for its key and those registered without a key (a parser package is added once and serves every domain), ordered by
/// priority, plus the adapter of the <see cref="ICliOutputParser"/> of the domain, which is resolved like the session's: the one registered for the key, otherwise the unkeyed one.
/// </para>
/// <para>
/// A parser type is in a chain once. A plugin that is added to the default builder and to a keyed one registers its parser without a key and for the key, and both registrations serve the keyed domain; the chain keeps
/// the first one it meets, the keyed registration, and skips the other, as the transcript sinks of a domain are kept one for each type. Two registrations of one type that a host made by instance are one parser too.
/// </para>
/// </remarks>
internal static class StructuredParserServices
{
	/// <summary>Creates the chain of a credential domain.</summary>
	/// <param name="provider">The service provider of the application.</param>
	/// <param name="key">The service key of the domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The chain.</returns>
	internal static StructuredOutputParserChain CreateChain(IServiceProvider provider, string? key)
	{
		List<IStructuredOutputParser> parsers = [];
		if (key is not null)
		{
			AddNewTypes(parsers, provider.GetKeyedServices<IStructuredOutputParser>(key));
		}

		AddNewTypes(parsers, provider.GetServices<IStructuredOutputParser>());

		ICliOutputParser? cli = key is null
			? provider.GetService<ICliOutputParser>()
			: provider.GetKeyedService<ICliOutputParser>(key) ?? provider.GetService<ICliOutputParser>();
		if (cli is not null)
		{
			parsers.Add(new CliOutputParserAdapter(cli, provider.GetService<DeviceDriverRegistry>()));
		}

		return new StructuredOutputParserChain(parsers, provider.GetService<StructuredParseLimits>(), provider.GetService<TimeProvider>());
	}

	private static void AddNewTypes(List<IStructuredOutputParser> parsers, IEnumerable<IStructuredOutputParser> candidates)
	{
		foreach (IStructuredOutputParser candidate in candidates)
		{
			Type type = candidate.GetType();
			if (!parsers.Exists(parser => parser.GetType() == type))
			{
				parsers.Add(candidate);
			}
		}
	}
}
