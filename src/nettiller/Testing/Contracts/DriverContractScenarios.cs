// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every driver must pass, free of any test framework: the checks that say a platform is complete, for the built-in drivers and for a driver of a package alike.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios check the description of a platform (<see cref="PlatformDescriptor"/>) and the way the registry holds its driver, as <c>docs/guide/nettiller/14-adding-a-platform.md</c> describes the work of adding a platform: the descriptor
/// validates, the registry holds exactly the keys that the name and the aliases imply, a platform that can be recognized carries detection signatures that compile, the platform extensions are valid and
/// exactly the declared ones, the file-transfer command set that the descriptor names is in the registry or absent, the template platforms resolve or are declared absent, the prompt rules read the prompts of the device, a
/// session protocol whose login style the platform does not accept is refused whatever the protocol is called, and a session over a scripted device stays within the budget of quiet windows the harness states.
/// </para>
/// <para>
/// An implementation supplies a <see cref="IDriverContractHarness"/>. What a platform may leave out (<see cref="DriverContractCapabilities"/>) it declares, and the scenario checks the declaration against the
/// descriptor in both directions. A scenario that needs data the harness does not have (prompt samples, a scripted device) ends as not applicable (<see cref="ContractNotApplicableException"/>), which a runner reports
/// as a skip with the reason.
/// </para>
/// <para>The set uses no reflection and no test framework, so it can run under any framework by looping over <see cref="All"/>; an adapter of the test framework in use runs each scenario as a test of the same name.</para>
/// </remarks>
public static partial class DriverContractScenarios
{
	/// <summary>Gets the scenarios of the driver contract.</summary>
	/// <value>The scenarios, in the order of the work of adding a platform: the descriptor, the keys, detection, extensions, file transfer, templates, the prompt, the login styles, the cost of a session.</value>
	public static IReadOnlyList<ContractScenario<IDriverContractHarness>> All { get; } =
	[
		new("Descriptor_Validated_ReportsNoViolation", "PlatformDescriptor.Validate: a descriptor that a driver is built on has no violation, so the registry can create the driver.", DescriptorValidatesAsync),
		new("Keys_OfThePlatform_AreRegisteredAsTheNameAndTheAliases", "The registry holds the name and every alias of the platform as a key, and no other key stands for the platform: a key names a platform and no protocol.", KeysAsync),
		new("Detection_OfThePlatform_HasCompilingSignaturesUnlessItIsGeneric", "A platform that can be recognized carries at least one detection signature, the generic platform and a platform without a shell carry none, and every pattern compiles with a priority in range.", DetectionAsync),
		new("Extensions_OfThePlatform_AreValidAndDeclared", "The platform extensions of the descriptor, and those attached to the platform in the registry, pass their own checks and are exactly the keys the harness declares.", ExtensionsAsync),
		new("FileTransfer_OfThePlatform_NamesACommandSetOfTheRegistryOrNone", "The file-transfer command set that the descriptor names is held by the registry, or the platform declares that it cannot transfer files and names none.", FileTransferAsync),
		new("Templates_OfThePlatform_ResolveOrAreDeclaredAbsent", "The template platforms of each device type start with the template platform of the driver, are free of duplicates, and reach templates unless the platform declares none.", TemplatesAsync),
		new("Prompt_OfThePlatform_ReadsTheSamplesOfTheDevice", "The prompt rules of the descriptor recognize every prompt sample, read the mode the sample states, and take none of the other samples for a prompt.", PromptAsync),
		new("Protocols_OfAnyName_AreAcceptedByTheLoginStylesOfTheDescription", "A session opened with DeviceSession.CreateAsync over a protocol of any name is accepted by every key of the platform when the descriptor lists the login style of the protocol, and refused when it does not: a platform is matched by how a protocol logs in and never by what the protocol is called.", LoginStylesAsync),
		new("Setup_OnTheFakeClock_StaysWithinTheExpectedBudget", "Opening a session, running the first command, entering and leaving the configuration mode and closing the session each cost no more fake time than the budget the harness states.", SetupAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<IDriverContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<IDriverContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no driver contract scenario named '{name}'.", nameof(name));
	}

	private static Task DescriptorValidatesAsync(IDriverContractHarness harness, CancellationToken cancellationToken)
	{
		IReadOnlyList<PlatformViolation> violations = harness.Descriptor.Validate();

		ContractCheck.True(violations.Count == 0, $"the descriptor of '{harness.Descriptor.Name}' has {violations.Count} violation(s): {string.Join("; ", violations.Select(static violation => violation.ToString()))}");
		return Task.CompletedTask;
	}

	private static Task KeysAsync(IDriverContractHarness harness, CancellationToken cancellationToken)
	{
		PlatformDescriptor descriptor = harness.Descriptor;
		DeviceDriverRegistry registry = harness.Registry;
		HashSet<string> implied = new([descriptor.Name, .. descriptor.Aliases], StringComparer.OrdinalIgnoreCase);
		HashSet<string> registered = new(RegisteredKeys(registry, descriptor.Name), StringComparer.OrdinalIgnoreCase);

		string[] unexpected = [.. registered.Except(implied, StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal)];
		ContractCheck.True(unexpected.Length == 0, $"the registry holds the key(s) {List(unexpected)} for the platform '{descriptor.Name}', which its name and aliases do not imply; a key names a platform and no protocol");

		string[] missing = [.. implied.Except(registered, StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal)];
		ContractCheck.True(missing.Length == 0, $"the registry lacks the key(s) {List(missing)} that the name and aliases of '{descriptor.Name}' imply; register them");

		return Task.CompletedTask;
	}

	private static Task DetectionAsync(IDriverContractHarness harness, CancellationToken cancellationToken)
	{
		PlatformDescriptor descriptor = harness.Descriptor;
		IReadOnlyList<DetectionSignature> signatures = descriptor.Detection;

#pragma warning disable GBNP0003 // the shell-less platform belongs to the experimental endpoint model
		if (descriptor.HasNoShell)
#pragma warning restore GBNP0003
		{
			// Detection runs on a command line, so such a platform has nothing to be recognized by.
			ContractCheck.True(signatures.Count == 0, $"the platform '{descriptor.Name}' has no shell, but carries {signatures.Count} detection signature(s)");
		}
		else if (harness.Capabilities.IsGeneric)
		{
			ContractCheck.True(signatures.Count == 0, $"the platform '{descriptor.Name}' is declared generic, but carries {signatures.Count} detection signature(s); the generic platform is what a device is when nothing else is known");
		}
		else
		{
			ContractCheck.True(signatures.Count > 0, $"the platform '{descriptor.Name}' carries no detection signature, so a device of it can never be recognized; declare it generic only if it is what a device is when nothing else is known");
		}

		for (int index = 0; index < signatures.Count; index++)
		{
			DetectionSignature signature = signatures[index];
			ContractCheck.True(Compiles(signature.Pattern, signature.Options), $"the pattern of detection signature {index} of '{descriptor.Name}' does not compile");
			ContractCheck.True(
				signature.Priority is >= DetectionSignature.MIN_PRIORITY and <= DetectionSignature.MAX_PRIORITY,
				$"detection signature {index} of '{descriptor.Name}' has priority {signature.Priority}, outside {DetectionSignature.MIN_PRIORITY} to {DetectionSignature.MAX_PRIORITY}");
		}

		return Task.CompletedTask;
	}

	private static Task ExtensionsAsync(IDriverContractHarness harness, CancellationToken cancellationToken)
	{
		PlatformDescriptor own = harness.Descriptor;
		AssertExtensionsValid(own, $"the extensions of the descriptor of '{own.Name}'");

		PlatformDescriptor registered = PlatformOf(harness.Registry, own.Name) ?? throw ContractCheck.Fail($"the registry holds no platform under the name '{own.Name}'");
		AssertExtensionsValid(registered, $"the extensions of '{own.Name}' as the registry answers it");

		string[] declared = [.. harness.Capabilities.ExtensionKeys.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		string[] carried = [.. registered.Extensions.Keys.Order(StringComparer.Ordinal)];
		string[] missing = [.. declared.Except(carried, StringComparer.Ordinal)];
		string[] undeclared = [.. carried.Except(declared, StringComparer.Ordinal)];

		ContractCheck.True(missing.Length == 0, $"the harness declares the extension key(s) {List(missing)}, but the platform '{own.Name}' carries no extension under them");
		ContractCheck.True(undeclared.Length == 0, $"the platform '{own.Name}' carries the extension key(s) {List(undeclared)}, which the harness does not declare");
		return Task.CompletedTask;
	}

	private static void AssertExtensionsValid(PlatformDescriptor descriptor, string subject)
	{
		PlatformViolation[] violations = [.. descriptor.Validate().Where(static violation => violation.Path.StartsWith(nameof(PlatformDescriptor.Extensions) + "[", StringComparison.Ordinal))];
		ContractCheck.True(violations.Length == 0, $"{subject} have {violations.Length} violation(s): {string.Join("; ", violations.Select(static violation => violation.ToString()))}");
	}

	private static Task FileTransferAsync(IDriverContractHarness harness, CancellationToken cancellationToken)
	{
		PlatformDescriptor descriptor = harness.Descriptor;
		string? name = descriptor.FileTransferPlatform;

		if (!harness.Capabilities.HasFileTransfer)
		{
			ContractCheck.True(name is null, $"the harness declares that '{descriptor.Name}' cannot transfer files, but its descriptor names the file-transfer command set {ContractCheck.Describe(name)}");
			return Task.CompletedTask;
		}

		if (name is null)
		{
			throw ContractCheck.Fail($"the harness declares that '{descriptor.Name}' can transfer files, but its descriptor names no file-transfer command set");
		}

		bool found = harness.Registry.TryGetFileTransferCommandSet(name, out FileTransferCommandSet? commandSet);
		ContractCheck.True(found, $"the descriptor of '{descriptor.Name}' names the file-transfer command set {ContractCheck.Describe(name)}, which the registry does not hold; add it with AddFileTransferCommandSet in the drivers scope");
		ContractCheck.Equal(name, commandSet!.Name, "the name of the command set the registry holds under that name");
		return Task.CompletedTask;
	}

	private static Task TemplatesAsync(IDriverContractHarness harness, CancellationToken cancellationToken)
	{
		PlatformDescriptor descriptor = harness.Descriptor;
		IReadOnlyCollection<string>? known = harness.TemplatePlatforms;
		string[] names = [descriptor.Name, .. descriptor.Aliases];
		foreach (string key in names.Where(harness.Registry.IsSupported).Order(StringComparer.Ordinal))
		{
			DeviceDriver driver = harness.Registry.Resolve(key);
			IReadOnlyList<string> platforms = driver.GetTemplatePlatforms(key);

			ContractCheck.True(platforms.Count > 0, $"the driver of '{key}' lists no template platform");
			ContractCheck.Equal(driver.GetTemplatePlatform(key), platforms[0], $"the first template platform of '{key}' (it must be the template platform of the driver)");
			foreach (string platform in platforms)
			{
				ContractCheck.True(!string.IsNullOrWhiteSpace(platform), $"the driver of '{key}' lists a blank template platform");
			}

			ContractCheck.Equal(platforms.Count, platforms.Distinct(StringComparer.OrdinalIgnoreCase).Count(), $"the number of distinct template platforms of '{key}'");

			if (known is null)
			{
				continue;
			}

			bool reaches = platforms.Any(platform => known.Contains(platform, StringComparer.OrdinalIgnoreCase));
			if (harness.Capabilities.HasTemplates)
			{
				ContractCheck.True(reaches, $"the harness declares templates for '{descriptor.Name}', but none of the template platforms of '{key}' ({List(platforms)}) has templates; name a template platform that has, or declare that the platform has none");
			}
			else
			{
				ContractCheck.True(!reaches, $"the harness declares no templates for '{descriptor.Name}', but a template platform of '{key}' ({List(platforms)}) has templates; declare them");
			}
		}

		return Task.CompletedTask;
	}

	private static Task PromptAsync(IDriverContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.PromptSamples.Count > 0, "The harness lists no prompt sample.");

		PromptSpec prompt = harness.Descriptor.Prompt;
		Regex recognizer;
		try
		{
			recognizer = new Regex(PromptPattern(prompt), prompt.PatternOptions, TimeSpan.FromSeconds(5));
		}
		catch (ArgumentException)
		{
			throw ContractCheck.Fail($"the prompt pattern of '{harness.Descriptor.Name}' does not compile");
		}

		for (int index = 0; index < harness.PromptSamples.Count; index++)
		{
			DriverPromptSample sample = harness.PromptSamples[index];
			bool recognized = recognizer.IsMatch(sample.Text);
			if (!sample.IsPrompt)
			{
				ContractCheck.True(!recognized, $"prompt sample {index} {ContractCheck.Describe(sample.Text)} is not a prompt, but the prompt rules of '{harness.Descriptor.Name}' take it for one");
				continue;
			}

			ContractCheck.True(recognized, $"prompt sample {index} {ContractCheck.Describe(sample.Text)} is a prompt, but the prompt rules of '{harness.Descriptor.Name}' do not recognize it");
			if (sample.Mode is { } mode)
			{
				ContractCheck.Equal(mode, ModeOf(prompt, sample.Text), $"the mode read from prompt sample {index} {ContractCheck.Describe(sample.Text)}");
			}
		}

		return Task.CompletedTask;
	}

	// A protocol that the platform has never heard of, once for each way a protocol can log in: the session is opened the way a host opens one, and the probe transport says whether the session got as far as using it.
	private static async Task LoginStylesAsync(IDriverContractHarness harness, CancellationToken cancellationToken)
	{
		PlatformDescriptor descriptor = harness.Descriptor;
		TransportLoginStyle[] styles = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog];

		foreach (string key in RegisteredKeys(harness.Registry, descriptor.Name).Order(StringComparer.Ordinal))
		{
			foreach (TransportLoginStyle style in styles)
			{
				bool accepted = descriptor.AcceptedLogins.Contains(style);
				LoginProbeTransport probe = new();
				await using ConfiguredAsyncDisposable probeDisposal = probe.ConfigureAwait(false);
				Exception? failure = await OpenProbeAsync(harness.Registry, key, style, probe, cancellationToken).ConfigureAwait(false);

				if (accepted)
				{
					ContractCheck.True(failure is not DeviceUnsupportedException, $"the session of '{key}' over a protocol that logs in as {style} was refused ({failure?.Message}), but the descriptor accepts that login style");
					ContractCheck.True(probe.Touched, $"the session of '{key}' over a protocol that logs in as {style} never used the transport, but the descriptor accepts that login style");
				}
				else
				{
					ContractCheck.True(failure is DeviceUnsupportedException, $"the session of '{key}' over a protocol that logs in as {style} was not refused, but the descriptor does not accept that login style");
					ContractCheck.True(probe.Disposed, $"the session of '{key}' over a protocol that logs in as {style} was refused and left the transport open");
				}
			}
		}
	}

