// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Configures a NetTiller registration created by <c>AddNetTiller</c>.
/// </summary>
/// <remarks>
/// <para>
/// A builder is returned by both <c>AddNetTiller</c> overloads (<see cref="CoreNetTillerServiceCollectionExtensions"/>). It is the root of the builder family (<see cref="IFeatureBuilder"/>): it carries only the service
/// collection and the service key of the registration, so that extension methods can add services scoped to the same credential domain:
/// <see cref="NetTillerBuilderExtensions.ConfigureDrivers"/>, <see cref="NetTillerBuilderExtensions.UseOutputParser{T}"/>,
/// <see cref="NetTillerBuilderExtensions.UseCredentialProvider{T}"/>, <see cref="SecretDecoderBuilderExtensions.AddSecretDecoder{T}"/>, and the template registration <c>UseTextExtractTemplates</c>. The areas that
/// several packages supply items to are opened as scope builders (<see cref="FeatureScopeExtensions"/>).
/// </para>
/// <para>
/// The default implementation is internal; a registration is customized through these extension methods rather than by implementing the interface.
/// </para>
/// </remarks>
public interface INetTillerBuilder : IFeatureBuilder
{
}
