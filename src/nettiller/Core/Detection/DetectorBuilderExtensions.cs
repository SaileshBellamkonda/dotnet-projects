// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>
/// Extension methods that select the detector of device types of a NetTiller registration.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="INetTillerBuilder"/>. The detector is an exclusive seam of the credential domain: a domain has one, and a selection replaces the one the
/// domain had. A keyed builder selects for its service key only, and a keyed domain that selected none uses the detector of the default builder; the default one is <see cref="SignatureDeviceTypeDetector"/> over the
/// driver registry. Both methods record the selection in the feature log (<see cref="FeatureCatalog"/>) for the credential domain of the builder, under the owner of NetTiller.Core, with the name of the
/// implementation as the key. A later selection from the same builder replaces the earlier one, which is information and not a problem, whoever made the earlier selection.
/// </para>
/// </remarks>
public static class DetectorBuilderExtensions
{
	/// <summary>Uses <typeparamref name="T"/> as the detector of device types, in place of the detector the credential domain had.</summary>
	/// <typeparam name="T">The detector implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the credential domain.</b> The call removes every <see cref="IDeviceTypeDetector"/> registration of the credential domain of the builder, whoever made it, and registers this one. A keyed builder registers
	/// the detector for its service key only; a client of a keyed domain without a detector of its own falls back to the one of the default builder. The detector is read once, when the client of the domain is first
	/// resolved, so a call after that is not seen by it. The client runs the detector on a generic session of its credential domain
	/// (<see cref="INetTillerClient.DetectDeviceTypeAsync"/>); <see cref="SignatureDeviceTypeDetector"/> is the detector to build on.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseDeviceTypeDetector<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this INetTillerBuilder builder)
		where T : class, IDeviceTypeDetector
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (builder.Name is null)
		{
			builder.Services.RemoveAll<IDeviceTypeDetector>();
			builder.Services.AddSingleton<IDeviceTypeDetector, T>();
		}
		else
		{
			builder.Services.RemoveAllKeyed<IDeviceTypeDetector>(builder.Name);
			builder.Services.AddKeyedSingleton<IDeviceTypeDetector, T>(builder.Name);
		}

		FeatureOperations.Select(builder, FeatureOwners.CORE, FeatureSeams.DEVICE_TYPE_DETECTOR, FeatureNames.OfType(typeof(T)), FeatureScope.Domain);
		return builder;
	}

	/// <summary>Uses the <see cref="SignatureDeviceTypeDetector"/> over the driver registry as the detector of device types, in place of the detector the credential domain had.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the credential domain.</b> This is the detector that <c>AddNetTiller</c> registers when the application registered none; the call selects it again explicitly, for example after a package selected another detector
	/// and the host wants the signatures back. The rules are those of <see cref="UseDeviceTypeDetector{T}"/>. The detector reads the signatures of the <see cref="DeviceDriverRegistry"/> of the container, so it follows the drivers
	/// of the host, and the <see cref="TimeProvider"/> of the container.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseSignatureDetector(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (builder.Name is null)
		{
			builder.Services.RemoveAll<IDeviceTypeDetector>();
			builder.Services.AddSingleton<IDeviceTypeDetector>(CreateSignatureDetector);
		}
		else
		{
			builder.Services.RemoveAllKeyed<IDeviceTypeDetector>(builder.Name);
			builder.Services.AddKeyedSingleton<IDeviceTypeDetector>(builder.Name, static (provider, _) => CreateSignatureDetector(provider));
		}

		FeatureOperations.Select(builder, FeatureOwners.CORE, FeatureSeams.DEVICE_TYPE_DETECTOR, FeatureNames.OfType(typeof(SignatureDeviceTypeDetector)), FeatureScope.Domain);
		return builder;
	}

	/// <summary>Creates the signature detector of the container.</summary>
	/// <param name="provider">The service provider.</param>
	/// <returns>A detector over the driver registry and the clock of <paramref name="provider"/>.</returns>
	internal static SignatureDeviceTypeDetector CreateSignatureDetector(IServiceProvider provider) =>
		new(provider.GetRequiredService<DeviceDriverRegistry>(), provider.GetRequiredService<TimeProvider>());
}