	// The failure of the open, which is what the probe makes of it when the match passed: the probe throws at its first use.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session owns the transport and disposes it, also when the open fails.")]
	private static async Task<Exception?> OpenProbeAsync(DeviceDriverRegistry registry, string deviceType, TransportLoginStyle style, LoginProbeTransport probe, CancellationToken cancellationToken)
	{
		TransportDescriptor protocol = ContractProtocols.Custom("contract-probe") with { Login = style };
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = deviceType,
			Username = "netops",
			Password = "contract-p4ssword",
			TimeProvider = new ManualTimeProvider(),
			DriverRegistry = registry,
			Transport = protocol,
		};

		try
		{
			DeviceSession session = await DeviceSession.CreateAsync(probe, options, cancellationToken).ConfigureAwait(false);
			await session.DisposeAsync().ConfigureAwait(false);
			return null;
		}
		catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
		{
			return ex;
		}
	}

	// The registered keys that stand for the platform of a name.
	private static IEnumerable<string> RegisteredKeys(DeviceDriverRegistry registry, string platformName)
	{
		foreach (string key in registry.DeviceTypes)
		{
			if (PlatformOf(registry, key) is { } platform && string.Equals(platform.Name, platformName, StringComparison.Ordinal))
			{
				yield return key;
			}
		}
	}

	private static PlatformDescriptor? PlatformOf(DeviceDriverRegistry registry, string key)
	{
		try
		{
			return registry.TryGetPlatform(key, out PlatformDescriptor? platform) ? platform : null;
		}
		catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
		{
			// A descriptor that does not validate makes the driver constructor throw an ArgumentException whose message lists the paths of the problems and quotes no value, so it is part of the evidence.
			throw ContractCheck.Fail($"the driver registered for the key '{key}' cannot be created: {ex.GetType().Name}{(ex is ArgumentException ? ": " + ex.Message : string.Empty)}");
		}
	}

	private static bool Compiles(string? pattern, RegexOptions options)
	{
		try
		{
			_ = new Regex(pattern!, options, TimeSpan.FromSeconds(5));
			return true;
		}
		catch (ArgumentException)
		{
			return false;
		}
	}

	// The pattern the session recognizes a prompt with: the pattern of the descriptor, or the terminators followed by blanks at the end of the text.
	private static string PromptPattern(PromptSpec prompt)
	{
		if (prompt.Pattern is { } pattern)
		{
			return pattern;
		}

		string alternatives = string.Join('|', prompt.Terminators.Where(static terminator => !string.IsNullOrEmpty(terminator)).Select(Regex.Escape));
		return alternatives.Length == 0 ? @"[^\s\S]" : $@"(?:{alternatives})[ \t]*\z";
	}

	// The mode of a prompt: the mode of the first rule that matches the trimmed text, or the user mode when none does.
	private static PlatformMode ModeOf(PromptSpec prompt, string text)
	{
		string block = text.Trim();
		foreach (ModeRule rule in prompt.Modes)
		{
			if (Regex.IsMatch(block, rule.Pattern, rule.Options, TimeSpan.FromSeconds(5)))
			{
				return rule.Mode;
			}
		}

		return PlatformMode.User;
	}

	private static string List(IEnumerable<string> items) => "[" + string.Join(", ", items.Select(static item => $"'{item}'")) + "]";

	// A transport that serves no device: the first thing a session does with it ends the open, and the probe remembers that it was used.
	private sealed class LoginProbeTransport : IDeviceTransport
	{
		public bool Touched { get; private set; }

		public bool Disposed { get; private set; }

		public bool IsAlive => !Disposed;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => throw Use();

		public string ReadAvailable() => throw Use();

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => throw Use();

		public ValueTask DisposeAsync()
		{
			Disposed = true;
			return ValueTask.CompletedTask;
		}

		private DeviceConnectionException Use()
		{
			Touched = true;
			return new DeviceConnectionException("The probe transport serves no device.");
		}
	}
}
