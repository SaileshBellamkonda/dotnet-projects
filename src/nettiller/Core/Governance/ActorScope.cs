// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// An ambient scope that names the actor of every client call made inside it, for callers that hold the identity and do not want to pass it on every target.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Begin"/> makes the actor the ambient one for the code that runs inside the scope, including the code it awaits and the tasks it starts; the client reads <see cref="Current"/> once, at the entry of each member, when
/// the target carries no actor of its own (<see cref="DeviceTarget.Actor"/>), and before it asks the <see cref="IActorProvider"/>. Scopes nest: the innermost one is current, and disposing it makes the nearest scope that is still open
/// current again. Scopes are meant to end in the reverse order they began, as a <see langword="using"/> block does. A scope that is disposed out of order does not change the ambient actor while a scope inside it is still
/// open, and an ended scope never becomes ambient again in the flow that ended it.
/// </para>
/// <para>
/// <b>Async flow.</b> The scope lives in an <see cref="AsyncLocal{T}"/>, so it is subject to the rules of the execution context. Start the scope in the method that makes the client call, or in one of its callers, and dispose
/// it there with a <see langword="using"/>: a value set inside an <see langword="async"/> method that has already returned to its caller is not visible to that caller. Work that outlives the scope (a task that is not awaited) keeps
/// the actor it started with, and a call that begins after the scope ended sees none. The scope does not cross a process or a worker boundary, so a durable workflow step that runs later on another worker is attributed only through the
/// <see cref="IActorProvider"/>.
/// </para>
/// <para>
/// A static class because the scope is process wide state tied to the logical flow of the caller, not to a client or a credential domain; it holds no resource beyond that value and needs no registration.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using (ActorScope.Begin(new OperationActor(&quot;ops-bot&quot;, [&quot;operator&quot;])))
/// {
///     await client.SendCommandAsync(target, &quot;show version&quot;);
/// }
/// </code>
/// </example>
/// <seealso cref="OperationActor"/>
/// <seealso cref="IActorProvider"/>
public static class ActorScope
{
	private static readonly AsyncLocal<Node?> _current = new();

	/// <summary>Gets the actor of the innermost scope that is active in the current flow.</summary>
	/// <value>The actor, or <see langword="null"/> when no scope is active.</value>
	public static OperationActor? Current => _current.Value?.Actor;

	/// <summary>Makes <paramref name="actor"/> the ambient actor until the returned scope is disposed.</summary>
	/// <param name="actor">The actor of the calls made inside the scope.</param>
	/// <returns>The scope. Disposing it makes the actor of the nearest scope that is still open current again, or none when there is no such scope; a second disposal does nothing.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="actor"/> is <see langword="null"/>.</exception>
	public static IDisposable Begin(OperationActor actor)
	{
		ArgumentNullException.ThrowIfNull(actor);

		object token = new();
		_current.Value = new Node(actor, _current.Value, token);
		return new Scope(token);
	}

	// The scopes that are open in a flow are an immutable chain, innermost first. Ending a scope removes its node from the chain of the flow that ends it, wherever it is in the chain, so that an ended scope is never made
	// current again by one that was begun inside it; a flow that was started earlier keeps the chain it started with.
	private static Node? Without(Node? chain, object token)
	{
		if (chain is null)
		{
			return null;
		}

		if (ReferenceEquals(chain.Token, token))
		{
			return chain.Parent;
		}

		Node? rest = Without(chain.Parent, token);
		return ReferenceEquals(rest, chain.Parent) ? chain : new Node(chain.Actor, rest, chain.Token);
	}

	private sealed class Node(OperationActor actor, Node? parent, object token)
	{
		public OperationActor Actor { get; } = actor;

		public Node? Parent { get; } = parent;

		public object Token { get; } = token;
	}

	private sealed class Scope(object token) : IDisposable
	{
		private int _disposed;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _disposed, 1) == 0)
			{
				_current.Value = Without(_current.Value, token);
			}
		}
	}
}
