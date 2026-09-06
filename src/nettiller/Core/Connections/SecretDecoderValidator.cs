// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Reports the problems of the secret decoders of a credential domain when the options of NetTiller are validated, so that a host that validates on start fails to start and every other host fails at the first use of the client.
/// </summary>
/// <remarks>
/// <para>
/// The problems are those of <see cref="SecretDecoders.Problems"/>: a scheme that two decoders of one place claim, and a scheme that breaks the grammar. They reach the host in the same failure of the validation as the problems of
/// the features (<see cref="FeatureValidator"/>), with fixed text. The scheme of a decoder that was registered by type is known only once the container has created it,
/// so, unlike the decoders that <c>AddSecretDecoder</c> records in the feature log when it is called, these problems are read here, from the decoders the domain would use: the shared ones for every domain, and the keyed ones for
/// the domain whose options are validated (the name of the options is the service key of the domain). The decoders are created by the container, so a decoder constructor must not read the options of NetTiller.
/// </para>
/// <para>
/// The validator is registered once, by the first call of <see cref="SecretDecoderBuilderExtensions.AddSecretDecoder{T}"/>.
/// </para>
/// </remarks>
/// <param name="provider">The service provider of the application, which holds the decoders.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<NetTillerOptions>, so it is not actually unused.")]
internal sealed class SecretDecoderValidator(IServiceProvider provider) : IValidateOptions<NetTillerOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, NetTillerOptions options)
	{
		IReadOnlyList<string> problems = SecretDecoders.Of(provider, string.IsNullOrEmpty(name) ? null : name).Problems;
		return problems.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(problems);
	}
}
