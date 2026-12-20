// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The data that describes how to talk to one kind of network device: its names, its terminal and prompt, how a session is prepared, how privilege and configuration modes are entered, what a
/// rejection looks like, and how configuration is committed and saved.
/// </summary>
/// <remarks>
/// <para>
/// A descriptor is <b>pure data</b>. It holds no delegate and no compiled <see cref="Regex"/>: patterns are text with their <see cref="RegexOptions"/>, so the same shape can be filled by a compiled
/// driver today and by a declarative platform definition later, and the engine decides how to compile and bound every expression. What data cannot express (a login that shows a dialog, a
/// block structure, a commit that asks questions) stays in code: a driver overrides the matching hook, which receives a <see cref="DriverContext"/>, and the descriptor still supplies
/// everything else.
/// </para>
/// <para>
/// A descriptor is immutable. Change one with a <see langword="with"/> expression; nested parts are records too, so <c>descriptor with { Commit = descriptor.Commit with { ... } }</c> works.
/// Collections are copied when they are assigned, so the list a creator keeps cannot change a descriptor afterwards. Record equality compares those lists, and the dictionary of the
/// <see cref="Extensions"/>, by reference, so do not use <c>==</c> to compare two descriptors by content.
/// </para>
/// <para>
/// <see cref="Validate"/> checks a descriptor and returns <b>every</b> problem at once, so an author fixes a whole definition in one pass. It checks each part, then the agreement between
/// the parts (a platform with an enable step needs a rule that recognizes the enable prompt; a candidate platform needs a success marker). It never throws and never quotes a value.
/// </para>
/// </remarks>
public sealed record PlatformDescriptor
{
	/// <summary>Gets the canonical device type of the platform.</summary>
	/// <value>
	/// A lower-case name of letters, digits, and underscores that starts with a letter, for example <c>cisco_ios</c>. It names the platform and no protocol: the registry holds this name and each of <see cref="Aliases"/> as its keys,
	/// and the way the platform accepts a session to log in is <see cref="AcceptedLogins"/>. Surrounding white space is removed when it is assigned.
	/// </value>
	public required string Name { get; init => field = value?.Trim() ?? string.Empty; }

	/// <summary>Gets the other device types that resolve to this platform.</summary>
	/// <value>A list of names under the same rules as <see cref="Name"/>; empty by default. The list is copied when it is assigned.</value>
	public IReadOnlyList<string> Aliases { get; init => field = [.. DescriptorChecks.Copy(value).Select(static alias => alias?.Trim() ?? string.Empty)]; } = [];

