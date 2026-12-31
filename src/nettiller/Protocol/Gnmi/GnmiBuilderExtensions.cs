// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Gnmi;

/// <summary>
/// Extension methods that add the gNMI protocol to a credential domain of a NetTiller registration.
/// </summary>
/// <remarks>
/// gNMI is an endpoint protocol: it is offered beside the session protocol of the domain and selects none. The verb records itself for the credential domain of the builder on the management-capability seam, with the key
/// <c>gnmi</c> and the name of this assembly as the owner.
/// </remarks>
/// <example>
/// <code>
/// services.AddNetTiller("NetTiller")
///     .UseGnmiProtocol();
/// </code>
/// </example>
public static class GnmiBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Protocol.Gnmi";

	/// <summary>Adds gNMI to the credential domain.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>Calling the method again for the same domain adds nothing further.</remarks>
	public static INetTillerBuilder UseGnmiProtocol(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return builder.AddEndpointProtocol(OWNER, GnmiEndpoints.Gnmi);
	}
}
