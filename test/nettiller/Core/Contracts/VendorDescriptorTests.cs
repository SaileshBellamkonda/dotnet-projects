// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests that <see cref="PlatformDescriptor"/> can express five platforms taken from the current drivers, and that the patterns in those descriptors behave as the drivers' behaviour demands.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VendorDescriptorTests
{
	private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(1);

	private static bool Matches(string pattern, RegexOptions options, string text) => Regex.IsMatch(text, pattern, options, _matchTimeout);

	private static bool AnyErrorMatches(PlatformDescriptor descriptor, ErrorScope scope, string text) =>
		descriptor.ErrorPatterns.Where(pattern => pattern.Scope == scope).Any(pattern => Matches(pattern.Pattern, pattern.Options, text));

	/// <summary>
	/// Verifies that the descriptor of each mapped platform builds and validates with no violation.
	/// </summary>
	[Theory]
	[InlineData("linux")]
	[InlineData("vyos")]
	[InlineData("nokia_srl")]
	[InlineData("frr")]
	[InlineData("cisco_ios")]
	public void Descriptor_OfAMappedVendor_BuildsAndValidates(string name)
	{
		// Arrange
		PlatformDescriptor descriptor = VendorDescriptors.All().Single(candidate => candidate.Name == name);

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the five fixtures are all the vendors the theory names and that their device types do not collide.
	/// </summary>
	[Fact]
	public void Fixtures_AreFiveDistinctPlatforms()
	{
		// Arrange
		IReadOnlyList<PlatformDescriptor> all = VendorDescriptors.All();

		// Act
		string[] keys = [.. all.SelectMany(static descriptor => descriptor.Aliases.Prepend(descriptor.Name))];

		// Assert
		Assert.Equal(5, all.Count);
		Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(["linux", "vyos", "nokia_srl", "frr", "cisco_ios"], all.Select(static descriptor => descriptor.Name));
	}

	/// <summary>
	/// Verifies that Linux is a shell whose configuration mode is root: the secret pattern matches a password request but not the lecture <c>sudo</c> prints, and the prompt rules tell root from a user.
	/// </summary>
	[Fact]
	public void Linux_ConfigurationIsRoot_AndTheSecretPatternIsAnchored()
	{
		// Arrange
		PlatformDescriptor linux = VendorDescriptors.Linux();
		EnableSpec enable = linux.Enable!;

		// Assert
		Assert.True(linux.Config!.IsEnableMode);
		Assert.True(linux.Terminal.RemovesEscapeSequences);
		Assert.True(linux.Prompt.RebaseOnModeChange);
		Assert.True(linux.SupportsMultipleChannels);
		Assert.True(Matches(enable.SecretPattern, enable.SecretPatternOptions, "[sudo] password for netops: "));
		Assert.True(Matches(enable.SecretPattern, enable.SecretPatternOptions, "Password: "));
		Assert.False(Matches(enable.SecretPattern, enable.SecretPatternOptions, "For security reasons, the password you type will not be visible.\n"));
		Assert.Equal(PlatformMode.Enable, VendorDescriptors.ModeOf(linux, "root@host:/# "));
		Assert.Equal(PlatformMode.Enable, VendorDescriptors.ModeOf(linux, "[root@host ~]# "));
		Assert.Equal(PlatformMode.Enable, VendorDescriptors.ModeOf(linux, "host ~ # "));
		Assert.Equal(PlatformMode.Enable, VendorDescriptors.ModeOf(linux, "# "));
		Assert.Equal(PlatformMode.User, VendorDescriptors.ModeOf(linux, "netops@host:~$ "));
		Assert.Equal(PlatformMode.User, VendorDescriptors.ModeOf(linux, "    #"));
		Assert.Empty(linux.ErrorPatterns);
	}

	/// <summary>
	/// Verifies VyOS: a candidate that lives as long as the session and is discarded on rejection, a refusal to leave that is answered with <c>exit discard</c>, and error patterns from captures only.
	/// </summary>
	[Fact]
	public void Vyos_HasASessionCandidateAndOnlyCapturedErrorPatterns()
	{
		// Arrange
		PlatformDescriptor vyos = VendorDescriptors.Vyos();

		// Assert
		Assert.Equal(CommitModel.Candidate, vyos.Commit.Model);
		Assert.Equal(CandidateLifetime.Session, vyos.Commit.Lifetime);
		Assert.Equal(RejectModel.DiscardsAll, vyos.Commit.Reject);
		Assert.Equal(["vyatta_vyos", "brocade_vyos"], vyos.Aliases);
		Assert.Equal("exit discard", vyos.Config!.ExitRefusalCommand);
		Assert.All(vyos.ErrorPatterns, static pattern => Assert.Equal(PatternOrigin.Capture, pattern.Origin));
		Assert.True(AnyErrorMatches(vyos, ErrorScope.ConfigLine, "\n  Configuration path: [bogus] is not valid\n\n  Set failed\n"));
		Assert.False(AnyErrorMatches(vyos, ErrorScope.ConfigLine, "Nothing to delete (the specified node does not exist)"));
		Assert.True(AnyErrorMatches(vyos, ErrorScope.Commit, "Commit failed\n"));
		Assert.Equal(PlatformMode.Config, VendorDescriptors.ModeOf(vyos, "admin@n1# "));
		Assert.Equal(PlatformMode.User, VendorDescriptors.ModeOf(vyos, "admin@n1:~$ "));
		Assert.True(Matches(vyos.Config.ExitRefusalPattern!, RegexOptions.None, "Cannot exit: configuration modified\n"));
		Assert.Contains(vyos.Setup, static step => step.Role == SetupStepRole.Paging);
		Assert.Contains(vyos.Setup, static step => step.Role == SetupStepRole.Width && !step.VerifyEcho);
		Assert.True(vyos.Commit.EmptyReplyIsSuccess);
		Assert.Equal(PlatformMode.Config, vyos.Save!.RunsIn);
	}

	/// <summary>
	/// Verifies Nokia SR Linux: a two-line prompt block, a candidate that survives the session and is discarded on entry and on exit, and a prompt that shows when the candidate is dirty.
	/// </summary>
	[Fact]
	public void NokiaSrl_HasAPersistentCandidateAndATwoLinePrompt()
	{
		// Arrange
		PlatformDescriptor srl = VendorDescriptors.NokiaSrl();
		const string dirty = "--{ *+ candidate private private-admin }--[  ]--";
		const string clean = "--{ + running }--[  ]--";

		// Assert
		Assert.Equal(CandidateLifetime.Persistent, srl.Commit.Lifetime);
		Assert.True(srl.Commit.DiscardOnEntry);
		Assert.True(srl.Commit.DiscardOnExit);
		Assert.Equal("discard stay", srl.Commit.DiscardCommand);
		Assert.Equal(PlatformMode.Candidate, srl.Config!.TargetMode);
		Assert.True(srl.Prompt.BlankLineBeforePrompt);
		Assert.True(srl.Terminal.RemovesEscapeSequences);
		Assert.True(Matches(srl.Commit.DirtyPattern!, srl.Commit.DirtyPatternOptions, dirty));
		Assert.False(Matches(srl.Commit.DirtyPattern!, srl.Commit.DirtyPatternOptions, clean));
		Assert.Equal(PlatformMode.Candidate, VendorDescriptors.ModeOf(srl, dirty));
		Assert.Equal(PlatformMode.User, VendorDescriptors.ModeOf(srl, clean));
		Assert.True(Matches(srl.Prompt.Pattern!, srl.Prompt.PatternOptions, clean + "\nA:admin@srl# "));
		Assert.Contains(srl.Commit.SuccessPatterns, pattern => Matches(pattern, RegexOptions.None, "All changes have been committed."));
		Assert.Contains(srl.Commit.SuccessPatterns, pattern => Matches(pattern, RegexOptions.None, "Nothing to commit."));
		Assert.True(AnyErrorMatches(srl, ErrorScope.ConfigLine, "Parsing error: Unknown token 'bogus'"));
		Assert.False(AnyErrorMatches(srl, ErrorScope.ConfigLine, "Candidate 'private-admin' is not empty"));
		Assert.Equal(CommitFeatures.None, srl.Commit.Features);
		Assert.All(srl.ErrorPatterns, static pattern => Assert.Equal(PatternOrigin.Capture, pattern.Origin));
	}

	/// <summary>
	/// Verifies FRR: no enable step, lines that take effect at once, and an error pattern that rejects unknown commands but not the informational notes that vtysh prints.
	/// </summary>
	[Fact]
	public void Frr_HasNoEnableStepAndSeparatesRejectionsFromNotes()
	{
		// Arrange
		PlatformDescriptor frr = VendorDescriptors.Frr();

		// Assert
		Assert.Null(frr.Enable);
		Assert.Equal(CommitModel.Immediate, frr.Commit.Model);
		Assert.True(AnyErrorMatches(frr, ErrorScope.ConfigLine, "% Unknown command: foo\n"));
		Assert.True(AnyErrorMatches(frr, ErrorScope.ConfigLine, "% Can't find interface eth9\n"));
		Assert.False(AnyErrorMatches(frr, ErrorScope.ConfigLine, "% Configuration applied with notes:\nNo changes found to be committed!\n"));
		Assert.False(AnyErrorMatches(frr, ErrorScope.ConfigLine, "% Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.\n"));
		Assert.Equal(PlatformMode.Config, VendorDescriptors.ModeOf(frr, "frr1(config)# "));
		Assert.Equal(PlatformMode.User, VendorDescriptors.ModeOf(frr, "frr1# "));
		Assert.Single(frr.Setup);
		Assert.Equal(SetupStepRole.Paging, frr.Setup[0].Role);
		Assert.All(frr.ErrorPatterns, static pattern => Assert.Equal(PatternOrigin.Capture, pattern.Origin));
	}

	/// <summary>
	/// Verifies Cisco IOS: user, enable, and configuration modes from the prompt, a shortened base prompt, an anchored enable secret pattern, and both login styles.
	/// </summary>
	[Fact]
	public void CiscoIos_MapsPromptsToModesAndAnchorsThePrivilegedModeSecret()
	{
		// Arrange
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();
		EnableSpec enable = ios.Enable!;

		// Assert
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], ios.AcceptedLogins);
		Assert.Equal(16, ios.Prompt.BasePromptMaxLength);
		Assert.Equal(PlatformMode.Config, VendorDescriptors.ModeOf(ios, "router(config)#"));
		Assert.Equal(PlatformMode.Config, VendorDescriptors.ModeOf(ios, "router(config-if)# "));
		Assert.Equal(PlatformMode.Enable, VendorDescriptors.ModeOf(ios, "router#"));
		Assert.Equal(PlatformMode.User, VendorDescriptors.ModeOf(ios, "router>"));
		Assert.True(Matches(enable.SecretPattern, enable.SecretPatternOptions, "Password: "));
		Assert.False(Matches(enable.SecretPattern, enable.SecretPatternOptions, "Your password will expire in 3 days\r\nrouter>"));
		Assert.True(AnyErrorMatches(ios, ErrorScope.ConfigLine, "% Invalid input detected at '^' marker.\n"));
		Assert.All(ios.ErrorPatterns, static pattern => Assert.Equal(PatternOrigin.Transcript, pattern.Origin));
		Assert.Equal("write mem", ios.Save!.Command);
		Assert.Equal(PlatformMode.Enable, ios.Save.RunsIn);
		Assert.Contains(ios.Save.SuccessPatterns, pattern => Matches(pattern, RegexOptions.None, "Building configuration...\n[OK]"));
		Assert.Contains(ios.Setup, static step => step.Role == SetupStepRole.Width && !step.VerifyEcho && step.Expect == "terminal width 511");
	}

	/// <summary>
	/// Verifies that platforms that differ from IOS only by name and template are made with a <see langword="with"/> expression, and that the copies are valid.
	/// </summary>
	[Fact]
	public void CiscoIos_RelatedPlatforms_AreCopiesWithADifferentNameAndTemplate()
	{
		// Arrange
		PlatformDescriptor ios = VendorDescriptors.CiscoIos();

		// Act
		PlatformDescriptor xe = ios with { Name = "cisco_xe", TemplatePlatform = "cisco_xe" };
		PlatformDescriptor wlc = ios with { Name = "cisco_ioswlc", TemplatePlatform = "cisco_ioswlc" };

		// Assert
		Assert.Empty(xe.Validate());
		Assert.Empty(wlc.Validate());
		Assert.Equal("cisco_ios", ios.TemplatePlatform);
		Assert.Equal("cisco_xe", xe.TemplatePlatform);
		Assert.Equal(ios.Prompt, xe.Prompt);
	}

	/// <summary>
	/// Verifies that a platform can state a detection probe with a command, a pattern, and a priority.
	/// </summary>
	[Fact]
	public void Detection_Signatures_CarryACommandAPatternAndAPriority()
	{
		// Arrange
		DetectionSignature vyos = VendorDescriptors.Vyos().Detection.Single();
		DetectionSignature linux = VendorDescriptors.Linux().Detection.Single();

		// Assert
		Assert.Equal("show version", vyos.Command);
		Assert.True(Matches(vyos.Pattern, vyos.Options, "Version:          VyOS 2026.03"));
		Assert.False(Matches(vyos.Pattern, vyos.Options, "admin@vyos:~$ show version"));
		Assert.True(vyos.Priority > linux.Priority);
	}
}
