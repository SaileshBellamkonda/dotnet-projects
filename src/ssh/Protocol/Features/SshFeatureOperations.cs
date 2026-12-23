// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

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
	private const string SELECTED_FROM_TWO_BUILDERS =
		"The selection belongs to the whole container, but two builders made it. Make it from one builder only.";

	private const string SELECTION_REPLACED = "The selection replaced an earlier selection of the same builder.";

	private const string ADDED_BY_ANOTHER_OWNER = "Another package added the item before, so this call changed nothing. Add it from one package only.";

	private const string ADDED_FOR_ONE_SIDE =
		"The item was added for the client or the server only, so adding it for both changed nothing. Add it for each side, or for both only.";

	private const string NOTHING_TO_REMOVE = "There was nothing to remove.";

	private const string NOTHING_TO_UPDATE = "There was nothing to update, so this call changed nothing.";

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
	public static void Select(ISshFeatureBuilder builder, string owner, string seam, string key, SshFeatureScope scope)
	{
		SshFeatureSetup setup = Check(builder, owner, seam, key);
		SshFeatureRecord selection = new(seam, key, SshFeatureAction.Selected, scope, builder.Name, owner);
		IReadOnlyList<SshFeatureRecord> superseded = setup.Log.Superseded(selection);
		_ = builder.RecordFeature(seam, key, superseded.Count == 0 ? SshFeatureAction.Selected : SshFeatureAction.Replaced, scope, owner);

		if (superseded.Count == 0)
		{
			return;
		}

		if (scope == SshFeatureScope.Container && superseded.Any(item => item.BuilderName != builder.Name))
		{
			_ = builder.RecordFinding(seam, key, SshFeatureSeverity.Problem, SELECTED_FROM_TWO_BUILDERS, owner);
		}
		else
		{
			_ = builder.RecordFinding(seam, key, SshFeatureSeverity.Information, SELECTION_REPLACED, owner);
		}
	}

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
	/// <remarks>
	/// <para>
	/// A client and a server of one name each hold their own channel handlers, request handlers and subsystems, so both
	/// can add one key. Adding it for both after one side added it is a problem, since the other side would be without it.
	/// </para>
	/// </remarks>
	public static bool Add(ISshFeatureBuilder builder, string owner, string seam, string key, SshFeatureScope scope)
	{
		SshFeatureSetup setup = Check(builder, owner, seam, key);

		SshBuilderRole role = SshFeatureRoles.Of(builder, seam);

		if (setup.Log.Find(new SshFeatureRecord(seam, key, SshFeatureAction.Added, scope, builder.Name, owner), role) is { } existing)
		{
			if (existing.Record.Owner != owner)
			{
				_ = builder.RecordFinding(seam, key, SshFeatureSeverity.Problem, ADDED_BY_ANOTHER_OWNER, owner);
			}
			else if (role == SshBuilderRole.Shared && existing.Role != SshBuilderRole.Shared)
			{
				_ = builder.RecordFinding(seam, key, SshFeatureSeverity.Problem, ADDED_FOR_ONE_SIDE, owner);
			}

			return false;
		}

		_ = builder.RecordFeature(seam, key, SshFeatureAction.Added, scope, owner);

		return true;
	}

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
	public static bool Remove(ISshFeatureBuilder builder, string owner, string seam, string key, SshFeatureScope scope)
	{
		SshFeatureSetup setup = Check(builder, owner, seam, key);

		if (setup.Log.Find(new SshFeatureRecord(seam, key, SshFeatureAction.Removed, scope, builder.Name, owner), SshFeatureRoles.Of(builder, seam)) is null)
		{
			_ = builder.RecordFinding(seam, key, SshFeatureSeverity.Information, NOTHING_TO_REMOVE, owner);

			return false;
		}

		_ = builder.RecordFeature(seam, key, SshFeatureAction.Removed, scope, owner);

		return true;
	}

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
	public static bool Update(ISshFeatureBuilder builder, string owner, string seam, string key, SshFeatureScope scope)
	{
		SshFeatureSetup setup = Check(builder, owner, seam, key);

		if (setup.Log.Find(new SshFeatureRecord(seam, key, SshFeatureAction.Updated, scope, builder.Name, owner), SshFeatureRoles.Of(builder, seam)) is null)
		{
			_ = builder.RecordFinding(seam, key, SshFeatureSeverity.Problem, NOTHING_TO_UPDATE, owner);

			return false;
		}

		_ = builder.RecordFeature(seam, key, SshFeatureAction.Updated, scope, owner);

		return true;
	}

	/// <summary>Checks the contract version a package was built for.</summary>
	/// <param name="builder">The builder of the verb.</param>
	/// <param name="owner">The package of the verb.</param>
	/// <param name="builtForContract">The version, a literal or constant of the package.</param>
	/// <remarks>
	/// <para>
	/// A version other than <see cref="SshContract.Current"/> is a problem that names both, recorded once for a package.
	/// </para>
	/// </remarks>
	public static void RequireContract(ISshFeatureBuilder builder, string owner, int builtForContract)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		if (builtForContract == SshContract.Current)
		{
			return;
		}

		string text = string.Create(
			CultureInfo.InvariantCulture,
			$"The package '{owner}' was built for SSH contract {builtForContract}; the loaded libraries have contract {SshContract.Current}. Use a version of the package that is built for it.");

		if (!SshFeatureSetup.ForWriting(builder.Services).Log.Findings.Any(finding => finding.Seam == SshFeatureSeams.CONTRACT && finding.Text == text))
		{
			_ = builder.RecordFinding(SshFeatureSeams.CONTRACT, owner, SshFeatureSeverity.Problem, text, owner);
		}
	}

	private static SshFeatureSetup Check(ISshFeatureBuilder builder, string owner, string seam, string key)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(seam);
		ArgumentException.ThrowIfNullOrWhiteSpace(key);

		return SshFeatureSetup.ForWriting(builder.Services);
	}
}
