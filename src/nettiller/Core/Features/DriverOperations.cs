// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The operations of the drivers scope: add, remove and update a driver, and attach data to it. Each one checks its arguments at the call, decides from the driver model whether the item is there, changes the model, and writes the
/// record and the finding that the severity rules ask for.
/// </summary>
/// <remarks>
/// <para>
/// The drivers and the data attached to them are held in the <see cref="DriverModel"/>, which knows the built-in drivers that no record in the feature log put in force, so the model decides whether an item is there and
/// <see cref="FeatureOperations"/> writes the record and the finding. The rules are those of the other seams: adding what the same owner added is idempotent and writes nothing, also when the verb builds the item anew on
/// each call (a driver whose definition is not the same object is information that the call changed nothing, never a problem, because a verb of a package is called once for each credential domain); adding a data item that
/// is there with another value, or an item that another owner added, is a problem and changes nothing; removing what is not there is information; updating what is not there is a problem; a call that belongs to the whole
/// container and is made from the builder of a credential domain is information that it applies to every domain. An update of the value of a data item settles the problems that were written for its key, because the host
/// has chosen the value. The texts of the findings are fixed. Removing a driver reports each dependent that another owner attached as information that carries the key of the dependent and its owner.
/// </para>
/// <para>
/// The operations are internal, except the ones that attach platform data under the owner of a package, <see cref="AddExtension(IDriversBuilder, string, string, IPlatformExtension)"/> (and its form with the option that attaches only
/// to a platform that a driver answers to), <see cref="UpdateExtension"/> and <see cref="RemoveExtension"/>: a package supplies a verb on <see cref="IDriversBuilder"/>, and the verbs of <see cref="DriversBuilderExtensions"/> call the
/// internal operations with the owner of the library. A package that attaches data to a platform it does not own (a profile of a device state, the lists of dangerous commands) calls the public forms with its own owner, so the feature log records
/// the package and not the library. Nothing here is thread-safe, because the registration of drivers is configuration-time work on one thread.
/// </para>
/// </remarks>
public static partial class DriverOperations
{
	/// <summary>The finding of an attempt to remove the generic driver.</summary>
	internal const string DRIVER_PROTECTED = "The generic driver serves the terminal servers and is protected, so it was not removed.";

	/// <summary>The finding of a driver that the same package added before, with a definition that is not the same object.</summary>
	internal const string DRIVER_ADDED_BEFORE = "The driver was added before by the same package, so this call changed nothing. Update it to change it.";

	/// <summary>The finding of a driver whose name or alias is taken.</summary>
	internal const string NAME_TAKEN = "A name of the driver is taken by another driver or by an alias, so the driver was not added.";

	/// <summary>The finding of a change that gave a driver another name.</summary>
	internal const string UPDATE_RENAMES = "The change gave the driver another name, which is its key, so the driver was left as it was.";

	/// <summary>The finding of a change that gave a driver a name that is taken.</summary>
	internal const string UPDATE_TAKES_NAME = "The change gave the driver a name or an alias that another driver or an alias holds, so the driver was left as it was.";

	/// <summary>The finding of a data item that is there with another value.</summary>
	internal const string DATA_HAS_OTHER_VALUE = "The item is there with another value, so this call changed nothing. Update it to change it.";

	/// <summary>The finding of an extension for a key that the description of the platform holds.</summary>
	internal const string DESCRIPTION_HOLDS_KEY = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	/// <summary>The finding of an alias whose name is taken.</summary>
	internal const string ALIAS_NAME_TAKEN = "The name of the alias is taken by a driver, by an alias of a driver or by another alias, so the alias was not added.";

	/// <summary>The finding of a signature for a platform that no driver is registered for.</summary>
	internal const string NO_DRIVER_FOR_PLATFORM = "No driver is registered for the platform, so the signature was not added.";

	/// <summary>Adds a driver.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb.</param>
	/// <param name="driver">The driver.</param>
	/// <exception cref="ArgumentNullException">An argument or a member of <paramref name="driver"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> or the group of <paramref name="driver"/> is not a valid name, or the description of its platform does not validate.</exception>
	internal static void AddDriver(IDriversBuilder builder, string owner, DriverDefinition driver)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		ArgumentNullException.ThrowIfNull(driver);
		CheckDefinition(driver, nameof(driver));

		DriverModel model = DriverModel.For(builder.Services);
		string key = driver.Platform.Name;
		if (model.FindDriver(key) is { } existing)
		{
			if (!string.Equals(existing.Owner, owner, StringComparison.Ordinal))
			{
				FeatureOperations.ReportProblem(builder, owner, FeatureSeams.DRIVER, key, FeatureOperations.ADDED_BY_ANOTHER_OWNER);
			}
			else if (!IsSame(existing.Definition, driver))
			{
				FeatureOperations.ReportInformation(builder, owner, FeatureSeams.DRIVER, key, DRIVER_ADDED_BEFORE);
			}

			return;
		}

