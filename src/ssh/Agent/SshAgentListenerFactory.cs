// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Makes the endpoints at which programs on a server reach a forwarded agent.
/// </summary>
/// <remarks>
/// <para>
/// An endpoint can be reached only by the account that runs the session, and it is removed when the session ends.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 7 and 10.
/// </para>
/// </remarks>
public sealed class SshAgentListenerFactory : ISshForwardingListenerFactory, ISshUserScoped
{
	/// <summary>The protocol name under which the factory is registered and policies are asked.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const string PROTOCOL_NAME = "agent";

	private readonly SshAgentForwardingOptions _options;

	/// <summary>Initializes a new instance of the <see cref="SshAgentListenerFactory"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public SshAgentListenerFactory(SshAgentForwardingOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		_options = options;
	}

	/// <inheritdoc/>
	public string ProtocolName => PROTOCOL_NAME;

	/// <summary>Makes an endpoint of a name of its own.</summary>
	/// <param name="binding">Not used: the factory chooses the address, so that no peer can.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the listener, whose binding has the path of the socket or the name of
	/// the pipe as its address.
	/// </returns>
	/// <exception cref="IOException">
	/// Thrown when the endpoint cannot be made or its access cannot be limited to its owner.
	/// </exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The listener that is returned owns the endpoint.")]
	public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		ISshAgentListener listener = OperatingSystem.IsWindows()
			? new SshNamedPipeAgentListener()
			: new SshUnixAgentListener(_options.Directory);

		return ValueTask.FromResult<ISshForwardingListener>(new Listener(listener));
	}

	private sealed class Listener(ISshAgentListener inner) : ISshForwardingListener
	{
		public SshForwardingEndpoint Binding { get; } = new(inner.Address, 0);

		public async ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default) =>
			new Accepted(await inner.AcceptAsync(cancellationToken).ConfigureAwait(false));

		public ValueTask DisposeAsync() => inner.DisposeAsync();
	}

	private sealed class Accepted(ISshDuplex inner) : ISshForwardedConnection
	{
		public Stream Stream => inner.Stream;

		// A program that connects to a socket or a pipe has no network address.
		public SshForwardingEndpoint? Originator => null;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => inner.CompleteWritesAsync(cancellationToken);

		public ValueTask DisposeAsync() => inner.DisposeAsync();
	}
}
