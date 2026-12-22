// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The verbs of algorithms and key types.
/// </summary>
/// <remarks>
/// <para>
/// The key of an item is its name. Adding a name that the same package added changes nothing; adding a name that
/// another package or the libraries hold is a problem, and an invalid name is one too. Removing a name that is not
/// there is information. A built-in can be removed like any other item, and then another added under its name.
/// </para>
/// <para>
/// Specification: RFC 4251 section 6; RFC 4253 section 7.1.
/// </para>
/// </remarks>
public static class SshAlgorithmsBuilderExtensions
{
	/// <summary>Adds a key exchange method, after the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="algorithm">The method.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAlgorithmsBuilder AddKeyExchange(this ISshAlgorithmsBuilder scope, string owner, ISshKeyExchangeAlgorithm algorithm) => throw new NotImplementedException();

	/// <summary>Removes a key exchange method.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The name of the method.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAlgorithmsBuilder RemoveKeyExchange(this ISshAlgorithmsBuilder scope, string owner, string name) => throw new NotImplementedException();

	/// <summary>Adds a public key algorithm, after the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="algorithm">The algorithm.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAlgorithmsBuilder AddPublicKeyAlgorithm(this ISshAlgorithmsBuilder scope, string owner, ISshPublicKeyAlgorithm algorithm) => throw new NotImplementedException();

	/// <summary>Removes a public key algorithm.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The name of the algorithm.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAlgorithmsBuilder RemovePublicKeyAlgorithm(this ISshAlgorithmsBuilder scope, string owner, string name) => throw new NotImplementedException();

	/// <summary>Adds a cipher, after the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="algorithm">The cipher.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAlgorithmsBuilder AddCipher(this ISshAlgorithmsBuilder scope, string owner, ISshCipherAlgorithm algorithm) => throw new NotImplementedException();

	/// <summary>Removes a cipher.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The name of the cipher.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAlgorithmsBuilder RemoveCipher(this ISshAlgorithmsBuilder scope, string owner, string name) => throw new NotImplementedException();

	/// <summary>Adds a MAC algorithm, after the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="algorithm">The algorithm.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAlgorithmsBuilder AddMac(this ISshAlgorithmsBuilder scope, string owner, ISshMacAlgorithm algorithm) => throw new NotImplementedException();

	/// <summary>Removes a MAC algorithm.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The name of the algorithm.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAlgorithmsBuilder RemoveMac(this ISshAlgorithmsBuilder scope, string owner, string name) => throw new NotImplementedException();

	/// <summary>Adds a compression method, after the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="algorithm">The method.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAlgorithmsBuilder AddCompression(this ISshAlgorithmsBuilder scope, string owner, ISshCompressionAlgorithm algorithm) => throw new NotImplementedException();

	/// <summary>Removes a compression method.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The name of the method.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAlgorithmsBuilder RemoveCompression(this ISshAlgorithmsBuilder scope, string owner, string name) => throw new NotImplementedException();

	/// <summary>Adds a key type.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="keyType">The key type.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAlgorithmsBuilder AddKeyType(this ISshAlgorithmsBuilder scope, string owner, ISshKeyType keyType) => throw new NotImplementedException();

	/// <summary>Removes a key type.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that removes it.</param>
	/// <param name="name">The name of the key type.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAlgorithmsBuilder RemoveKeyType(this ISshAlgorithmsBuilder scope, string owner, string name) => throw new NotImplementedException();

	/// <summary>Changes the order of preference of one category.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that changes it.</param>
	/// <param name="category">The category; <see cref="SshAlgorithmCategory.HostKey"/> orders the public key algorithms.</param>
	/// <param name="order">
	/// Is given the names in force and returns them in the new order. It runs when the registry is made. A name it
	/// leaves out keeps its place after the ones it returns, and a name that is not in force is ignored.
	/// </param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAlgorithmsBuilder UpdateAlgorithmOrder(
		this ISshAlgorithmsBuilder scope,
		string owner,
		SshAlgorithmCategory category,
		Func<IReadOnlyList<string>, IReadOnlyList<string>> order) => throw new NotImplementedException();

	/// <summary>Adds a key exchange method that needs services of the host, after the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name of the item, which the one made must carry.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAlgorithmsBuilder AddKeyExchange(this ISshAlgorithmsBuilder scope, string owner, string name, Func<IServiceProvider, ISshKeyExchangeAlgorithm> factory) => throw new NotImplementedException();

	/// <summary>Adds a public key algorithm that needs services of the host, after the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name of the item, which the one made must carry.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAlgorithmsBuilder AddPublicKeyAlgorithm(this ISshAlgorithmsBuilder scope, string owner, string name, Func<IServiceProvider, ISshPublicKeyAlgorithm> factory) => throw new NotImplementedException();

	/// <summary>Adds a cipher that needs services of the host, after the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name of the item, which the one made must carry.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAlgorithmsBuilder AddCipher(this ISshAlgorithmsBuilder scope, string owner, string name, Func<IServiceProvider, ISshCipherAlgorithm> factory) => throw new NotImplementedException();

	/// <summary>Adds a MAC algorithm that needs services of the host, after the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name of the item, which the one made must carry.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAlgorithmsBuilder AddMac(this ISshAlgorithmsBuilder scope, string owner, string name, Func<IServiceProvider, ISshMacAlgorithm> factory) => throw new NotImplementedException();

	/// <summary>Adds a compression method that needs services of the host, after the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name of the item, which the one made must carry.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAlgorithmsBuilder AddCompression(this ISshAlgorithmsBuilder scope, string owner, string name, Func<IServiceProvider, ISshCompressionAlgorithm> factory) => throw new NotImplementedException();

	/// <summary>Adds a key type that needs services of the host, after the ones there.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="name">The name of the item, which the one made must carry.</param>
	/// <param name="factory">Makes the item from the services of the host.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or blank.</exception>
	public static ISshAlgorithmsBuilder AddKeyType(this ISshAlgorithmsBuilder scope, string owner, string name, Func<IServiceProvider, ISshKeyType> factory) => throw new NotImplementedException();
}
