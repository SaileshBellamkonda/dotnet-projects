// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

namespace GoldBull.Ssh.Protocol.Registry;

/// <summary>
/// The list of one kind of item of a registry.
/// </summary>
/// <typeparam name="T">The kind of item.</typeparam>
/// <remarks>
/// <para>
/// A package that has items of its own to hold by name, in order, can use it too.
/// </para>
/// <para>
/// Specification: RFC 4251 section 6.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1065:Do not raise exceptions in unexpected locations", Justification = "Stub: every member throws until it is implemented.")]
public sealed class SshRegistryList<T> : ISshRegistryList<T>
	where T : class
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshRegistryList{T}"/> class.
	/// </summary>
	/// <param name="nameOf">Gives the name of an item. The name of an item must not change.</param>
	public SshRegistryList(Func<T, string> nameOf) => throw new NotImplementedException();

	/// <inheritdoc/>
	public int Count => throw new NotImplementedException();

	/// <inheritdoc/>
	public IReadOnlyList<string> Names => throw new NotImplementedException();

	/// <inheritdoc/>
	public T this[int index] => throw new NotImplementedException();

	/// <inheritdoc/>
	public bool TryGet(string name, [NotNullWhen(true)] out T? item) => throw new NotImplementedException();

	/// <inheritdoc/>
	public void Add(T item) => throw new NotImplementedException();

	/// <inheritdoc/>
	public void Insert(int index, T item) => throw new NotImplementedException();

	/// <inheritdoc/>
	public bool Replace(T item) => throw new NotImplementedException();

	/// <inheritdoc/>
	public bool Remove(string name) => throw new NotImplementedException();

	/// <inheritdoc/>
	public IEnumerator<T> GetEnumerator() => throw new NotImplementedException();

	IEnumerator IEnumerable.GetEnumerator() => throw new NotImplementedException();
}
