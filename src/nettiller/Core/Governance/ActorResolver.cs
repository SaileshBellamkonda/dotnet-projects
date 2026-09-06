// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Decides who the actor of a call is: the one the target names, else the one of the ambient scope, else the one the provider gives.
/// </summary>
/// <remarks>
/// <para>
/// The client asks once for each call, in the member that was called, after it has resolved the target and checked the request and before the credentials are looked up and before the policy. The first source that has an actor wins, and the later ones are not asked: a provider is called only
/// when the target and the ambient scope name nobody. A provider that throws fails the call (fail closed) with a <see cref="DeviceUnsupportedException"/> whose message holds the reason code <see cref="FAILED_CODE"/> and
/// nothing else; what it threw is not chained, because it may quote a name or a token. A fatal <see cref="OutOfMemoryException"/> is not caught.
/// </para>
/// </remarks>
internal static class ActorResolver
{
	/// <summary>The reason code of a provider that threw.</summary>
	internal const string FAILED_CODE = "actor.failed";

	/// <summary>The message of the refusal of a call whose actor could not be determined.</summary>
	internal const string FAILED_MESSAGE = "The actor of the request could not be determined (reason code: " + FAILED_CODE + "). Nothing was sent to the device.";

	/// <summary>Resolves the actor of a call.</summary>
	/// <param name="explicitActor">The actor that the target names, or <see langword="null"/>.</param>
	/// <param name="provider">The provider of the container, or <see langword="null"/> when none is registered.</param>
	/// <returns>The actor, or <see langword="null"/> when the caller is anonymous.</returns>
	/// <exception cref="DeviceUnsupportedException">The provider threw.</exception>
	internal static OperationActor? Resolve(OperationActor? explicitActor, IActorProvider? provider)
	{
		if (explicitActor is not null)
		{
			return explicitActor;
		}

		if (ActorScope.Current is { } ambient)
		{
			return ambient;
		}

		return provider is null ? null : Ask(provider);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a provider throws is a failure of the provider, which refuses the call; its text may quote a name or a token and is never passed on.")]
	private static OperationActor? Ask(IActorProvider provider)
	{
		try
		{
			return provider.GetActor();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			throw new DeviceUnsupportedException(FAILED_MESSAGE);
		}
	}
}
