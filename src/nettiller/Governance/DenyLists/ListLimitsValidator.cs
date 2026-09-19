// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// Holds the lists of dangerous commands that are attached to the platforms of the driver registry to the limits of <see cref="DenyListsOptions"/>, when the options are validated.
/// </summary>
/// <remarks>
/// <para>
/// The check of a list that does not read the options is the one the list makes of itself (<see cref="DangerousCommandList.Validate"/>), which runs inside the verb that attaches it, before the container is built, and cannot know the options. This check
/// runs when the host starts, reads the list of every platform of the registry once (an alias of a platform is its platform), and fails when a list holds more commands than <see cref="DenyListsOptions.MaxPatternsPerList"/> or a command longer than
/// <see cref="DenyListsOptions.MaxPatternLength"/>. A message names the platform, which follows the grammar of a platform name, the option and its limit, and never a command. It looks at the lists that are attached, whoever attached them, and a platform
/// that has no list is not looked at.
/// </para>
/// <para>
/// A value of an option that is outside its own limits is reported by <see cref="DenyListsOptionsValidator"/> and is not judged here, so that one wrong value is one message.
/// </para>
/// <para>
/// Reading the lists reads the description of every platform of the registry, which creates the driver of each registration once, as the first request for it would; the registry offers no way to read the attachments of a platform without its description.
/// </para>
/// </remarks>
/// <param name="registry">The driver registry of the container.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<DenyListsOptions>, so it is not actually unused.")]
internal sealed class ListLimitsValidator(DeviceDriverRegistry registry) : IValidateOptions<DenyListsOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, DenyListsOptions options)
	{
		if (options is null || options.MaxPatternLength is < 1 or > DenyListsOptions.LIMIT || options.MaxPatternsPerList is < 1 or > DenyListsOptions.LIMIT)
		{
			return ValidateOptionsResult.Skip;
		}

		List<string> failures = [];
		HashSet<string> seen = new(StringComparer.Ordinal);
		foreach (string deviceType in registry.DeviceTypes)
		{
			if (!registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform) || !seen.Add(platform.Name) || !platform.TryGetExtension(DangerousCommandList.KEY, out DangerousCommandList? list))
			{
				continue;
			}

			if (list.Commands.Count > options.MaxPatternsPerList)
			{
				failures.Add($"The list of dangerous commands of the platform '{platform.Name}' holds more than MaxPatternsPerList ({options.MaxPatternsPerList}) commands.");
			}

			if (list.Commands.Any(command => command.Length > options.MaxPatternLength))
			{
				failures.Add($"The list of dangerous commands of the platform '{platform.Name}' holds a command longer than MaxPatternLength ({options.MaxPatternLength}) characters.");
			}
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
