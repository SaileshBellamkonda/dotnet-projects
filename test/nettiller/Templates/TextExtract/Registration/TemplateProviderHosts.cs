// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// The names, providers and helpers that the tests of <c>AddTemplateProvider</c> share: providers whose records say which provider made them, and the lookup of the parser that a credential domain uses.
/// </summary>
internal static class TemplateProviderHosts
{
	/// <summary>The platform of the providers that <see cref="SampleTemplates.Identifying"/> builds in these tests.</summary>
	internal const string PLATFORM = "acme_os";

	/// <summary>The first command that a provider covers.</summary>
	internal const string FIRST_COMMAND = "show one";

	/// <summary>The second command that a provider covers.</summary>
	internal const string SECOND_COMMAND = "show two";

	/// <summary>The service key of a credential domain.</summary>
	internal const string LAB = "lab";

	/// <summary>The service key of another credential domain.</summary>
	internal const string OTHER = "other";

	/// <summary>A command that no provider of these tests covers, so that every provider of a composition is asked.</summary>
	internal const string UNKNOWN_COMMAND = "show nothing";

	/// <summary>Builds a provider that covers commands of <see cref="PLATFORM"/> and tells in every record which provider it is.</summary>
	/// <param name="label">The label of the provider; it is the key of the one field of its records.</param>
	/// <param name="commands">The commands that the provider covers.</param>
	/// <returns>The provider.</returns>
	internal static LibraryTemplateProvider Covering(string label, params IReadOnlyList<string> commands) => SampleTemplates.Identifying(label, PLATFORM, commands);

	/// <summary>Parses a short output for a command of <see cref="PLATFORM"/>.</summary>
	/// <param name="parser">The parser.</param>
	/// <param name="command">The command.</param>
	/// <returns>The outcome.</returns>
	internal static ParseOutcome Parse(ICliOutputParser parser, string command) => parser.TryParse(PLATFORM, command, "x\n");

	/// <summary>Gets the label of the provider that made the record of an outcome.</summary>
	/// <param name="outcome">An outcome that was parsed with a provider of <see cref="Covering"/>.</param>
	/// <returns>The label.</returns>
	internal static string LabelOf(ParseOutcome outcome)
	{
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		return Assert.Single(Assert.Single(outcome.Records).Values.Keys);
	}

	/// <summary>Gets the parser that the client of a credential domain uses: the keyed one, or else the default one.</summary>
	/// <param name="provider">The container.</param>
	/// <param name="key">The service key of the domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The parser.</returns>
	internal static ICliOutputParser ParserOf(IServiceProvider provider, string? key) =>
		(key is null ? null : provider.GetKeyedService<ICliOutputParser>(key)) ?? provider.GetRequiredService<ICliOutputParser>();

	/// <summary>Builds a container with the services as they are and the shared log.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="log">The log that the logging providers write to; it is registered as a service.</param>
	/// <returns>The container; the caller disposes it.</returns>
	internal static ServiceProvider Build(ServiceCollection services, ConcurrentQueue<string>? log = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		if (log is not null)
		{
			_ = services.AddSingleton(log);
		}

		return services.BuildServiceProvider();
	}
}