		if (driver.Platform.Aliases.Prepend(key).Any(name => model.IsNameTaken(name, except: null)))
		{
			FeatureOperations.ReportProblem(builder, owner, FeatureSeams.DRIVER, key, NAME_TAKEN);
			return;
		}

		model.AddDriver(new DriverEntry(owner, driver, isProtected: false));
		FeatureOperations.RecordAdded(builder, owner, FeatureSeams.DRIVER, key, FeatureScope.Container);
	}

	/// <summary>Removes a driver and everything that hangs on it.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb; the actor, never a filter.</param>
	/// <param name="deviceType">The key of the driver.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/> or <paramref name="deviceType"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, or <paramref name="deviceType"/> is blank or not a valid name.</exception>
	internal static void RemoveDriver(IDriversBuilder builder, string owner, string deviceType)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		string key = deviceType.Trim();
		FeatureNames.Require(key, nameof(deviceType));

		DriverModel model = DriverModel.For(builder.Services);
		DriverEntry? entry = model.FindDriver(key);
		if (entry is null)
		{
			if (model.FindByName(key) is { IsProtected: true })
			{
				FeatureOperations.ReportProblem(builder, owner, FeatureSeams.DRIVER, key, DRIVER_PROTECTED);
			}
			else
			{
				FeatureOperations.ReportNothingToRemove(builder, owner, FeatureSeams.DRIVER, key, FeatureScope.Container);
			}

			return;
		}

		if (entry.IsProtected)
		{
			FeatureOperations.ReportProblem(builder, owner, FeatureSeams.DRIVER, key, DRIVER_PROTECTED);
			return;
		}

		RemoveEntry(builder, model, owner, entry);
	}

	/// <summary>Removes every driver of a group.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb; the actor, never a filter.</param>
	/// <param name="group">The group.</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/> or <paramref name="group"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> or <paramref name="group"/> is not a valid name.</exception>
	internal static void RemoveGroup(IDriversBuilder builder, string owner, string group)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		FeatureNames.Require(group, nameof(group));

		DriverModel model = DriverModel.For(builder.Services);

		// The last driver added goes first, so a driver that falls back to an earlier one of the group is gone before the fallback would be cut from it, and the cut is not reported for a driver that goes anyway.
		DriverEntry[] members = [.. model.Drivers.Where(entry => !entry.IsProtected && string.Equals(entry.Definition.Group, group, StringComparison.OrdinalIgnoreCase)).Reverse()];
		if (members.Length == 0)
		{
			FeatureOperations.ReportNothingToRemove(builder, owner, FeatureSeams.DRIVER, group, FeatureScope.Container);
			return;
		}

		foreach (DriverEntry entry in members)
		{
			RemoveEntry(builder, model, owner, entry);
		}
	}

	/// <summary>Changes a driver in place.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb; the actor, never a filter.</param>
	/// <param name="deviceType">The key of the driver.</param>
	/// <param name="change">Receives the definition of the driver and returns the one that replaces it.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, <paramref name="deviceType"/> is blank or not a valid name, or the definition that <paramref name="change"/> returns is not valid.</exception>
	/// <exception cref="InvalidOperationException"><paramref name="change"/> returned <see langword="null"/>.</exception>
	internal static void UpdateDriver(IDriversBuilder builder, string owner, string deviceType, Func<DriverDefinition, DriverDefinition> change)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		ArgumentNullException.ThrowIfNull(change);
		string key = deviceType.Trim();
		FeatureNames.Require(key, nameof(deviceType));

		DriverModel model = DriverModel.For(builder.Services);
		if (model.FindDriver(key) is not { } entry)
		{
			FeatureOperations.ReportNothingToUpdate(builder, owner, FeatureSeams.DRIVER, key, FeatureScope.Container);
			return;
		}

		DriverDefinition changed = change(entry.Definition) ?? throw new InvalidOperationException("The change of a driver returned no definition.");
		CheckDefinition(changed, nameof(change));
		if (!string.Equals(changed.Platform.Name, entry.Name, StringComparison.OrdinalIgnoreCase))
		{
			FeatureOperations.ReportProblem(builder, owner, FeatureSeams.DRIVER, entry.Name, UPDATE_RENAMES);
			return;
		}

		if (changed.Platform.Aliases.Prepend(changed.Platform.Name).Any(name => model.IsNameTaken(name, entry)))
		{
			FeatureOperations.ReportProblem(builder, owner, FeatureSeams.DRIVER, entry.Name, UPDATE_TAKES_NAME);
			return;
		}

		entry.Definition = changed;
		FeatureOperations.RecordUpdated(builder, owner, FeatureSeams.DRIVER, entry.Name, FeatureScope.Container);
	}

	/// <summary>Sets the Enter sequence of a driver, which replaces the one of the description of its platform.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb.</param>
	/// <param name="deviceType">The key of the driver.</param>
	/// <param name="sequence">The characters of the sequence, or one of the names <c>CR</c>, <c>LF</c> and <c>CRLF</c> (<see cref="EnterSequenceText.Parse"/>).</param>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, <paramref name="deviceType"/> is blank or not a valid name, or <paramref name="sequence"/> is not a valid sequence.</exception>
	/// <remarks>A driver that is not in the drivers scope is a problem, as for an update. A later call replaces an earlier one. Nothing is changed when an argument is refused.</remarks>
	internal static void UpdateEnterSequence(IDriversBuilder builder, string owner, string deviceType, string sequence)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		string key = deviceType.Trim();
		FeatureNames.Require(key, nameof(deviceType));
		string characters = EnterSequenceText.Parse(sequence, nameof(sequence));

		DriverModel model = DriverModel.For(builder.Services);
		if (model.FindDriver(key) is not { } entry)
		{
			FeatureOperations.ReportNothingToUpdate(builder, owner, FeatureSeams.DRIVER, key, FeatureScope.Container);
			return;
		}

		entry.EnterSequence = characters;
		FeatureOperations.RecordUpdated(builder, owner, FeatureSeams.DRIVER, entry.Name, FeatureScope.Container);
	}

	/// <summary>Adds an alias that resolves like an existing device type.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb.</param>
	/// <param name="alias">The new device type.</param>
	/// <param name="existingDeviceType">A device type that is registered: a key of a driver.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, or an argument is blank or <paramref name="alias"/> is not a valid name.</exception>
	/// <exception cref="DeviceUnsupportedException"><paramref name="existingDeviceType"/> is not registered.</exception>
	internal static void AddAlias(IDriversBuilder builder, string owner, string alias, string existingDeviceType)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		ArgumentException.ThrowIfNullOrWhiteSpace(alias);
		ArgumentException.ThrowIfNullOrWhiteSpace(existingDeviceType);
		string name = alias.Trim();
		FeatureNames.Require(name, nameof(alias));

		DriverModel model = DriverModel.For(builder.Services);
		DriverEntry target = model.FindByName(existingDeviceType) ?? throw new DeviceUnsupportedException($"Cannot alias '{alias}': device type '{existingDeviceType}' is not registered.");
		string key = DriverFeatureKeys.Alias(name);
		if (model.FindAlias(name) is { } existing)
		{
			if (!string.Equals(existing.TargetPlatform, target.Name, StringComparison.OrdinalIgnoreCase))
			{
				FeatureOperations.ReportProblem(builder, owner, FeatureSeams.PLATFORM_DATA, key, OtherValueText(existing.Owner, owner));
			}

			return;
		}

		if (model.IsNameTaken(name, except: null))
		{
			FeatureOperations.ReportProblem(builder, owner, FeatureSeams.PLATFORM_DATA, key, ALIAS_NAME_TAKEN);
			return;
		}

		model.AddAlias(new DriverModel.AliasEntry(name, existingDeviceType.Trim(), target.Name, owner));
		FeatureOperations.RecordAdded(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);
	}

	/// <summary>Removes an alias that was added by name.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb; the actor, never a filter.</param>
	/// <param name="alias">The alias.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> or <paramref name="alias"/> is not a valid name.</exception>
	internal static void RemoveAlias(IDriversBuilder builder, string owner, string alias)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		ArgumentException.ThrowIfNullOrWhiteSpace(alias);
		string name = alias.Trim();
		FeatureNames.Require(name, nameof(alias));

		DriverModel model = DriverModel.For(builder.Services);
		string key = DriverFeatureKeys.Alias(name);
		if (model.FindAlias(name) is not { } existing)
		{
			FeatureOperations.ReportNothingToRemove(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);
			return;
		}

		model.RemoveAlias(existing);
		FeatureOperations.RecordRemoved(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);
	}

	/// <summary>Adds the command set of a file transfer.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb.</param>
	/// <param name="commandSet">The command set.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, or the name of <paramref name="commandSet"/> is blank or not a valid name.</exception>
	internal static void AddCommandSet(IDriversBuilder builder, string owner, FileTransferCommandSet commandSet)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		ArgumentNullException.ThrowIfNull(commandSet);
		ArgumentException.ThrowIfNullOrWhiteSpace(commandSet.Name, nameof(commandSet));
		FeatureNames.Require(commandSet.Name, nameof(commandSet));

		DriverModel model = DriverModel.For(builder.Services);
		string key = DriverFeatureKeys.CommandSet(commandSet.Name);
		if (model.FindCommandSet(commandSet.Name) is { } existing)
		{
			if (!IsSame(existing.Set, commandSet))
			{
				FeatureOperations.ReportProblem(builder, owner, FeatureSeams.PLATFORM_DATA, key, OtherValueText(existing.Owner, owner));
			}

			return;
		}

		model.AddCommandSet(new DriverModel.CommandSetEntry(commandSet, owner));
		FeatureOperations.RecordAdded(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);
	}

	/// <summary>Removes the command set of a file transfer.</summary>
	/// <param name="builder">The drivers scope the verb was called on.</param>
	/// <param name="owner">The package that supplies the verb; the actor, never a filter.</param>
	/// <param name="name">The name of the command set, compared ordinally.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> or <paramref name="name"/> is not a valid name.</exception>
	internal static void RemoveCommandSet(IDriversBuilder builder, string owner, string name)
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		FeatureNames.Require(name, nameof(name));

		DriverModel model = DriverModel.For(builder.Services);
		string key = DriverFeatureKeys.CommandSet(name);
		if (model.FindCommandSet(name) is not { } existing)
		{
			FeatureOperations.ReportNothingToRemove(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);
			return;
		}

		model.RemoveCommandSet(existing);
		FeatureOperations.RecordRemoved(builder, owner, FeatureSeams.PLATFORM_DATA, key, FeatureScope.Container);
	}

	private static void RemoveEntry(IDriversBuilder builder, DriverModel model, string owner, DriverEntry entry)
	{
		IReadOnlyList<DriverModel.Dependent> dependents = model.RemoveDriver(entry);
		FeatureOperations.RecordRemoved(builder, owner, FeatureSeams.DRIVER, entry.Name, FeatureScope.Container);
		foreach (DriverModel.Dependent dependent in dependents)
		{
			if (dependent.Logged)
			{
				_ = builder.RecordFeature(dependent.Seam, dependent.Key, FeatureAction.Removed, FeatureScope.Container, owner);
			}

			if (!string.Equals(dependent.Owner, owner, StringComparison.Ordinal))
			{
				FeatureOperations.ReportInformation(builder, dependent.Owner, dependent.Seam, dependent.Key, dependent.Text);
			}
		}
	}

	private static void CheckDefinition(DriverDefinition driver, string parameterName)
	{
		ArgumentNullException.ThrowIfNull(driver.Group, parameterName);
		ArgumentNullException.ThrowIfNull(driver.Platform, parameterName);
		ArgumentNullException.ThrowIfNull(driver.Factory, parameterName);
		if (!FeatureNames.IsValidName(driver.Group))
		{
			throw new ArgumentException("The group of a driver must be 1 to 64 letters, digits, dots, hyphens or underscores.", parameterName);
		}

		IReadOnlyList<PlatformViolation> violations = driver.Platform.Validate();
		if (violations.Count > 0)
		{
			throw new ArgumentException("The platform descriptor is not valid: " + string.Join(' ', violations.Select(static violation => $"{violation.Path}: {violation.Message}")), parameterName);
		}

		if (!FeatureNames.IsValidName(driver.Platform.Name))
		{
			throw new ArgumentException("The name of the platform of a driver must be 1 to 64 letters, digits, dots, hyphens or underscores.", parameterName);
		}
	}

	// A command set is the same when it is the same object, or when it is of the same type with the same name and settings: a verb that creates its command set on each call, once for each credential domain, adds it once.
	private static bool IsSame(FileTransferCommandSet existing, FileTransferCommandSet added) =>
		ReferenceEquals(existing, added)
		|| (existing.GetType() == added.GetType()
			&& string.Equals(existing.Name, added.Name, StringComparison.Ordinal)
			&& existing.HashAlgorithm == added.HashAlgorithm
			&& string.Equals(existing.DefaultFileSystem, added.DefaultFileSystem, StringComparison.Ordinal));

	private static bool IsSame(DriverDefinition existing, DriverDefinition added) =>
		string.Equals(existing.Group, added.Group, StringComparison.OrdinalIgnoreCase)
		&& (ReferenceEquals(existing.Platform, added.Platform) || existing.Platform.Equals(added.Platform))
		&& existing.Factory.Equals(added.Factory);

	private static bool DescriptionHolds(DriverModel model, string platform, string extensionKey) =>
		model.FindByName(platform) is { } driver && driver.Definition.Platform.Extensions.ContainsKey(extensionKey);

	private static string OtherValueText(string heldBy, string owner) => string.Equals(heldBy, owner, StringComparison.Ordinal) ? DATA_HAS_OTHER_VALUE : FeatureOperations.ADDED_BY_ANOTHER_OWNER;
}
