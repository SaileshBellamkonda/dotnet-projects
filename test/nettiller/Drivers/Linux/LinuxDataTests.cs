// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Tests of the data of the Linux platform with fixed literals: the description of the platform (name, no alias, config family, template and file-transfer platform, the prompt, the mode rules, the privilege elevation and the configuration mode), the fingerprint
/// that detects a Linux shell and its priority against the platforms that run on Linux, and the port-state profile.
/// </summary>
/// <remarks>
/// <para>
/// Every expected value is a literal written out here and never a constant of the package, so a change of the package is a deliberate change of a test. The patterns are exercised with text rows that take the shapes the pattern must take and the look-alikes it must refuse:
/// the bound at the end of the text, a blank at the end, text after the pattern in the same chunk, the letter case, and the gaps made of tabs.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxDataTests
{
	private const string HOST_PROMPT = "\r\nuser@host:~$ ";

	private const string KEY = "linux";

	// The three flag-list patterns of ip link, as the router platforms that read ip link hold them: fixed literals, written out so that a change of one character in the package is a change of a test.
	private const string LINK_OPER_UP = @"^(?:\d+:\s+)?\S+:\s+<(?:[^>]*,)?LOWER_UP(?:,[^>]*)?>";

	private const string LINK_ADMIN_DOWN = @"^(?:\d+:\s+)?\S+:\s+<(?:(?:[^,<>\sU][^,<>\s]*|U[^,<>\sP][^,<>\s]*|U|UP[^,<>\s]+)(?:,(?:[^,<>\sU][^,<>\s]*|U[^,<>\sP][^,<>\s]*|U|UP[^,<>\s]+))*)?>";

	private const string LINK_OPER_DOWN = @"^(?:\d+:\s+)?\S+:\s+<(?:(?:[^,<>\sL][^,<>\s]*|L[^,<>\sO][^,<>\s]*|L|LO[^,<>\sW][^,<>\s]*|LO|LOW[^,<>\sE][^,<>\s]*|LOW|LOWE[^,<>\sR][^,<>\s]*|LOWE|LOWER[^,<>\s\u005F][^,<>\s]*|LOWER|LOWER_[^,<>\sU][^,<>\s]*|LOWER_|LOWER_U[^,<>\sP][^,<>\s]*|LOWER_U|LOWER_UP[^,<>\s]+),)*UP(?:,(?:[^,<>\sL][^,<>\s]*|L[^,<>\sO][^,<>\s]*|L|LO[^,<>\sW][^,<>\s]*|LO|LOW[^,<>\sE][^,<>\s]*|LOW|LOWE[^,<>\sR][^,<>\s]*|LOWE|LOWER[^,<>\s\u005F][^,<>\s]*|LOWER|LOWER_[^,<>\sU][^,<>\s]*|LOWER_|LOWER_U[^,<>\sP][^,<>\s]*|LOWER_U|LOWER_UP[^,<>\s]+))*>";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies, for each text, whether the pattern of the fingerprint takes it for the kernel line of a Linux shell: the kernel name, a blank or a tab, a host name, a blank or a tab and a release that begins with a digit, at the start of the text or of a line, without regard
	/// to letter case; never a blank or text before the name, another kernel name, a release that does not begin with a digit, a name that runs into the host name, or a line break inside the three parts (the gaps are blanks or tabs only: observed).
	/// </summary>
	/// <param name="text">The reply.</param>
	/// <param name="isKernelLine">Whether the fingerprint takes the text.</param>
	[Theory]
	[InlineData("Linux host 6.8.0-generic #1 SMP x86_64 GNU/Linux", true)]
	[InlineData("linux HOST 5.15.0", true)]
	[InlineData("LINUX host 6", true)]
	[InlineData("Linux\thost\t6.1.0", true)]
	[InlineData("Linux \thost \t6.1.0", true)]
	[InlineData("Last login: Mon Oct 26 09:12:44 2026\nLinux host 6.1.0-18-amd64", true)]
	[InlineData("Last login: Mon Oct 26 09:12:44 2026\r\nLinux host 6.1.0-18-amd64", true)]
	[InlineData("Linux vyos 6.6.31-amd64-vyos #1 SMP PREEMPT_DYNAMIC", true)]
	[InlineData(" Linux host 6.8.0", false)]
	[InlineData("\tLinux host 6.8.0", false)]
	[InlineData("x Linux host 6.8.0", false)]
	[InlineData("The Linux host 6.8.0", false)]
	[InlineData("Linuxhost 6.8.0", false)]
	[InlineData("Linux-host 6.8.0", false)]
	[InlineData("Linux host x6.8.0", false)]
	[InlineData("Linux host -6.8.0", false)]
	[InlineData("Linux host", false)]
	[InlineData("Linux", false)]
	[InlineData("Linux  ", false)]
	[InlineData("Linux\nhost 6.8.0", false)]
	[InlineData("Linux host\n6.8.0", false)]
	[InlineData("Linux\r\nhost 6.8.0", false)]
	[InlineData("Linux host\r\n6.8.0", false)]
	[InlineData("Darwin host 23.1.0", false)]
	[InlineData("FreeBSD host 13.2-RELEASE", false)]
	[InlineData("uname: command not found", false)]
	public void Detection_PatternOfTheFingerprint_TakesOnlyTheKernelLineOfALinuxShell(string text, bool isKernelLine)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DetectionSignature kernel = LinuxPlatform.Descriptor.Detection[0];

		// Act
		bool matched = Regex.IsMatch(text, kernel.Pattern, kernel.Options);

		// Assert
		Assert.Equal(isKernelLine, matched);
	}

	/// <summary>
	/// Verifies the detection end to end for a reply to <c>uname -a</c>: the registry of a host that added the driver reports the Linux platform at the shared accuracy for a kernel line and nothing for a look-alike, and the registry of a host that did not add the driver
	/// reports no candidate for any of them, because the detector reads the fingerprints from the descriptions of the registry only.
	/// </summary>
	/// <param name="reply">The reply of the device to <c>uname -a</c>.</param>
	/// <param name="candidates">The candidates as "device type:accuracy", comma separated; empty for none.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("Linux host 6.8.0-generic #1 SMP x86_64 GNU/Linux", "linux:75")]
	[InlineData("linux host 6.8.0", "linux:75")]
	[InlineData("Linux\thost\t6.8.0", "linux:75")]
	[InlineData("Darwin host 23.1.0", "")]
	[InlineData("Linux host", "")]
	[InlineData("uname: not found", "")]
	public async Task Detect_AReplyToUnameA_IsReportedOnlyByAHostThatAddedTheDriver(string reply, string candidates)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		ArgumentNullException.ThrowIfNull(candidates);
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddLinuxDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, reply, string.Empty);
		DeviceTypeDetectionResult missed = await DetectAsync(without, reply, string.Empty);

		// Assert
		Assert.Equal(candidates, string.Join(',', found.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}")));
		Assert.Equal(candidates.Length == 0 ? null : "linux", found.BestMatch);
		Assert.Empty(missed.Candidates);
		Assert.NotEqual("linux", missed.BestMatch);
	}

	/// <summary>
	/// Verifies the priority against the platforms that run on Linux and keep their own fingerprints (the VyOS driver is added to the registry here): a VyOS shell answers <c>uname -a</c> with a kernel line as well, but the router platform is reported at the specific accuracy and the Linux platform, whose
	/// accuracy is the shared one, is not reported next to it, and a plain Linux host that does not know the VyOS command is reported as Linux alone.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task Detect_AVyosShellThatAnswersUnameA_IsReportedAsVyosAndNotAsLinux()
	{
		// Arrange
		const string KERNEL = "Linux vyos 6.6.31-amd64-vyos #1 SMP PREEMPT_DYNAMIC Fri May 31 2024 x86_64 GNU/Linux";
		const string VYOS_VERSION = "Version:          VyOS 1.4.0\nRelease train:    sagitta";
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddLinuxDriver().AddVyosDriver());

		// Act
		DeviceTypeDetectionResult vyos = await DetectAsync(registry, KERNEL, VYOS_VERSION);
		DeviceTypeDetectionResult plain = await DetectAsync(registry, "Linux host 6.8.0-generic #1 SMP x86_64 GNU/Linux", "bash: show: command not found");

		// Assert
		Assert.Equal(["vyos:90"], vyos.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal("vyos", vyos.BestMatch);
		Assert.Equal(["linux:75"], plain.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal("linux", plain.BestMatch);
	}

	/// <summary>
	/// Verifies the description of the platform with fixed literals: the name <c>linux</c>, no alias, the config family that has no patterns of its own, the template platform and the file-transfer platform <c>linux</c>, no fallback template platform, the support of several
	/// channels on one connection, and that the description validates clean.
	/// </summary>
	[Fact]
	public void Descriptor_OfLinux_HasTheNameNoAliasTheFamilyTheTemplatePlatformAndTheFileTransferPlatform()
	{
		// Arrange
		PlatformDescriptor platform = LinuxPlatform.Descriptor;
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddLinuxDriver());

		// Assert
		Assert.Equal("linux", platform.Name);
		Assert.Empty(platform.Aliases);
		Assert.Equal(ConfigFamilyId.None, platform.ConfigFamily);
		Assert.Equal("linux", platform.TemplatePlatform);
		Assert.Empty(platform.TemplateFallbackPlatforms);
		Assert.Equal("linux", platform.FileTransferPlatform);
		Assert.True(platform.SupportsMultipleChannels);
		Assert.Empty(platform.Validate());
		Assert.Null(platform.DialogLogin);
		Assert.Empty(platform.Setup);
		Assert.Empty(platform.ErrorPatterns);
		Assert.Null(platform.Save);
		Assert.True(registry.TryGetPlatform(KEY, out PlatformDescriptor? registered));
		Assert.Same(platform, registered);
	}

	/// <summary>
	/// Verifies, for each text, whether the prompt pattern takes it for a prompt: a shell prompt that ends the text with one of the two terminators and at most blanks after it, and never a text that goes on after the terminator, a text that ends at a line end, or another
	/// terminator.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="isPrompt">Whether the text ends in a prompt.</param>
	[Theory]
	[InlineData("user@host:~$ ", true)]
	[InlineData("user@host:~$", true)]
	[InlineData("root@host:~# ", true)]
	[InlineData("root@host:~#", true)]
	[InlineData("user@host:~$ \t", true)]
	[InlineData("ls\nuser@host:~$ ", true)]
	[InlineData("$", true)]
	[InlineData("#", true)]
	[InlineData("user@host:~$ ls", false)]
	[InlineData("root@host:~# ls", false)]
	[InlineData("user@host:~$\n", false)]
	[InlineData("user@host:~$ \r\n", false)]
	[InlineData("user@host:~$ \nmore", false)]
	[InlineData("user@host:~> ", false)]
	[InlineData("user@host:~% ", false)]
	[InlineData("", false)]
	public void Prompt_PatternOfTheDescription_TakesOnlyATerminatorAtTheEndOfTheTextForAPrompt(string text, bool isPrompt)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PromptSpec prompt = LinuxPlatform.Descriptor.Prompt;

		// Act
		bool matched = Regex.IsMatch(text, prompt.Pattern!, prompt.PatternOptions);

		// Assert
		Assert.Equal(isPrompt, matched);
	}

	/// <summary>
	/// Verifies, for each text, the mode that the rules of the platform give it, tried in order with the user mode as the answer when none matches: a <c>#</c> that ends the text means root when it starts its line or follows
	/// other text, and never when nothing but blanks precede it, as on an indented line of a notice.
	/// </summary>
	/// <param name="text">The text that ends in a prompt.</param>
	/// <param name="isRoot">Whether the rules take it for the prompt of a root shell.</param>
	[Theory]
	[InlineData("root@host:~# ", true)]
	[InlineData("root@host:~#", true)]
	[InlineData("/ # ", true)]
	[InlineData("#", true)]
	[InlineData("# ", true)]
	[InlineData("motd\n# ", true)]
	[InlineData("motd\r\n# ", true)]
	[InlineData("ls\nroot@host:/etc# ", true)]
	[InlineData("    #", false)]
	[InlineData("\t# ", false)]
	[InlineData("lecture\n    #", false)]
	[InlineData("lecture\r\n    #", false)]
	[InlineData("user@host:~$ ", false)]
	[InlineData("$", false)]
	[InlineData("root@host:~# ls", false)]
	[InlineData("root@host:~# \n", false)]
	public void Modes_OfTheDescription_TakeOnlyARootPromptForTheEnableMode(string text, bool isRoot)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PromptSpec prompt = LinuxPlatform.Descriptor.Prompt;

		// Act
		ModeRule? rule = prompt.Modes.FirstOrDefault(mode => Regex.IsMatch(text, mode.Pattern, mode.Options));

		// Assert
		Assert.Equal(isRoot ? PlatformMode.Enable : PlatformMode.User, rule?.Mode ?? PlatformMode.User);
		Assert.Equal(["$", "#"], prompt.Terminators);
	}

	/// <summary>
	/// Verifies, for each text, whether the pattern of the password request takes it, with the letter case ignored as the platform says: a line that holds the word <c>password</c> and a colon, with at most blanks after the colon, at the end of the text, with or without text before it,
	/// and never a request that is answered already (text after it), one without a colon, one whose colon is on the next line, or a word that only looks like it.
	/// </summary>
	/// <param name="text">The text the shell printed.</param>
	/// <param name="isRequest">Whether the pattern takes the text.</param>
	[Theory]
	[InlineData("[sudo] password for nettiller: ", true)]
	[InlineData("[sudo] password for nettiller:", true)]
	[InlineData("[sudo] password for nettiller:\t", true)]
	[InlineData("[sudo] password for nettiller:  \t ", true)]
	[InlineData("[SUDO] PASSWORD FOR SAILESH: ", true)]
	[InlineData("Password :", true)]
	[InlineData("ssword:", false)]
	[InlineData("Last login: yesterday\nPassword:", true)]
	[InlineData("Sorry, try again.\r\n[sudo] password for nettiller: ", true)]
	[InlineData("[sudo] password for nettiller: x", false)]
	[InlineData("[sudo] password for nettiller: \n", false)]
	[InlineData("[sudo] password for nettiller: \r\n", false)]
	[InlineData("[sudo] password for nettiller: \nroot@host:~# ", false)]
	[InlineData("Password", false)]
	[InlineData("Password\n:", false)]
	[InlineData("Password\r:", false)]
	[InlineData("Passwort:", false)]
	[InlineData("Pass word:", false)]
	[InlineData("passwd: ", false)]
	[InlineData("", false)]
	public void SecretPattern_OfTheDescription_TakesTheRequestThatEndsTheTextOnly(string text, bool isRequest)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		EnableSpec enable = LinuxPlatform.Descriptor.Enable!;

		// Act
		bool matched = Regex.IsMatch(text, enable.SecretPattern, enable.SecretPatternOptions | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(isRequest, matched);
	}

	/// <summary>
	/// Verifies that the template platform of the driver is the platform of the templates of the package, without a fallback, whichever key is asked for.
	/// </summary>
	[Fact]
	public void TemplatePlatforms_OfTheDriver_AreThePlatformOfTheTemplates()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddLinuxDriver());

		// Act
		string[] platforms = [.. registry.Resolve("linux").GetTemplatePlatforms("linux")];

		// Assert
		Assert.Equal(["linux"], platforms);
	}

	/// <summary>
	/// Verifies the port-state profile of the platform with fixed literals: the status command, the four diagnostic commands, the command that takes an interface down and the one that brings it up, the three patterns of the flag list, the three texts that tell an interface that
	/// does not exist, and that a change needs an explicit allow because the interface may carry the session.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfLinux_HasTheCommandsThePatternsAndTheExplicitAllow()
	{
		// Arrange
		PortStateProfile profile = ProfileOf();

		// Assert
		Assert.Equal("ip link show {interface}", profile.StatusCommand);
		Assert.Equal(["ip link show {interface}", "ip -s link show {interface}", "ethtool {interface}", "ethtool -S {interface}"], profile.DiagnosticCommands);
		Assert.Equal(["ip link set dev {interface} down"], profile.ShutdownCommands);
		Assert.Equal(["ip link set dev {interface} up"], profile.NoShutdownCommands);
		Assert.Equal([LINK_ADMIN_DOWN], profile.AdminDownPatterns);
		Assert.Equal([LINK_OPER_UP], profile.OperUpPatterns);
		Assert.Equal([LINK_OPER_DOWN], profile.OperDownPatterns);
		Assert.Equal(["does not exist", "Cannot find device", "can't find device"], profile.NotFoundPatterns);
		Assert.True(profile.RequiresExplicitAllow);
	}

	/// <summary>
	/// Verifies that the three flag-list patterns of the package are the same text as the ones that the VyOS driver, the router platform that reads <c>ip link</c> as well, holds: the copy of the package changes together with the other copy or this test fails (the VyOS driver is added to the registry here).
	/// </summary>
	[Fact]
	public void PortStateProfile_OfLinux_HoldsTheSamePatternTextAsTheRouterPlatformThatReadsIpLink()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddLinuxDriver().AddVyosDriver());
		PortStateProfile linux = ProfileOf();

		// Act
		PortStateProfile? vyos = registry.GetPortStateProfile("vyos")?.Profile;

		// Assert
		Assert.NotNull(vyos);
		Assert.Equal(vyos.AdminDownPatterns, linux.AdminDownPatterns);
		Assert.Equal(vyos.OperUpPatterns, linux.OperUpPatterns);
		Assert.Equal(vyos.OperDownPatterns, linux.OperDownPatterns);
	}

	/// <summary>
	/// Verifies, for each flag list that <c>ip link show</c> prints, which of the three patterns of the profile take it: an interface without the <c>UP</c> flag is administratively down, one with <c>UP</c> and <c>LOWER_UP</c> is up, and one with <c>UP</c> and without
	/// <c>LOWER_UP</c> has no carrier; a flag that only starts like another (<c>UPLINK</c>, <c>LOWER_UPPER</c>, <c>LOWER</c>) is not that flag, a line without the number prefix is read the same, and a text that is no flag list is none of the three.
	/// </summary>
	/// <param name="line">The first line of the reply.</param>
	/// <param name="adminDown">Whether the pattern of the administratively down state takes it.</param>
	/// <param name="operUp">Whether the pattern of the up state takes it.</param>
	/// <param name="operDown">Whether the pattern of the state without carrier takes it.</param>
	[Theory]
	[InlineData("2: eth0: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500 qdisc fq_codel state UP", false, true, false)]
	[InlineData("eth0: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500", false, true, false)]
	[InlineData("2: eth0: <BROADCAST,MULTICAST> mtu 1500 qdisc noop state DOWN", true, false, false)]
	[InlineData("2: eth0: <BROADCAST,MULTICAST,UP> mtu 1500 qdisc fq_codel state DOWN", false, false, true)]
	[InlineData("2: eth0: <NO-CARRIER,BROADCAST,MULTICAST,UP> mtu 1500 qdisc fq_codel state DOWN", false, false, true)]
	[InlineData("2: eth0: <UP,BROADCAST,MULTICAST> mtu 1500", false, false, true)]
	[InlineData("1: lo: <LOOPBACK,UP,LOWER_UP> mtu 65536", false, true, false)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UPLINK> mtu 1500", true, false, false)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,U> mtu 1500", true, false, false)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOWER> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOWER_UPPER> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOWER_> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOW> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <>", true, false, false)]
	[InlineData("3: eth1: <LOWER_UP>", true, true, false)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOWER_UP,DYNAMIC> mtu 1500", false, true, false)]
	[InlineData("Device \"eth9\" does not exist.", false, false, false)]
	[InlineData("", false, false, false)]
	[InlineData("2: eth0 <BROADCAST,UP,LOWER_UP>", false, false, false)]
	public void PortStateProfile_PatternsOfLinux_ClassifyTheFlagListOfIpLink(string line, bool adminDown, bool operUp, bool operDown)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		PortStateProfile profile = ProfileOf();

		// Act
		bool adminDownMatched = Regex.IsMatch(line, profile.AdminDownPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));
		bool operUpMatched = Regex.IsMatch(line, profile.OperUpPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));
		bool operDownMatched = Regex.IsMatch(line, profile.OperDownPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(adminDown, adminDownMatched);
		Assert.Equal(operUp, operUpMatched);
		Assert.Equal(operDown, operDownMatched);
	}

	/// <summary>
	/// Verifies that the profile is one instance that the description of the platform holds as its port-state entry, that a host reads it from the registry only while the driver is registered, and that the registry does not hold it for a host that did not add the driver.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfLinux_IsTheEntryOfTheDescriptionAndInTheRegistryOfAHostThatAddedTheDriverOnly()
	{
		// Arrange
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddLinuxDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		ResolvedPortStateProfile? held = with.GetPortStateProfile(KEY);
		ResolvedPortStateProfile? absent = without.GetPortStateProfile(KEY);

		// Assert
		Assert.NotNull(held);
		Assert.Same(LinuxPortStateProfile.Value, held.Profile);
		Assert.True(LinuxPlatform.Descriptor.TryGetExtension("port-state", out PortStateProfile? entry));
		Assert.Same(LinuxPortStateProfile.Value, entry);
		Assert.Null(absent);
		List<PlatformViolation> violations = [];
		LinuxPortStateProfile.Value.Validate("port-state", violations);
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the registry of a host that added the driver knows the profile under no other key: the alias list of the platform is empty, so the profile is read for <c>linux</c> only.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfLinux_IsKnownUnderTheKeyOfThePlatformOnly()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddLinuxDriver());

		// Act
		string[] withProfile = [.. registry.DeviceTypes.Where(type => registry.GetPortStateProfile(type) is { } registration && registration.Profile == LinuxPortStateProfile.Value).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["linux"], withProfile);
	}

	private static PortStateProfile ProfileOf()
	{
		Assert.True(RegistryOf(static drivers => drivers.AddLinuxDriver()).TryGetPlatform(KEY, out PlatformDescriptor? platform));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
	}

	private async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, string unameReply, string showVersionReply)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, HOST_PROMPT);
		_ = transport.Emit(HOST_PROMPT);
		transport.Responder = write =>
		{
			string command = write.TrimEnd('\r', '\n');
			string output = command switch
			{
				"uname -a" => unameReply,
				"show version" => showVersionReply,
				_ => string.Empty,
			};
			return [new ScriptChunk(command + "\r\n" + (output.Length == 0 ? string.Empty : output + "\r\n") + HOST_PROMPT)];
		};

		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(registry, _time);
		return await detector.DetectAsync(session, null, new DeviceTypeDetectionOptions(), TestSessions.Token);
	}

	private static DeviceDriverRegistry RegistryOf(Action<IDriversBuilder>? configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}
}
