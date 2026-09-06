// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tells the client who is calling when neither the target nor an ambient scope names the actor: the seam of a host that knows the identity of the caller, or of the service that runs a product step.
/// </summary>
/// <remarks>
/// <para>
/// Select a provider with <c>UseActorProvider</c> on the builder (<see cref="NetTillerBuilderExtensions.UseActorProvider{T}"/>); the container has one, shared by every credential domain. The client asks it once for each call, at the
/// entry of the client member and before the credentials are looked up, only when <see cref="DeviceTarget.Actor"/> is not set and no <see cref="ActorScope"/> is active. The answer travels on the
/// <see cref="DeviceOperationContext"/> of the call (<see cref="DeviceOperationContext.Actor"/>) and on the <see cref="PolicyContext"/> that the command policies receive, so the policy, the approval hooks and the filters of one call see
/// the same actor.
/// </para>
/// <para>
/// <b>Every member asks.</b> The provider is asked by every member of the client that runs an operation, not only by those that send a command of the caller: a command, a batch (an empty one too), a configuration send or
/// read, a caller-defined operation, the detection of the device type, the opening of a session, a file transfer and the health probe (<see cref="INetTillerClient.TestConnectionAsync"/>). A provider that cannot answer outside a
/// request, for example because it reads the identity of the current request, refuses an empty batch as it refuses any other call, and makes a health probe throw a <see cref="DeviceUnsupportedException"/> instead of
/// returning a failed probe result.
/// </para>
/// <para>
/// <b>Where it helps.</b> The steps and activities of the product carry no caller identity on their requests, and neither the workflow engine nor the Durable Task Framework hands one to the worker that runs them, so they are
/// attributed only through this seam: a provider that returns a constant identity of the worker, or one that looks the caller up where the step runs. A host that wants an ambient identity in its own process implements the provider over its
/// own <c>AsyncLocal</c> or <c>IHttpContextAccessor</c>.
/// </para>
/// <para>
/// <b>The contract.</b> The provider is a singleton that is called from any thread, so it must be safe for concurrent calls. It is synchronous and must not block: it is called on the path of every operation. Returning
/// <see langword="null"/> means the caller is anonymous (a policy may still refuse anonymous callers). A provider that throws fails the call, before anything is opened: the client refuses the request with a
/// <see cref="DeviceUnsupportedException"/> whose message is fixed text with the reason code <c>actor.failed</c>, and what the provider threw is neither chained nor logged.
/// </para>
/// </remarks>
/// <seealso cref="OperationActor"/>
/// <seealso cref="ActorScope"/>
public interface IActorProvider
{
	/// <summary>Gets the actor of the operation that is starting.</summary>
	/// <returns>The actor, or <see langword="null"/> when the caller is anonymous.</returns>
	OperationActor? GetActor();
}
