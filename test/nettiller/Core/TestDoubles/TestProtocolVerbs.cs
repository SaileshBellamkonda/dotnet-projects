// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The verb that the tests of this assembly use to give a credential domain the session protocol they stand in for, when the test replaces the session factory and so needs no transport factory.
/// </summary>
/// <remarks>
/// <para>
/// A call is refused when its credential domain selected no session protocol, so a container built for a test selects one. The real verbs (<c>UseSshProtocol</c>, <c>UseTelnetProtocol</c>) also register a transport factory and
/// the options of their package; a test with a double of the session factory needs only the description of the protocol, which this verb registers for the credential domain of the builder.
/// </para>
/// </remarks>
internal static class TestProtocolVerbs
{
	/// <summary>Registers the description of an SSH-like protocol for the credential domain of the builder, unless the domain already has a description.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder UseSshLikeProtocol(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (builder.Name is null)
		{
			builder.Services.TryAddSingleton(TransportDescriptor.ForSshLike());
		}
		else
		{
			builder.Services.TryAddKeyedSingleton(builder.Name, TransportDescriptor.ForSshLike());
		}

		return builder;
	}
}
