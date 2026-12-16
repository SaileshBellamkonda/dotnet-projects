// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public static partial class DriverOperations
{
	/// <summary>Adds an extension to a platform.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb.</param>
	/// <param name="platform">The platform: its name or one of its aliases.</param>
	/// <param name="extension">The extension.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, <paramref name="platform"/> is blank or not a platform name, or the key or the content of <paramref name="extension"/> is not valid.</exception>
	/// <remarks>
	/// <para>
	/// An extension that is equal by content to the one held under its key is no change and no problem, whichever package attached the first. A different extension under a key that is held is a problem that is recorded for
	/// <paramref name="owner"/>, and so is any extension under a key that the description of the platform holds; nothing is attached then, and <see cref="UpdateExtension"/> replaces the one held.
	/// </para>
	/// <para>
	/// The extension is attached to a platform that a driver is registered under. When no driver is, the registry reports the extension as one that no driver takes (<see cref="DeviceDriverRegistry.VerifyExtensions"/>), which is what a host that
	/// attaches data to a platform of its own wants to hear about a mistyped name; a package that supplies data for platforms it cannot know to be there uses
	/// <see cref="AddExtension(IDriversBuilder, string, string, IPlatformExtension, bool)"/> with the option set.
	/// </para>
	/// </remarks>
	public static void AddExtension(IDriversBuilder builder, string owner, string platform, IPlatformExtension extension) => AddExtension(builder, owner, platform, extension, attachIfPresent: false);

	/// <summary>Adds an extension to a platform, and says whether it may be left unattached when no driver answers to the platform.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb.</param>
	/// <param name="platform">The platform: its name or one of its aliases.</param>
	/// <param name="extension">The extension.</param>
	/// <param name="attachIfPresent"><see langword="true"/> to attach the extension only to a platform that a driver of the
	/// container answers to, and to leave it unattached without a problem when none does; <see langword="false"/> for the
	/// rules of <see cref="AddExtension(IDriversBuilder, string, string, IPlatformExtension)"/>.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, <paramref name="platform"/> is blank or not a platform name, or the key or the content of <paramref name="extension"/> is not valid.</exception>
	/// <remarks>
	/// <para>
	/// The rules for a value that is held, for a key that the description of the platform holds and for the record in the feature log are those of <see cref="AddExtension(IDriversBuilder, string, string, IPlatformExtension)"/>. What the option changes is the
	/// registry that the container builds: an extension that was attached if present is held with its platform name as long as the container is configured, and the registry gets it only when a driver of the container answers to that platform name or one of
	/// its aliases at the time the registry is built, so the order of the calls that add the driver and the extension does not matter. An extension for a platform that no driver answers to is left out and is no problem, and is the extension of no platform:
	/// a registry that is not built from the container (<see cref="DeviceDriverRegistryBuilder"/> of a host) keeps reporting it.
	/// </para>
	/// <para>
	/// The option belongs to the entry, not to a call. <see cref="UpdateExtension"/> keeps it. A second call with an equal value for a key that is held changes nothing, except that a call without the option turns an entry that was attached if present into one
	/// that was not: a host that insists on a platform is not quietened by a package that does not. Removing a driver takes out the extensions of its platform as it does for every extension, so a driver that is added again does not bring one back.
	/// </para>
	/// </remarks>
	public static void AddExtension(IDriversBuilder builder, string owner, string platform, IPlatformExtension extension, bool attachIfPresent)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		PlatformExtensionAttachment attachment = PlatformExtensionAttachment.Create(platform, extension);

		DriverModel model = DriverModel.For(builder.Services);
		string resolved = model.ResolvePlatform(attachment.Platform);
		string key = DriverFeatureKeys.Extension(resolved, attachment.Key);
		DriverModel.ExtensionEntry? existing = model.FindExtension(resolved, attachment.Key);
		if (existing?.Extension is { } held)
		{
			if (!ReferenceEquals(held, extension) && !held.Equals(extension))
			{
				FeatureOperations.ReportProblem(builder, owner, FeatureSeams.PLATFORM_DATA, key, OtherValueText(existing.Owner, owner));
			}
			else if (existing.IfPresent && !attachIfPresent)
			{
				// The same value, now attached by someone who insists on the platform: the entry stays one value and becomes one that no driver may fail to take.
				model.SetExtension(existing with { IfPresent = false });
			}

			return;
		}

		if (existing is null && DescriptionHolds(model, resolved, attachment.Key))
		{
			FeatureOperations.ReportProblem(builder, owner, FeatureSeams.PLATFORM_DATA, key, DESCRIPTION_HOLDS_KEY);
			return;
		}

		model.SetExtension(new DriverModel.ExtensionEntry(resolved, attachment.Key, extension, owner) { IfPresent = attachIfPresent });
		FeatureOperations.RecordAdded(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);
	}

	/// <summary>Replaces an extension of a platform.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb; the actor, never a filter.</param>
	/// <param name="platform">The platform: its name or one of its aliases.</param>
	/// <param name="extension">The extension that replaces the one held under its key.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, <paramref name="platform"/> is blank or not a platform name, or the key or the content of <paramref name="extension"/> is not valid.</exception>
	/// <remarks>The extension may be held by another package or by the description of the platform; an extension that is not held anywhere is a problem recorded for <paramref name="owner"/>, and nothing is attached.</remarks>
	public static void UpdateExtension(IDriversBuilder builder, string owner, string platform, IPlatformExtension extension)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		PlatformExtensionAttachment attachment = PlatformExtensionAttachment.Create(platform, extension);

		DriverModel model = DriverModel.For(builder.Services);
		string resolved = model.ResolvePlatform(attachment.Platform);
		string key = DriverFeatureKeys.Extension(resolved, attachment.Key);
		DriverModel.ExtensionEntry? existing = model.FindExtension(resolved, attachment.Key);
		bool present = existing is null ? DescriptionHolds(model, resolved, attachment.Key) : existing.Extension is not null;
		if (!present)
		{
			FeatureOperations.ReportNothingToUpdate(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);
			return;
		}

		model.SetExtension(new DriverModel.ExtensionEntry(resolved, attachment.Key, extension, existing?.Owner ?? owner) { IfPresent = existing?.IfPresent ?? false });
		FeatureOperations.RecordUpdated(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);

		// The host chose the value that is in force, so an earlier conflict on the key is settled; the findings stay in the catalog as history.
		FeatureLog.For(builder.Services).Settle(FeatureSeams.PLATFORM_DATA, key);
	}

	/// <summary>Removes an extension of a platform.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb; the actor, never a filter.</param>
	/// <param name="platform">The platform: its name or one of its aliases.</param>
	/// <param name="extensionKey">The key of the extension.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, <paramref name="platform"/> is blank or not a platform name, or <paramref name="extensionKey"/> does not follow the grammar of a key.</exception>
	/// <remarks>The extension may be held by another package or by the description of the platform, and one that was
	/// attached if present to a platform no driver answers to is removed too. An extension that is not held anywhere is
	/// information that there was nothing to remove, never a problem, and the call changes nothing. The platform may be
	/// given by an alias, which is resolved as it is for the other operations.</remarks>
	public static void RemoveExtension(IDriversBuilder builder, string owner, string platform, string extensionKey)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		PlatformExtensionAttachment attachment = PlatformExtensionAttachment.CreateRemoval(platform, extensionKey);

		DriverModel model = DriverModel.For(builder.Services);
		string resolved = model.ResolvePlatform(attachment.Platform);
		string key = DriverFeatureKeys.Extension(resolved, attachment.Key);
		DriverModel.ExtensionEntry? existing = model.FindExtension(resolved, attachment.Key);
		bool described = DescriptionHolds(model, resolved, attachment.Key);
		if (existing?.Extension is null && (existing is not null || !described))
		{
			FeatureOperations.ReportNothingToRemove(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);
			return;
		}

		if (described)
		{
			model.SetExtension(new DriverModel.ExtensionEntry(resolved, attachment.Key, null, existing?.Owner ?? owner));
		}
		else
		{
			model.RemoveExtension(existing!);
		}

		FeatureOperations.RecordRemoved(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);
	}

	/// <summary>Adds a detection signature to a platform.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb.</param>
	/// <param name="platform">The platform: its name or one of its aliases.</param>
	/// <param name="signature">The signature.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, <paramref name="platform"/> is blank or not a platform name, or <paramref name="signature"/> does not validate.</exception>
	internal static void AddSignature(IDriversBuilder builder, string owner, string platform, DetectionSignature signature)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		ArgumentException.ThrowIfNullOrWhiteSpace(platform);
		ArgumentNullException.ThrowIfNull(signature);
		string target = PlatformExtensionAttachment.NormalizePlatform(platform);
		List<PlatformViolation> violations = [];
		signature.Validate(nameof(signature), violations);
		if (violations.Count > 0)
		{
			throw new ArgumentException("The signature is not valid: " + string.Join(' ', violations.Select(static violation => $"{violation.Path}: {violation.Message}")), nameof(signature));
		}

		DriverModel model = DriverModel.For(builder.Services);
		DriverEntry? driver = model.FindByName(target);
		string key = DriverFeatureKeys.Signature(driver?.Name ?? target, signature);
		if (driver is null)
		{
			FeatureOperations.ReportProblem(builder, owner, FeatureSeams.PLATFORM_DATA, key, NO_DRIVER_FOR_PLATFORM);
			return;
		}

		if (model.FindSignature(driver.Name, signature) is not null)
		{
			return;
		}

		model.AddSignature(new DriverModel.SignatureEntry(driver.Name, signature, owner));
		FeatureOperations.RecordAdded(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);
	}

	/// <summary>Removes a detection signature that was added to a platform by name.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb; the actor, never a filter.</param>
	/// <param name="platform">The platform: its name or one of its aliases.</param>
	/// <param name="signature">The signature, compared by value.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name or <paramref name="platform"/> is blank or not a platform name.</exception>
	internal static void RemoveSignature(IDriversBuilder builder, string owner, string platform, DetectionSignature signature)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		ArgumentException.ThrowIfNullOrWhiteSpace(platform);
		ArgumentNullException.ThrowIfNull(signature);
		string target = PlatformExtensionAttachment.NormalizePlatform(platform);

		DriverModel model = DriverModel.For(builder.Services);
		string resolved = model.ResolvePlatform(target);
		string key = DriverFeatureKeys.Signature(resolved, signature);
		if (model.FindSignature(resolved, signature) is not { } existing)
		{
			FeatureOperations.ReportNothingToRemove(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);
			return;
		}

		model.RemoveSignature(existing);
		FeatureOperations.RecordRemoved(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);
	}
}
