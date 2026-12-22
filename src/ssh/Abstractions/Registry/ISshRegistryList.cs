// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Registry;

/// <summary>
/// Items in order of preference, each under a name no other item of the list has.
/// </summary>
/// <typeparam name="T">The kind of item.</typeparam>
/// <remarks>
/// <para>
/// The order is the order offered to a peer, the preferred item first. Names are compared character by character. A
/// name is printable US-ASCII without spaces or commas, at most 64 characters, with at most one <c>@</c>.
/// </para>
/// <para>
/// A list is not safe for changes while another thread uses it. The libraries read it when a connection is set up, so
/// a later change reaches new connections only.
/// </para>
/// <para>
/// Specification: RFC 4251 section 6; RFC 4253 section 7.1.
/// </para>
/// </remarks>
public interface ISshRegistryList<T> : IReadOnlyList<T>
	where T : class
{
	/// <summary>Gets the names of the items.</summary>
	/// <value>In the order of the items.</value>
	IReadOnlyList<string> Names { get; }

	/// <summary>Looks an item up by its name.</summary>
	/// <param name="name">The name.</param>
	/// <param name="item">The item, when there is one.</param>
	/// <returns><see langword="true"/> when the list has an item of that name.</returns>
	bool TryGet(string name, [NotNullWhen(true)] out T? item);

	/// <summary>Adds an item after the others.</summary>
	/// <param name="item">The item.</param>
	/// <exception cref="ArgumentException">Thrown when its name is not valid or the list already has it.</exception>
	/// <remarks>
	/// A builder verb that a package can call again for the same name asks <see cref="TryGet"/> first and then adds
	/// nothing, because this method refuses a name the list has.
	/// </remarks>
	void Add(T item);

	/// <summary>Adds an item at a place in the order.</summary>
	/// <param name="index">The place; 0 is the most preferred.</param>
	/// <param name="item">The item.</param>
	/// <exception cref="ArgumentException">Thrown when its name is not valid or the list already has it.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the place is not in the list.</exception>
	void Insert(int index, T item);

	/// <summary>Puts an item in the place of the one that has its name.</summary>
	/// <param name="item">The new item.</param>
	/// <returns><see langword="false"/>, with nothing changed, when no item has that name.</returns>
	bool Replace(T item);

	/// <summary>Takes an item out, one the libraries put there included.</summary>
	/// <param name="name">The name.</param>
	/// <returns><see langword="true"/> when there was one.</returns>
	bool Remove(string name);
}
