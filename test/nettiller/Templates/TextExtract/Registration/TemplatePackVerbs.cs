// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Registration.TemplateProviderHosts;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Verbs written the way a template package outside NetTiller writes them: extension methods on the builder of a credential domain that add the providers of the package with <c>AddTemplateProvider</c>, so that a test can
/// add providers the way a package does, to the default domain and to keyed domains.
/// </summary>
internal static class TemplatePackVerbs
{
	/// <summary>The command that the second package covers and the first does not.</summary>
	internal const string THIRD_COMMAND = "show three";

	/// <summary>Adds the first package: one provider, labelled <c>a</c>, that covers the first and the second command.</summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <returns>The same builder.</returns>
	internal static INetTillerBuilder AddPackA(this INetTillerBuilder builder) => builder.AddTemplateProvider(Covering("a", FIRST_COMMAND, SECOND_COMMAND));

	/// <summary>Adds the second package: one provider, labelled <c>b</c>, that covers the first and the third command.</summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <returns>The same builder.</returns>
	internal static INetTillerBuilder AddPackB(this INetTillerBuilder builder) => builder.AddTemplateProvider(Covering("b", FIRST_COMMAND, THIRD_COMMAND));

	/// <summary>Adds a package that contributes one provider by type, <see cref="AlphaTemplateProvider"/>.</summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <returns>The same builder.</returns>
	internal static INetTillerBuilder AddPackX(this INetTillerBuilder builder) => builder.AddTemplateProvider<AlphaTemplateProvider>();

	/// <summary>Adds a package that contributes two providers by type, <see cref="AlphaTemplateProvider"/> and then <see cref="BetaTemplateProvider"/>.</summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <returns>The same builder.</returns>
	internal static INetTillerBuilder AddPackY(this INetTillerBuilder builder) => builder.AddTemplateProvider<AlphaTemplateProvider>().AddTemplateProvider<BetaTemplateProvider>();

	/// <summary>Adds a package that contributes a different provider for each credential domain: the default domain gets one that covers the first command, a keyed domain one that covers the second.</summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <returns>The same builder.</returns>
	internal static INetTillerBuilder AddPerDomainPack(this INetTillerBuilder builder) =>
		builder.AddTemplateProvider(Covering(builder.Name ?? "default", builder.Name is null ? FIRST_COMMAND : SECOND_COMMAND));
}
