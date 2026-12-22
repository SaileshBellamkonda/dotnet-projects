// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The rules of the four verbs, for the verbs of the libraries and of any package.
/// </summary>
/// <remarks>
/// <para>
/// Each method writes the record and the findings to the feature log and tells the caller whether to act. The owner
/// says who acts, as the caller of the verb gave it: it is recorded, not a permission.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshFeatureOperations
{
	/// <summary>Selects the implementation of an exclusive seam.</summary>
	/// <param name="builder">The builder of the verb.</param>
	/// <param name="owner">The package of the verb.</param>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key of the implementation.</param>
	/// <param name="scope">What the seam belongs to.</param>
	/// <remarks>
	/// <para>
	/// Replacing a selection is information. Selecting for the whole container from two different builders is a problem.
	/// </para>
	/// </remarks>
	public static void Select(ISshFeatureBuilder builder, string owner, string seam, string key, SshFeatureScope scope) => throw new NotImplementedException();

	/// <summary>Adds an item.</summary>
	/// <param name="builder">The builder of the verb.</param>
	/// <param name="owner">The package of the verb.</param>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="scope">What the item belongs to.</param>
	/// <returns>
	/// <see langword="true"/> when the caller registers the item. <see langword="false"/> when the same owner added it
	/// before, or another one holds the key, which is a problem.
	/// </returns>
	public static bool Add(ISshFeatureBuilder builder, string owner, string seam, string key, SshFeatureScope scope) => throw new NotImplementedException();

	/// <summary>Removes an item, whichever owner added it.</summary>
	/// <param name="builder">The builder of the verb.</param>
	/// <param name="owner">The package of the verb.</param>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="scope">What the item belongs to.</param>
	/// <returns>
	/// <see langword="true"/> when the caller takes the item out; <see langword="false"/> when it is not there, which is
	/// information.
	/// </returns>
	public static bool Remove(ISshFeatureBuilder builder, string owner, string seam, string key, SshFeatureScope scope) => throw new NotImplementedException();

	/// <summary>Changes an item that is in force.</summary>
	/// <param name="builder">The builder of the verb.</param>
	/// <param name="owner">The package of the verb.</param>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="scope">What the item belongs to.</param>
	/// <returns>
	/// <see langword="true"/> when the caller applies the change; <see langword="false"/> when the item is not there,
	/// which is a problem.
	/// </returns>
	public static bool Update(ISshFeatureBuilder builder, string owner, string seam, string key, SshFeatureScope scope) => throw new NotImplementedException();

	/// <summary>Checks the contract version a package was built for.</summary>
	/// <param name="builder">The builder of the verb.</param>
	/// <param name="owner">The package of the verb.</param>
	/// <param name="builtForContract">The version, a literal or constant of the package.</param>
	/// <remarks>
	/// <para>
	/// A version other than <see cref="SshContract.Current"/> is a problem that names both, recorded once for a package.
	/// </para>
	/// </remarks>
	public static void RequireContract(ISshFeatureBuilder builder, string owner, int builtForContract) => throw new NotImplementedException();
}
