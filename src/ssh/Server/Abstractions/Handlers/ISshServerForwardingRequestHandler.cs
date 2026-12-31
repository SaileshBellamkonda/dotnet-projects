// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// A handler of a channel request that asks a server to listen for a session, such as for agent or X11 forwarding. It
/// says what would be listened on, and the server judges and records it before and after the handler opens it.
/// </summary>
/// <remarks>
/// <para>
/// A server asks its authorization policies and applies the restrictions of the key to the channel request as to any
/// other. It then calls <see cref="DescribeForwarding"/>, asks the forwarding policies about what that returns, and the
/// approver where a policy holds it, and calls <see cref="ForwardAsync"/> only for what is allowed. What is refused,
/// opened or not opened is recorded in the audit trail; what cannot be recorded is closed again.
/// </para>
/// <para>
/// A handler asks no policy itself, and <see cref="ISshChannelRequestHandler.HandleAsync"/> refuses, so that nothing
/// listens unjudged.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshServerForwardingRequestHandler : ISshChannelRequestHandler
{
	/// <summary>Says what a request asks to have listened on, without opening anything.</summary>
	/// <param name="channel">The channel of the request.</param>
	/// <param name="request">The request, whose fields are untrusted.</param>
	/// <returns>
	/// What the forwarding policies are asked, or <see langword="null"/> where the request cannot be carried out at all;
	/// it is then refused without anybody being asked.
	/// </returns>
	SshForwardingContext? DescribeForwarding(ISshChannel channel, SshRequest request);

	/// <summary>Opens what a request asks for, which has been allowed, without serving it yet.</summary>
	/// <param name="channel">The channel of the request.</param>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns what was opened, which the server starts or disposes, or
	/// <see langword="null"/> where it could not be opened.
	/// </returns>
	ValueTask<ISshServerPendingForwarding?> ForwardAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default);

	/// <summary>Refuses a request that nobody judged.</summary>
	/// <param name="channel">The channel of the request.</param>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/>.</returns>
	[SuppressMessage("Design", "CA1033:Interface methods should be callable by child types", Justification = "No handler is to do otherwise.")]
	ValueTask<bool> ISshChannelRequestHandler.HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken) =>
		ValueTask.FromResult(false);
}
