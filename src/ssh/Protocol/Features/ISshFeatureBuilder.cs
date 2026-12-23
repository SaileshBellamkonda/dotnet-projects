// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The base of the builders that features are added, removed and changed on.
/// </summary>
/// <remarks>
/// <para>
/// A verb is an extension method on a builder. It checks its arguments first, records what it does in the feature log
/// and registers what the item needs. A package writes verbs of its own with <see cref="SshFeatureOperations"/>, the
/// same way the libraries do.
/// </para>
/// <para>
/// The <c>owner</c> a verb takes is recorded and tells two packages apart when both add one name; it is not a
/// permission. A removal takes an item out whoever added it, which is how a host removes a built-in, and the log records
/// who removed it. What goes is what that item registered, never a service other items use.
/// </para>
/// <para>
/// Builders are for set-up only: they are not thread-safe, and a verb called after the container is built throws.
/// </para>
/// <para>
/// What a verb registers is a service of the public contract of the item, such as <see cref="ISshAuditSink"/>: an
/// unkeyed service for the unnamed builder, and for a named one a keyed service with the name as its key. A handler,
/// subsystem or forwarding item of a client or a server only is the exception, see <see cref="Role"/>. The libraries
/// take every registration of a contract in the order added. Where the contract names what it serves, such as
/// <see cref="ISshChannelHandler.ChannelType"/> or <see cref="ISshForwardingConnector.ProtocolName"/>, they find an item
/// by that property, which is unique on its seam.
/// </para>
/// <para>
/// A verb that takes a factory is for an item that needs services of the host. The factory runs once for the container,
/// when the item is first needed and at the latest at start, and what it makes must carry the name it was added under,
/// or the host does not start.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshFeatureBuilder
{
	/// <summary>Gets the services of the container.</summary>
	/// <value>The collection the verbs register in.</value>
	IServiceCollection Services { get; }

	/// <summary>Gets the name of the client or server that is set up.</summary>
	/// <value><see langword="null"/> for the unnamed one. It is the service key of its registry.</value>
	string? Name { get; }

	/// <summary>Gets the side of a connection the builder sets up.</summary>
	/// <value>
	/// <see cref="SshBuilderRole.Shared"/> unless the builder is one of a client or of a server. Its scopes have its role.
	/// </value>
	/// <remarks>
	/// <para>
	/// It matters for channel handlers, channel request handlers, global request handlers, subsystems and the forwarding
	/// protocols, connectors, listener factories and policies. One registered by a verb on a client's builder serves that
	/// client only, and likewise for a server, so that what a server offers is never offered to a server that a client of
	/// the same name connects to. The same name can then be added once for
	/// each. Such a registration has a key of its own: read it with
	/// <see cref="SshHandlerServiceExtensions.GetSshHandlers{T}"/>. A removal on one side also takes out what was added for
	/// both. Everything else under a name is one for both.
	/// </para>
	/// </remarks>
	SshBuilderRole Role => SshBuilderRole.Shared;
}