	/// <summary>Gets a value indicating whether the device has no shell, so that only protocols with a connection of their own reach it.</summary>
	/// <value><see langword="false"/> by default.</value>
	/// <remarks>
	/// Such a platform describes no command line: it accepts no login style (<see cref="AcceptedLogins"/> is empty), so a call over a session protocol is refused, and it has no login dialog, setup step, privileged or configuration
	/// mode, rejection pattern, commit model, save or configuration command, detection probe, file transfer or further channel, each of which <see cref="Validate"/> reports. <see cref="Terminal"/> and <see cref="Prompt"/> keep their
	/// defaults and are never used. <see cref="Extensions"/> apply as they do to every platform.
	/// </remarks>
	[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
	public bool HasNoShell { get; init; }

	/// <summary>Gets the login styles a session protocol may declare to reach the platform.</summary>
	/// <value>
	/// A list of distinct <see cref="TransportLoginStyle"/> values, non-empty unless the platform has no shell (<see cref="HasNoShell"/>); <see cref="TransportLoginStyle.TransportAuthenticated"/> only by default. <see cref="TransportLoginStyle.Unspecified"/> and any number that is not a member of the
	/// enumeration are not login styles and are reported by <see cref="Validate"/>. The list is copied when it is assigned.
	/// </value>
	/// <remarks>
	/// A platform states how a device logs in, never which protocol carries the session: a call is accepted when the login style of the session protocol of its credential domain (<see cref="TransportDescriptor.Login"/>) is one
	/// of these, whatever the protocol is named. A platform that accepts <see cref="TransportLoginStyle.TransportAuthenticated"/> is one whose login is done by the transport while it connects, and a platform that accepts
	/// <see cref="TransportLoginStyle.InBandDialog"/> is one whose login can be a dialog in the session; a platform with a dialog login accepts the in-band dialog style (<see cref="DialogLogin"/>, and <see cref="Validate"/> reports a platform
	/// that has one and does not). The values are kept in the order given.
	/// </remarks>
	public IReadOnlyList<TransportLoginStyle> AcceptedLogins { get; init => field = DescriptorChecks.Copy(value); } = [TransportLoginStyle.TransportAuthenticated];

	/// <summary>Gets how a session logs in when its protocol logs in with an in-band dialog.</summary>
	/// <value>
	/// A <see cref="DialogLoginSpec"/>, or <see langword="null"/> (the default) when nothing is exchanged: a device reached by a session whose protocol logs in with an in-band dialog is then taken to be at its prompt already, like a terminal server. A platform that
	/// sets it accepts <see cref="TransportLoginStyle.InBandDialog"/> in <see cref="AcceptedLogins"/>.
	/// </value>
	/// <remarks>It applies to a session whose protocol logs in with an in-band dialog (<see cref="TransportLoginStyle.InBandDialog"/>), whatever the protocol is named. A protocol whose transport authenticates never runs it, and a dialog after such a login is the business of the driver.</remarks>
	public DialogLoginSpec? DialogLogin { get; init; }

	/// <summary>Gets the family whose volatile-line patterns <see cref="ConfigNormalizer"/> applies to the configuration of this platform.</summary>
	/// <value>
	/// <see cref="ConfigFamilyId.All"/> by default, which applies the patterns of every family (each is anchored to a sentinel only its own platform prints). The family covers the name of the platform
	/// and its aliases.
	/// </value>
	/// <remarks>
	/// The normalizer that the container hands to the client reads it from the driver registry of the container, for every device type that resolves to this platform. A normalizer made with the public constructor has no
	/// registry and knows the built-in platforms by name, so a platform of a host is normalized by it only through the container. A family the library does not know (<see cref="ConfigFamilyId.FromName"/>) applies only the
	/// patterns every platform shares.
	/// </remarks>
	public ConfigFamilyId ConfigFamily { get; init; } = ConfigFamilyId.All;

	/// <summary>Gets the platform name used to pick a parsing template for the output of this platform.</summary>
	/// <value>A name under the same rules as <see cref="Name"/>, or <see langword="null"/> (the default) to use <see cref="Name"/>.</value>
	public string? TemplatePlatform { get; init; }

	/// <summary>Gets the template platforms that are tried, in this order, after the template platform of the device type when that one gave no records.</summary>
	/// <value>
	/// A list of names under the same rules as <see cref="Name"/>, without duplicates; empty by default, which means the template platform is the only one. The list is copied when it is assigned. A name that repeats the
	/// template platform of a device type (ignoring case) is tried once: the description of Cisco IOS lists <c>cisco_ios</c>, which is the template platform of <c>cisco_ios</c> itself and the fallback of its aliases
	/// <c>cisco_xe</c> and <c>cisco_ioswlc</c>, whose template platform is their own name.
	/// </value>
	/// <remarks>
	/// It is read by <see cref="DeviceDriver.GetTemplatePlatforms(string)"/>; a driver that wants other fallbacks than its description lists overrides that method.
	/// </remarks>
	public IReadOnlyList<string> TemplateFallbackPlatforms { get; init => field = [.. DescriptorChecks.Copy(value).Select(static platform => platform?.Trim() ?? string.Empty)]; } = [];

	/// <summary>Gets the name of the file-transfer platform (the set of device commands used to check space, hash, and stage a file) that this platform uses.</summary>
	/// <value>A name under the same rules as <see cref="Name"/>, or <see langword="null"/> (the default) when the platform has no file transfer.</value>
	public string? FileTransferPlatform { get; init; }

	/// <summary>Gets whether the device accepts further channels (an exec channel for SCP) on the connection that carries the CLI shell.</summary>
	/// <value><see langword="false"/> by default, which makes the client charge a second connection slot for a file transfer. Linux hosts multiplex; most network operating systems do not.</value>
	public bool SupportsMultipleChannels { get; init; }

	/// <summary>Gets the terminal of the platform.</summary>
	/// <value>A <see cref="TerminalSpec"/>; the defaults of a generic CLI. A <see langword="null"/> assignment becomes the defaults.</value>
	public TerminalSpec Terminal { get; init => field = value ?? new TerminalSpec(); } = new();

	/// <summary>Gets the prompt of the platform and the rules that map it to a mode.</summary>
	/// <value>A <see cref="PromptSpec"/>; <c>#</c> and <c>&gt;</c> terminators by default. A <see langword="null"/> assignment becomes the defaults.</value>
	public PromptSpec Prompt { get; init => field = value ?? new PromptSpec(); } = new();

	/// <summary>Gets the commands that prepare a session, in the order they are run.</summary>
	/// <value>A list of steps; empty by default. They run after the first prompt was found. The list is copied when it is assigned.</value>
	public IReadOnlyList<SetupStep> Setup { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets how a session enters and leaves the privileged mode.</summary>
	/// <value>An <see cref="EnableSpec"/>, or <see langword="null"/> (the default) when the platform has no privileged mode.</value>
	public EnableSpec? Enable { get; init; }

	/// <summary>Gets how a session enters and leaves the configuration mode.</summary>
	/// <value>A <see cref="ConfigSpec"/>, or <see langword="null"/> (the default) when the platform has no configuration mode.</value>
	public ConfigSpec? Config { get; init; }

	/// <summary>Gets the patterns that recognize a rejection, each with the evidence it was written from.</summary>
	/// <value>A list of patterns; empty by default, which means no reply is ever taken for a rejection. The list is copied when it is assigned.</value>
	public IReadOnlyList<ErrorPattern> ErrorPatterns { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets when configuration takes effect and how a commit is written and judged.</summary>
	/// <value>A <see cref="CommitSpec"/>; no commit model by default. A <see langword="null"/> assignment becomes the defaults.</value>
	public CommitSpec Commit { get; init => field = value ?? new CommitSpec(); } = new();

	/// <summary>Gets how the running configuration is written to storage.</summary>
	/// <value>A <see cref="SaveSpec"/>, or <see langword="null"/> (the default) when the platform has nothing to save.</value>
	public SaveSpec? Save { get; init; }

	/// <summary>Gets the commands that display the configuration of the platform.</summary>
	/// <value>A <see cref="ConfigRetrievalSpec"/>; no command by default, which makes the platform one whose configuration the caller must name a command for. A <see langword="null"/> assignment becomes the defaults.</value>
	public ConfigRetrievalSpec Retrieval { get; init => field = value ?? new ConfigRetrievalSpec(); } = new();

	/// <summary>Gets the waiting times of the platform.</summary>
	/// <value>A <see cref="TimingSpec"/>; a 200 ms settle for setup and mode checks and none for commands by default. A <see langword="null"/> assignment becomes the defaults.</value>
	public TimingSpec Timing { get; init => field = value ?? new TimingSpec(); } = new();

	/// <summary>Gets the probes that recognize the platform.</summary>
	/// <value>A list of signatures; empty by default, which makes the platform undetectable. The list is copied when it is assigned.</value>
	public IReadOnlyList<DetectionSignature> Detection { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets the typed data that packages built on NetTiller hold about the platform, by key.</summary>
	/// <value>
	/// A read-only dictionary of <see cref="IPlatformExtension"/>, each held under its own <see cref="IPlatformExtension.Key"/>; empty by default. The dictionary is copied when it is assigned, into a frozen one that
	/// compares keys by exact text (a <see langword="null"/> assignment is the empty dictionary), so the one a creator keeps cannot change a descriptor afterwards, and a read is safe from any thread.
	/// </value>
	/// <remarks>
	/// <para>
	/// A <see langword="with"/> expression copies the field, so a descriptor derived from another shares its dictionary and inherits every extension. A derived descriptor that must not inherit them assigns
	/// <see cref="Extensions"/> itself; <see cref="WithExtension"/> adds or replaces one entry. Read an entry by its type with <see cref="TryGetExtension{T}"/>. A package that does not own the descriptor does
	/// not change it: it attaches an extension to the platform in a <see cref="DeviceDriverRegistry"/>, which answers the merged descriptor from <see cref="DeviceDriverRegistry.TryGetPlatform"/>.
	/// </para>
	/// <para>
	/// <see cref="Validate"/> checks the keys (a key that is not valid is reported by its position, never quoted), that no value is <see langword="null"/>, that each value reports the key it is held under, and
	/// each value itself, under the path <c>Extensions[key]</c>.
	/// </para>
	/// </remarks>
	public IReadOnlyDictionary<string, IPlatformExtension> Extensions { get; init => field = DescriptorChecks.CopyExtensions(value); } = FrozenDictionary<string, IPlatformExtension>.Empty;

	/// <summary>Gets the extension that is held under a key, as the type that was asked for.</summary>
	/// <typeparam name="T">The type of the extension.</typeparam>
	/// <param name="key">The key, compared by exact text.</param>
	/// <param name="extension">The extension when found.</param>
	/// <returns><see langword="true"/> when the descriptor holds, under <paramref name="key"/>, an extension that is a <typeparamref name="T"/>; <see langword="false"/> for a missing key, a <see langword="null"/> value, or a value of another type.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	/// <remarks>The type is fixed at the call site and the answer is a type test, so the read needs no reflection and is safe for trimming and native AOT.</remarks>
	public bool TryGetExtension<T>(string key, [NotNullWhen(true)] out T? extension)
		where T : class, IPlatformExtension
	{
		ArgumentNullException.ThrowIfNull(key);

		if (Extensions.TryGetValue(key, out IPlatformExtension? value) && value is T typed)
		{
			extension = typed;
			return true;
		}

		extension = null;
		return false;
	}

	/// <summary>Creates a copy of this descriptor that holds an extension.</summary>
	/// <param name="extension">The extension. It replaces the entry held under its <see cref="IPlatformExtension.Key"/>, if there is one.</param>
	/// <returns>A new descriptor that differs from this one in that entry only; this descriptor is not changed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="extension"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The <see cref="IPlatformExtension.Key"/> of <paramref name="extension"/> is <see langword="null"/>, which no entry can be held under. A key that is not valid is not refused here; <see cref="Validate"/> reports it.</exception>
	public PlatformDescriptor WithExtension(IPlatformExtension extension)
	{
		ArgumentNullException.ThrowIfNull(extension);

		string key = extension.Key ?? throw new ArgumentException("An extension has a key.", nameof(extension));
		Dictionary<string, IPlatformExtension> merged = new(Extensions, StringComparer.Ordinal) { [key] = extension };
		return this with { Extensions = merged };
	}

	/// <summary>Finds every problem with this descriptor.</summary>
	/// <returns>
	/// The violations, in the order of the members; empty when the descriptor is valid. Every problem is reported, not only the first. The messages are fixed text and never quote a value of the
	/// descriptor.
	/// </returns>
	/// <remarks>
	/// The check is pure: it reads the descriptor, constructs each pattern once to find out whether it is usable, and discards it. It does not touch a device and does not throw for any content of
	/// the descriptor.
	/// </remarks>
	public IReadOnlyList<PlatformViolation> Validate()
	{
		List<PlatformViolation> violations = [];

		ValidateNames(violations);
		ValidateAcceptedLogins(violations);
		DialogLogin?.Validate(nameof(DialogLogin), violations);
		ValidatePlatformName(nameof(TemplatePlatform), TemplatePlatform, violations);
		ValidateTemplateFallbackPlatforms(violations);
		ValidatePlatformName(nameof(FileTransferPlatform), FileTransferPlatform, violations);

		Terminal.Validate(nameof(Terminal), violations);
		Prompt.Validate(nameof(Prompt), violations);
		ValidateSetup(violations);
		Enable?.Validate(nameof(Enable), violations);
		Config?.Validate(nameof(Config), violations);
		ValidateErrorPatterns(violations);
		Commit.Validate(nameof(Commit), violations);
		Save?.Validate(nameof(Save), violations);
		Retrieval.Validate(nameof(Retrieval), violations);
		Timing.Validate(nameof(Timing), violations);
		ValidateDetection(violations);
		ValidateExtensions(violations);

		ValidateAgreement(violations);
		ValidateNoShell(violations);
		return violations;
	}

	/// <summary>Determines whether text is a platform name: lower case, letters, digits, and underscores, starting with a letter.</summary>
	/// <param name="value">The text, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when it is.</returns>
	internal static bool IsPlatformName(string? value)
	{
		if (string.IsNullOrEmpty(value) || !char.IsAsciiLetterLower(value[0]))
		{
			return false;
		}

		foreach (char character in value)
		{
			if (!char.IsAsciiLetterLower(character) && !char.IsAsciiDigit(character) && character != '_')
			{
				return false;
			}
		}

		return true;
	}

	private static void ValidatePlatformName(string path, string? value, List<PlatformViolation> violations)
	{
		if (value is not null && !IsPlatformName(value))
		{
			DescriptorChecks.Add(violations, path, "A platform name is lower case: letters, digits, and underscores, starting with a letter.");
		}
	}

	private void ValidateTemplateFallbackPlatforms(List<PlatformViolation> violations)
	{
		HashSet<string> seen = new(StringComparer.Ordinal);
		for (int index = 0; index < TemplateFallbackPlatforms.Count; index++)
		{
			string path = $"{nameof(TemplateFallbackPlatforms)}[{index}]";
			string platform = TemplateFallbackPlatforms[index];
			ValidatePlatformName(path, platform, violations);
			if (IsPlatformName(platform) && !seen.Add(platform))
			{
				DescriptorChecks.Add(violations, path, "A template fallback platform is listed twice.");
			}
		}
	}

	private void ValidateNames(List<PlatformViolation> violations)
	{
		HashSet<string> seen = new(StringComparer.Ordinal);
		CheckDeviceType(nameof(Name), Name, seen, violations);
		for (int index = 0; index < Aliases.Count; index++)
		{
			CheckDeviceType($"{nameof(Aliases)}[{index}]", Aliases[index], seen, violations);
		}
	}

	private static void CheckDeviceType(string path, string value, HashSet<string> seen, List<PlatformViolation> violations)
	{
		if (!IsPlatformName(value))
		{
			DescriptorChecks.Add(violations, path, "A device type is lower case: letters, digits, and underscores, starting with a letter.");
			return;
		}

		if (!seen.Add(value))
		{
			DescriptorChecks.Add(violations, path, "A device type is listed twice.");
		}
	}

	private void ValidateNoShell(List<PlatformViolation> violations)
	{
#pragma warning disable GBNP0003 // the shell-less platform belongs to the experimental endpoint model
		if (!HasNoShell)
		{
			return;
		}
#pragma warning restore GBNP0003

		(string Member, bool Stated)[] members =
		[
			(nameof(AcceptedLogins), AcceptedLogins.Count > 0),
			(nameof(DialogLogin), DialogLogin is not null),
			(nameof(FileTransferPlatform), FileTransferPlatform is not null),
			(nameof(SupportsMultipleChannels), SupportsMultipleChannels),
			(nameof(Setup), Setup.Count > 0),
			(nameof(Enable), Enable is not null),
			(nameof(Config), Config is not null),
			(nameof(ErrorPatterns), ErrorPatterns.Count > 0),
			(nameof(Commit), Commit.Model != CommitModel.None),
			(nameof(Save), Save is not null),
			(nameof(Retrieval), Retrieval.RunningCommand is not null || Retrieval.StartupCommand is not null),
			(nameof(Detection), Detection.Count > 0),
		];
		foreach ((string member, bool stated) in members)
		{
			if (stated)
			{
				DescriptorChecks.Add(violations, member, "A platform without a shell has none of this.");
			}
		}
	}

	private void ValidateAcceptedLogins(List<PlatformViolation> violations)
	{
#pragma warning disable GBNP0003 // the shell-less platform belongs to the experimental endpoint model
		if (AcceptedLogins.Count == 0 && !HasNoShell)
#pragma warning restore GBNP0003
		{
			DescriptorChecks.Add(violations, nameof(AcceptedLogins), "At least one login style is required.");
		}

		// Only a style that is valid can be listed twice: one that is not is reported where it stands, each time.
		HashSet<TransportLoginStyle> seen = [];
		for (int index = 0; index < AcceptedLogins.Count; index++)
		{
			string path = $"{nameof(AcceptedLogins)}[{index}]";
			TransportLoginStyle style = AcceptedLogins[index];
			if (style == TransportLoginStyle.Unspecified || !Enum.IsDefined(style))
			{
				DescriptorChecks.Add(violations, path, ProtocolSupport.UNDEFINED_LOGIN_STYLE);
			}
			else if (!seen.Add(style))
			{
				DescriptorChecks.Add(violations, path, "A login style is listed twice.");
			}
		}
	}

	private void ValidateSetup(List<PlatformViolation> violations)
	{
		DescriptorChecks.ValidateEach(violations, nameof(Setup), Setup, "A step must not be null.", static (step, path, found) => step.Validate(path, found));
		int paging = Setup.Count(static step => step?.Role == SetupStepRole.Paging);
		int width = Setup.Count(static step => step?.Role == SetupStepRole.Width);
		if (paging > 1 || width > 1)
		{
			DescriptorChecks.Add(violations, nameof(Setup), "A platform has at most one paging step and one width step.");
		}

		if (Prompt.BasePromptAfterSetup && Setup.Any(static step => step?.RefreshPrompt == true))
		{
			DescriptorChecks.Add(violations, nameof(Setup), "A platform that finds the base prompt after its setup needs no step that finds the prompt again.");
		}
	}

	private void ValidateErrorPatterns(List<PlatformViolation> violations)
	{
		DescriptorChecks.ValidateEach(violations, nameof(ErrorPatterns), ErrorPatterns, "A pattern must not be null.", static (pattern, path, found) => pattern.Validate(path, found));
	}

	private void ValidateDetection(List<PlatformViolation> violations)
	{
		DescriptorChecks.ValidateEach(violations, nameof(Detection), Detection, "A signature must not be null.", static (signature, path, found) => signature.Validate(path, found));
	}

	private void ValidateExtensions(List<PlatformViolation> violations)
	{
		if (Extensions.Count == 0)
		{
			return;
		}

		// A frozen dictionary enumerates in no defined order, so the entries are judged in ordinal order, which also numbers the keys that are not valid the same way every time.
		KeyValuePair<string, IPlatformExtension>[] entries = [.. Extensions.OrderBy(static entry => entry.Key, StringComparer.Ordinal)];
		for (int index = 0; index < entries.Length; index++)
		{
			string key = entries[index].Key;
			if (!DescriptorChecks.IsExtensionKey(key))
			{
				// The key is not quoted, and neither is anything that would carry it in a path: the entry is reported by its position and its value is not judged.
				DescriptorChecks.Add(violations, $"{nameof(Extensions)}[{index}]", DescriptorChecks.EXTENSION_KEY_MESSAGE);
				continue;
			}

			string path = $"{nameof(Extensions)}[{key}]";
			if (entries[index].Value is not { } extension)
			{
				DescriptorChecks.Add(violations, path, "An extension must not be null.");
				continue;
			}

			if (!string.Equals(extension.Key, key, StringComparison.Ordinal))
			{
				DescriptorChecks.Add(violations, path, "The key of an extension must equal the key it is held under.");
			}

			extension.Validate(path, violations);
		}
	}

	private void ValidateAgreement(List<PlatformViolation> violations)
	{
		if (DialogLogin is not null && !AcceptedLogins.Contains(TransportLoginStyle.InBandDialog))
		{
			DescriptorChecks.Add(violations, nameof(DialogLogin), "A login dialog needs the in-band dialog login style.");
		}

		if (Enable is not null && !HasModeRule(PlatformMode.Enable))
		{
			DescriptorChecks.Add(violations, $"{nameof(Prompt)}.{nameof(PromptSpec.Modes)}", "A platform with an enable step needs a mode rule that recognizes the enable prompt.");
		}
		else if (Enable is null && HasModeRule(PlatformMode.Enable))
		{
			DescriptorChecks.Add(violations, $"{nameof(Prompt)}.{nameof(PromptSpec.Modes)}", "A platform without an enable step has no enable mode: its login mode is the user mode.");
		}

		if (Save?.RunsIn is PlatformMode.Config or PlatformMode.Candidate && Config is null)
		{
			DescriptorChecks.Add(violations, $"{nameof(Save)}.{nameof(SaveSpec.RunsIn)}", "A save that runs in a configuration mode needs a configuration mode.");
		}

		if (Config is null)
		{
			ValidateWithoutConfig(violations);
		}
		else
		{
			ValidateWithConfig(violations);
		}

		for (int index = 0; index < ErrorPatterns.Count; index++)
		{
			ErrorScope? scope = ErrorPatterns[index]?.Scope;
			string path = $"{nameof(ErrorPatterns)}[{index}].{nameof(ErrorPattern.Scope)}";
			if (scope == ErrorScope.ConfigLine && Config is null)
			{
				DescriptorChecks.Add(violations, path, "A platform without a configuration mode has no configuration lines to reject.");
			}
			else if (scope == ErrorScope.Commit && Commit.Model != CommitModel.Candidate)
			{
				DescriptorChecks.Add(violations, path, "Only a candidate platform has a commit to reject.");
			}
			else if (scope == ErrorScope.Save && Save is null)
			{
				DescriptorChecks.Add(violations, path, "A platform without a save command has no save to reject.");
			}
		}
	}

	private void ValidateWithoutConfig(List<PlatformViolation> violations)
	{
		if (Commit.Model != CommitModel.None)
		{
			DescriptorChecks.Add(violations, $"{nameof(Commit)}.{nameof(CommitSpec.Model)}", "A platform without a configuration mode has no commit model.");
		}
	}

	private void ValidateWithConfig(List<PlatformViolation> violations)
	{
		if (Commit.Model == CommitModel.None)
		{
			DescriptorChecks.Add(violations, $"{nameof(Commit)}.{nameof(CommitSpec.Model)}", "A platform with a configuration mode needs a commit model: lines take effect at once or on a commit.");
		}

		if (Config!.IsEnableMode)
		{
			if (Enable is null)
			{
				DescriptorChecks.Add(violations, nameof(Config), "A configuration mode that is the privileged mode needs an enable step.");
			}
		}
		else if (!HasModeRule(Config.TargetMode))
		{
			DescriptorChecks.Add(violations, $"{nameof(Prompt)}.{nameof(PromptSpec.Modes)}", "A platform with a configuration mode needs a mode rule that recognizes its prompt.");
		}

		if (Config.TargetMode == PlatformMode.Candidate && Commit.Model != CommitModel.Candidate)
		{
			DescriptorChecks.Add(violations, nameof(Config), "A candidate configuration mode needs the candidate commit model.");
		}
	}

	private bool HasModeRule(PlatformMode mode) => Prompt.Modes.Any(rule => rule?.Mode == mode);
}
