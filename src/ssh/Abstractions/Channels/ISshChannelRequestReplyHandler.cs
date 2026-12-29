// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// A request handler that is also told when the answer to a request is on its way.
/// </summary>
/// <remarks>
/// <para>
/// What a handler sends on the channel from <see cref="Replied"/> on follows the answer. A handler that starts a program
/// should let it end, and close the channel, only after that call: a channel closed earlier can take no answer any more,
/// so the peer never learns that its request succeeded.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 5.3 and 5.4.
/// </para>
/// </remarks>
public interface ISshChannelRequestReplyHandler : ISshChannelRequestHandler
{
	/// <summary>Says that a request given to <see cref="ISshChannelRequestHandler.HandleAsync"/> has been answered.</summary>
	/// <param name="channel">The channel it arrived on.</param>
	/// <param name="request">The request.</param>
	/// <param name="succeeded">
	/// The result of the handling; <see langword="false"/> also when it threw.
	/// </param>
	/// <remarks>
	/// <para>
	/// It is called once after each call of <see cref="ISshChannelRequestHandler.HandleAsync"/>: when the reply is
	/// queued, or when it is clear that none is sent, because none was wanted or the channel or the connection ended
	/// first.
	/// </para>
	/// <para>
	/// It runs on a thread of the pool and nothing waits for it, so it holds up neither the connection nor the requests
	/// that follow, and can run while one of them is handled. An exception is logged and otherwise ignored. A call that
	/// has not returned counts as an unanswered request of its channel towards
	/// <see cref="Models.SshLimits.MaximumPendingChannelRequests"/>.
	/// </para>
	/// </remarks>
	void Replied(ISshChannel channel, SshRequest request, bool succeeded);
}
